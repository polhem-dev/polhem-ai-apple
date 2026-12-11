// A C-callable bridge from .NET to Apple's Foundation Models framework.
//
// The framework is a Swift-only API (async functions, generics, macros), which .NET cannot bind directly, so this file
// exposes a small C ABI that Polhem.AI.Apple calls through P/Invoke. Its counterpart is
// src/Polhem.AI.Apple/Interop/NativeMethods.cs; the two must change together. How streamed snapshots become the pieces
// of text sent is in StreamedText.swift.
//
// Each request is stateless: .NET sends the whole conversation as JSON, and a new LanguageModelSession is built from a
// transcript of it, which matches the contract of IChatClient. Tools follow the same contract: the framework would run a
// tool itself, inside the session, so each tool here only records the call and stops the response, which ends with
// `toolCalls`, as does any response that ends with calls recorded. The caller runs the tools and sends the
// conversation again with their results, which the transcript carries as tool calls and tool outputs. Generation runs in a Swift task and reports through
// callbacks, so no thread waits on it, and the task can be cancelled through the handle `pai_respond` returns.
//
// The library is built for an older macOS and iOS than the framework needs, with FoundationModels weakly linked, so it
// loads on any supported system and reports the model as unavailable where the framework is missing.
//
// Pictures in user turns and in the prompt become attachment segments, which the framework takes from macOS 27 and
// iOS 27. Text
// files never reach the bridge: .NET sends them as text.

import Foundation
import FoundationModels
import ImageIO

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
    // The model called tools: the message is a JSON array of the calls, each with an id, a name and its arguments.
    case toolCalls = 10
    // The framework revised text that had already been sent, so the text sent is not the final response, which is the
    // message.
    case streamRevised = 11
    case failed = 99
}

private struct Request: Decodable {
    struct Call: Codable {
        let id: String
        let name: String
        // The arguments as a JSON object.
        let arguments: String
    }

    // A picture, with its bytes in base64 in the JSON, which is how `JSONDecoder` reads `Data`.
    struct Picture: Decodable {
        let mediaType: String
        let data: Data
    }

    // An earlier entry of the conversation. `role` is `user` with `text` and `attachments`, `assistant` with `text`,
    // `toolCalls` with `calls`, or `toolOutput` with `callId`, `toolName` and `text`.
    struct Turn: Decodable {
        let role: String
        let text: String?
        let calls: [Call]?
        let callId: String?
        let toolName: String?
        let attachments: [Picture]?
    }

    struct ToolSpec: Decodable {
        let name: String
        let description: String
        // The parameters as JSON Schema, in the form GenerationSchema decodes.
        let parameters: String
    }

    let instructions: String?
    let history: [Turn]
    // Empty when the conversation ends with tool outputs, for the model to go on from them.
    let prompt: String
    let temperature: Double?
    let maximumResponseTokens: Int?
    // JSON Schema for a structured response, in the form GenerationSchema decodes.
    let schema: String?
    let tools: [ToolSpec]?
    // `required` makes the model call one of the tools.
    let toolChoice: String?
    // The pictures that go with the prompt.
    let promptAttachments: [Picture]?
}

// Thrown when the request cannot be turned into a session, with the reason for the caller.
private struct InvalidRequest: LocalizedError {
    let errorDescription: String?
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

// The tool calls of one response. The framework may run several tools at once before the first one's error ends the
// response, so every call is recorded here rather than read from that error.
private final class CallRecorder: @unchecked Sendable {
    private let lock = NSLock()
    private var calls: [Request.Call] = []

    func record(_ name: String, _ arguments: String) {
        lock.lock()
        calls.append(Request.Call(id: "call_" + UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased(), name: name, arguments: arguments))
        lock.unlock()
    }

    var all: [Request.Call] {
        lock.lock()
        defer { lock.unlock() }
        return calls
    }
}

// Thrown by a tool to stop the response at its call, so the caller can run the tool.
private struct StopAtToolCall: Error {}

// A tool of the caller's, described by its JSON Schema. The framework has no public id for a call, so the recorder
// makes one.
@available(macOS 26.0, iOS 26.0, *)
private struct CallerTool: Tool {
    typealias Arguments = GeneratedContent
    typealias Output = String

    let name: String
    let description: String
    let parameters: GenerationSchema
    let recorder: CallRecorder

    func call(arguments: GeneratedContent) async throws -> String {
        recorder.record(name, arguments.jsonString)
        throw StopAtToolCall()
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

// 1 when the model reads pictures, which needs macOS 27 and a model with the vision capability; otherwise 0.
@_cdecl("pai_supports_images")
public func pai_supports_images() -> Int32 {
    guard #available(macOS 27.0, iOS 27.0, *) else { return 0 }
    return SystemLanguageModel.default.capabilities.contains(.vision) ? 1 : 0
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

    let recorder = CallRecorder()
    let transcript: Transcript
    let session: LanguageModelSession
    let schema: GenerationSchema?
    let prompt: Prompt
    let promptSegments: [Transcript.Segment]
    do {
        let tools = try (request.tools ?? []).map { spec in
            CallerTool(name: spec.name, description: spec.description, parameters: try decodeSchema(spec.parameters), recorder: recorder)
        }
        schema = try request.schema.map(decodeSchema)
        transcript = try makeTranscript(request, toolDefinitions: tools.map { Transcript.ToolDefinition(tool: $0) })
        (prompt, promptSegments) = try makePrompt(request.prompt, request.promptAttachments ?? [])
        session = LanguageModelSession(model: model, tools: tools, transcript: transcript)
    } catch {
        finish(onDone, ctx, .invalidRequest, "The request could not be read: \(error.localizedDescription)")
        return
    }

    var options = GenerationOptions(
        temperature: request.temperature,
        maximumResponseTokens: request.maximumResponseTokens)
    if request.toolChoice == "required" {
        guard #available(macOS 27.0, iOS 27.0, *) else {
            finish(onDone, ctx, .invalidRequest, "Requiring a tool call needs macOS 27 or later.")
            return
        }
        options.toolCallingMode = .required
    }

    // The response so far, which a failure is weighed with to tell whether the context ran out.
    var streamed = StreamedText()
    do {
        if let schema {
            // NOTE: Each snapshot of a structured response is a whole JSON document, which need not extend the one
            // before, so the response is sent once, complete.
            let response = try await session.respond(to: prompt, schema: schema, options: options)
            if !Task.isCancelled {
                send(onText, ctx, response.content.jsonString)
            }
        } else {
            for try await snapshot in session.streamResponse(to: prompt, options: options) {
                if Task.isCancelled { break }
                if let piece = streamed.add(snapshot.content) {
                    send(onText, ctx, piece)
                }
            }
        }
    } catch is CancellationError {
        finish(onDone, ctx, .cancelled)
        return
    } catch let error as LanguageModelSession.ToolCallError where error.underlyingError is StopAtToolCall {
        if Task.isCancelled {
            finish(onDone, ctx, .cancelled)
            return
        }
        finish(onDone, ctx, .toolCalls, encodeCalls(recorder.all))
        return
    } catch {
        var (status, message) = classify(error)
        if status == .failed, !Task.isCancelled, await fillsContext(model, transcript, promptSegments, streamed.last) {
            status = .contextSizeExceeded
        }
        finish(onDone, ctx, Task.isCancelled ? .cancelled : status, message)
        return
    }
    if Task.isCancelled {
        finish(onDone, ctx, .cancelled)
        return
    }
    // IMPORTANT: Stopping at a tool call relies on the framework ending the response when a tool throws, which it
    // does today but does not promise. Were it to hand the error to the model and let it go on, the response would
    // complete with calls recorded that nobody runs, so recorded calls are reported whenever the response ends.
    let calls = recorder.all
    if !calls.isEmpty {
        finish(onDone, ctx, .toolCalls, encodeCalls(calls))
        return
    }
    // IMPORTANT: Text already sent cannot be taken back, so a response that ends on a revision is reported rather than
    // completed: otherwise the caller would keep text that is not the model's response, and nothing would say so.
    if !streamed.endsAsSent {
        finish(onDone, ctx, .streamRevised, streamed.last)
        return
    }
    finish(onDone, ctx, .completed)
}

// How far under the context size a failed request may count and still be taken for one that ran out of context.
// Counting the entries leaves out the tokens that join them: a response cut off by the context counted 8,177 and
// 8,184 of 8,192 on macOS 27.2.
private let contextMargin = 128

/// Whether the request, with the response so far, fills the model's context.
///
/// On macOS 27.2, a request with tools that is too long fails with an error of a type the framework does not make
/// public, rather than `LanguageModelError.contextSizeExceeded`, so a failure the bridge cannot classify is weighed
/// against the context size with the public token count. Before macOS 26.4, which has no token count, it stays a
/// failure.
@available(macOS 26.0, iOS 26.0, *)
private func fillsContext(_ model: SystemLanguageModel, _ transcript: Transcript, _ prompt: [Transcript.Segment], _ response: String) async -> Bool {
    guard #available(macOS 26.4, iOS 26.4, *) else { return false }
    var entries = Array(transcript)
    entries.append(.prompt(Transcript.Prompt(segments: prompt)))
    if !response.isEmpty {
        entries.append(.response(Transcript.Response(assetIDs: [], segments: [.text(Transcript.TextSegment(content: response))])))
    }
    guard let used = try? await model.tokenCount(for: entries) else { return false }
    return used >= model.contextSize - contextMargin
}

private func encodeCalls(_ calls: [Request.Call]) -> String {
    (try? JSONEncoder().encode(calls)).flatMap { String(data: $0, encoding: .utf8) } ?? "[]"
}

@available(macOS 26.0, iOS 26.0, *)
private func decodeSchema(_ json: String) throws -> GenerationSchema {
    try JSONDecoder().decode(GenerationSchema.self, from: Data(json.utf8))
}

@available(macOS 26.0, iOS 26.0, *)
private func makeTranscript(_ request: Request, toolDefinitions: [Transcript.ToolDefinition]) throws -> Transcript {
    // NOTE: The transcript always starts with an instructions entry, empty when there are none, which is the shape a
    // session created with instructions has.
    var entries: [Transcript.Entry] = [
        .instructions(Transcript.Instructions(
            segments: [.text(Transcript.TextSegment(content: request.instructions ?? ""))],
            toolDefinitions: toolDefinitions))
    ]
    for turn in request.history {
        let segments: [Transcript.Segment] = [.text(Transcript.TextSegment(content: turn.text ?? ""))]
        switch turn.role {
        case "user":
            entries.append(.prompt(Transcript.Prompt(segments: try userSegments(turn.text ?? "", turn.attachments ?? []))))
        case "assistant":
            entries.append(.response(Transcript.Response(assetIDs: [], segments: segments)))
        case "toolCalls":
            let calls = try (turn.calls ?? []).map { call in
                Transcript.ToolCall(id: call.id, toolName: call.name, arguments: try GeneratedContent(json: call.arguments))
            }
            entries.append(.toolCalls(Transcript.ToolCalls(id: UUID().uuidString, calls)))
        case "toolOutput":
            entries.append(.toolOutput(Transcript.ToolOutput(id: turn.callId ?? "", toolName: turn.toolName ?? "", segments: segments)))
        default:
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

/// The segments of a user entry: its text, when there is any or no picture, then a segment for each picture.
@available(macOS 26.0, iOS 26.0, *)
private func userSegments(_ text: String, _ pictures: [Request.Picture]) throws -> [Transcript.Segment] {
    var segments: [Transcript.Segment] = []
    if !text.isEmpty || pictures.isEmpty {
        segments.append(.text(Transcript.TextSegment(content: text)))
    }
    if pictures.isEmpty {
        return segments
    }
    guard #available(macOS 27.0, iOS 27.0, *) else {
        throw InvalidRequest(errorDescription: "Pictures need macOS 27 or later.")
    }
    for picture in pictures {
        let (image, orientation) = try decodePicture(picture)
        segments.append(.attachment(Transcript.AttachmentSegment(content: .image(Transcript.ImageAttachment(image, orientation: orientation)))))
    }
    return segments
}

/// The prompt to respond to, and its segments for counting tokens. Without pictures it is the text, as it always was.
@available(macOS 26.0, iOS 26.0, *)
private func makePrompt(_ text: String, _ pictures: [Request.Picture]) throws -> (Prompt, [Transcript.Segment]) {
    let segments = try userSegments(text, pictures)
    guard !pictures.isEmpty else {
        return (Prompt(text), segments)
    }
    guard #available(macOS 27.0, iOS 27.0, *) else {
        throw InvalidRequest(errorDescription: "Pictures need macOS 27 or later.")
    }
    let attachments = try pictures.map { picture in
        let (image, orientation) = try decodePicture(picture)
        return Attachment(image, orientation: orientation)
    }
    let prompt = Prompt {
        if !text.isEmpty {
            text
        }
        attachments
    }
    return (prompt, segments)
}

/// Decodes a picture with Image I/O, which reads PNG, JPEG, GIF, WebP and HEIC among others, with its orientation.
private func decodePicture(_ picture: Request.Picture) throws -> (CGImage, CGImagePropertyOrientation?) {
    guard let source = CGImageSourceCreateWithData(picture.data as CFData, nil),
          let image = CGImageSourceCreateImageAtIndex(source, 0, nil) else {
        throw InvalidRequest(errorDescription: "A picture of type '\(picture.mediaType)' could not be decoded.")
    }
    let properties = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any]
    let orientation = (properties?[kCGImagePropertyOrientation] as? UInt32).flatMap(CGImagePropertyOrientation.init(rawValue:))
    return (image, orientation)
}
