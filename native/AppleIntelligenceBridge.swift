// A C-callable bridge from .NET to Apple's Foundation Models framework.
//
// The framework is a Swift-only API (async functions, generics, macros), which .NET cannot bind directly, so this file
// exposes a small C ABI that Polhem.AI.Apple calls through P/Invoke. Its counterpart is
// src/Polhem.AI.Apple/Interop/NativeMethods.cs; the two must change together.
//
// Each request is stateless: .NET sends the whole conversation as JSON, and a new LanguageModelSession is built from a
// transcript of it, which matches the contract of IChatClient. Generation runs in a Swift task and reports through
// callbacks, so no thread waits on it, and the task can be cancelled through the handle `pai_respond` returns.
//
// The library is built for an older macOS than the framework needs, with FoundationModels weakly linked, so it loads on
// any supported macOS and reports the model as unavailable where the framework is missing.

import Foundation
import FoundationModels

public typealias PaiTextCallback = @convention(c) (UnsafeMutableRawPointer?, UnsafePointer<CChar>?) -> Void
public typealias PaiDoneCallback = @convention(c) (UnsafeMutableRawPointer?, Int32, UnsafePointer<CChar>?) -> Void

// Availability values returned by `pai_availability`. They mirror `BridgeAvailability` on the .NET side.
private enum Availability: Int32 {
    case available = 0
    case unsupportedOperatingSystem = 1
    case deviceNotEligible = 2
    case appleIntelligenceNotEnabled = 3
    case modelNotReady = 4
    case unknown = 9
}

// Completion statuses passed to the done callback. They mirror `BridgeStatus` on the .NET side.
private enum Status: Int32 {
    case completed = 0
    case cancelled = 1
    case contextSizeExceeded = 2
    case guardrailViolation = 3
    case unsupportedLanguage = 4
    case unavailable = 5
    case invalidRequest = 6
    case rateLimited = 7
    case refusal = 8
    case failed = 99
}

private struct Request: Decodable {
    struct Turn: Decodable {
        let role: String
        let text: String
    }

    let instructions: String?
    let history: [Turn]
    let prompt: String
    let temperature: Double?
    let maximumResponseTokens: Int?
}

// The opaque .NET context pointer, carried into the generation task. .NET keeps the object it points to alive until
// the done callback has run.
private struct Context: @unchecked Sendable {
    let pointer: UnsafeMutableRawPointer?
}

// The state behind the handle `pai_respond` returns. `pai_cancel` may arrive before the task has been stored, so the
// request to cancel is remembered and applied when it is.
private final class Operation: @unchecked Sendable {
    private let lock = NSLock()
    private var task: Task<Void, Never>?
    private var isCancelled = false

    func start(_ newTask: Task<Void, Never>) {
        lock.lock()
        task = newTask
        let cancelNow = isCancelled
        lock.unlock()
        if cancelNow { newTask.cancel() }
    }

    func cancel() {
        lock.lock()
        isCancelled = true
        let current = task
        lock.unlock()
        current?.cancel()
    }
}

private func send(_ callback: PaiTextCallback, _ context: Context, _ text: String) {
    text.withCString { callback(context.pointer, $0) }
}

private func finish(_ callback: PaiDoneCallback, _ context: Context, _ status: Status, _ message: String? = nil) {
    if let message {
        message.withCString { callback(context.pointer, status.rawValue, $0) }
    } else {
        callback(context.pointer, status.rawValue, nil)
    }
}

@_cdecl("pai_availability")
public func pai_availability() -> Int32 {
    guard #available(macOS 26.0, iOS 26.0, *) else {
        return Availability.unsupportedOperatingSystem.rawValue
    }
    switch SystemLanguageModel.default.availability {
    case .available:
        return Availability.available.rawValue
    case .unavailable(.deviceNotEligible):
        return Availability.deviceNotEligible.rawValue
    case .unavailable(.appleIntelligenceNotEnabled):
        return Availability.appleIntelligenceNotEnabled.rawValue
    case .unavailable(.modelNotReady):
        return Availability.modelNotReady.rawValue
    default:
        return Availability.unknown.rawValue
    }
}

// The model's context size in tokens, or 0 when the framework does not report one.
@_cdecl("pai_context_size")
public func pai_context_size() -> Int32 {
    guard #available(macOS 26.0, iOS 26.0, *) else { return 0 }
    return Int32(clamping: SystemLanguageModel.default.contextSize)
}

// Starts a response and returns a handle for `pai_cancel` and `pai_release`. `onText` receives each new piece of text;
// `onDone` is called exactly once, possibly before this function returns. The request JSON is copied before returning.
@_cdecl("pai_respond")
public func pai_respond(
    _ requestJson: UnsafePointer<CChar>,
    _ context: UnsafeMutableRawPointer?,
    _ onText: PaiTextCallback,
    _ onDone: PaiDoneCallback
) -> UnsafeMutableRawPointer {
    let operation = Operation()
    let handle = Unmanaged.passRetained(operation).toOpaque()
    let data = Data(bytes: requestJson, count: strlen(requestJson))
    let ctx = Context(pointer: context)

    guard #available(macOS 26.0, iOS 26.0, *) else {
        finish(onDone, ctx, .unavailable, "Apple Intelligence requires macOS 26 or iOS 26 or later.")
        return handle
    }
    operation.start(Task.detached {
        await respond(data, ctx, onText, onDone)
    })
    return handle
}

@_cdecl("pai_cancel")
public func pai_cancel(_ handle: UnsafeMutableRawPointer) {
    Unmanaged<Operation>.fromOpaque(handle).takeUnretainedValue().cancel()
}

// Releases the handle. The caller must not use it afterwards, and calls this only once the done callback has run.
@_cdecl("pai_release")
public func pai_release(_ handle: UnsafeMutableRawPointer) {
    Unmanaged<Operation>.fromOpaque(handle).release()
}

@available(macOS 26.0, iOS 26.0, *)
private func respond(_ data: Data, _ ctx: Context, _ onText: PaiTextCallback, _ onDone: PaiDoneCallback) async {
    let request: Request
    do {
        request = try JSONDecoder().decode(Request.self, from: data)
    } catch {
        finish(onDone, ctx, .invalidRequest, "The request could not be read: \(error.localizedDescription)")
        return
    }

    let model = SystemLanguageModel.default
    guard case .available = model.availability else {
        finish(onDone, ctx, .unavailable, "The on-device model is not available: \(model.availability).")
        return
    }

    let session = LanguageModelSession(model: model, transcript: makeTranscript(request))
    let options = GenerationOptions(
        temperature: request.temperature,
        maximumResponseTokens: request.maximumResponseTokens)

    // The stream yields the whole text so far each time, so only what is new since the last snapshot is sent.
    var sent = ""
    do {
        for try await snapshot in session.streamResponse(to: request.prompt, options: options) {
            if Task.isCancelled { break }
            let text = snapshot.content
            // NOTE: A snapshot that does not extend what was sent (the framework revised earlier text) is skipped:
            // text already sent cannot be taken back, so the next snapshot that extends it continues from there.
            guard text.count > sent.count, text.hasPrefix(sent) else { continue }
            send(onText, ctx, String(text.dropFirst(sent.count)))
            sent = text
        }
    } catch is CancellationError {
        finish(onDone, ctx, .cancelled)
        return
    } catch {
        let (status, message) = classify(error)
        finish(onDone, ctx, Task.isCancelled ? .cancelled : status, message)
        return
    }
    finish(onDone, ctx, Task.isCancelled ? .cancelled : .completed)
}

@available(macOS 26.0, iOS 26.0, *)
private func makeTranscript(_ request: Request) -> Transcript {
    // NOTE: The transcript always starts with an instructions entry, empty when there are none, which is the shape a
    // session created with instructions has.
    var entries: [Transcript.Entry] = [
        .instructions(Transcript.Instructions(
            segments: [.text(Transcript.TextSegment(content: request.instructions ?? ""))],
            toolDefinitions: []))
    ]
    for turn in request.history {
        let segments: [Transcript.Segment] = [.text(Transcript.TextSegment(content: turn.text))]
        if turn.role == "assistant" {
            entries.append(.response(Transcript.Response(assetIDs: [], segments: segments)))
        } else {
            entries.append(.prompt(Transcript.Prompt(segments: segments)))
        }
    }
    return Transcript(entries: entries)
}

@available(macOS 26.0, iOS 26.0, *)
private func classify(_ error: Error) -> (Status, String) {
    let message = error.localizedDescription
    if #available(macOS 27.0, iOS 27.0, *), let modelError = error as? LanguageModelError {
        switch modelError {
        case .contextSizeExceeded: return (.contextSizeExceeded, message)
        case .guardrailViolation: return (.guardrailViolation, message)
        case .unsupportedLanguageOrLocale: return (.unsupportedLanguage, message)
        case .rateLimited: return (.rateLimited, message)
        case .refusal: return (.refusal, message)
        default: return (.failed, message)
        }
    }
    if let generationError = error as? LanguageModelSession.GenerationError {
        switch generationError {
        case .exceededContextWindowSize: return (.contextSizeExceeded, message)
        case .guardrailViolation: return (.guardrailViolation, message)
        case .unsupportedLanguageOrLocale: return (.unsupportedLanguage, message)
        case .assetsUnavailable: return (.unavailable, message)
        case .rateLimited: return (.rateLimited, message)
        case .refusal: return (.refusal, message)
        default: return (.failed, message)
        }
    }
    return (.failed, message)
}
