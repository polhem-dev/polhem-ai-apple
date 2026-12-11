# Changelog

**English** | [繁體中文](CHANGELOG.zh-TW.md)

Notable changes to the Polhem.AI.Apple package, a few lines per version. Each version links to its release notes
under [`docs/en/changelogs/`](docs/en/changelogs/), which describe every change in full. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

## [0.5.0] - 2026-12-11

Details: [docs/en/changelogs/0.5.0.md](docs/en/changelogs/0.5.0.md)

- iOS and iPadOS: the package now carries the native bridge as a framework for devices and the simulator, so an app
  that targets `net10.0-ios` can use the model on iOS 26 or later. Requiring a tool call and pictures need iOS 27 there,
  as they need macOS 27 on a Mac (#21).

## [0.4.1] - 2026-12-08

Details: [docs/en/changelogs/0.4.1.md](docs/en/changelogs/0.4.1.md)

- A streamed response that the model revises after its last piece was sent now ends with an `AppleIntelligenceException`
  of the new kind `AppleIntelligenceErrorKind.StreamRevised`; before, it completed with the text already sent, which
  differed from the model's response. `GetResponseAsync` returns the final response in that case (#18).
- Streaming no longer stops sending text when a piece joins the character before it, such as a combining accent or the
  next part of an emoji sequence.

## [0.4.0] - 2026-12-07

Details: [docs/en/changelogs/0.4.0.md](docs/en/changelogs/0.4.0.md)

- Pictures in user messages: `DataContent` with an `image/*` media type goes to the model as a picture, on macOS 27
  or later. `AppleIntelligenceChatClient.SupportsImages()` tells whether the model reads pictures; where it does not, a
  request with a picture throws `NotSupportedException`. A user message may now carry only pictures.
- Text files in user messages (`text/*`, `application/json`) are read as UTF-8 and sent as text in a `file` element.
  Other files, and content by URL (`UriContent`), throw `NotSupportedException`; before, files were left out without a
  word.
- README rewritten for the nuget.org page and the repository: features, requirements, availability checks,
  dependency injection, error handling, a feature support table, deployment and a comparison with
  Microsoft.Maui.Essentials.AI. The package README no longer says that tools and structured output are unsupported.

## [0.3.3] - 2026-12-06

Details: [docs/en/changelogs/0.3.3.md](docs/en/changelogs/0.3.3.md)

- A request with tools that is too long for the model's context fails with
  `AppleIntelligenceErrorKind.ContextSizeExceeded`, as one without tools does. On macOS 27.2 the framework reports it
  with an error of a type it does not make public, which the client reported as `Failed`. Needs macOS 26.4 or later,
  which can count tokens.

## [0.3.2] - 2026-12-06

Details: [docs/en/changelogs/0.3.2.md](docs/en/changelogs/0.3.2.md)

- A response that ends with tool calls recorded reports them, however it ended. A response stops at a tool call
  because the framework ends it when a tool throws, which it does not promise; if it went on instead, the calls would
  have been dropped without a word.

## [0.3.1] - 2026-12-05

Details: [docs/en/changelogs/0.3.1.md](docs/en/changelogs/0.3.1.md)

- `GetStreamingResponseAsync` reads the conversation and options when it is called, and throws then for ones it cannot
  send, a null conversation included, rather than when the updates are first read. `GetResponseAsync` still returns a
  failed task.
- README: installing, examples for tools and structured output, publishing, and using a small model well.

## [0.3.0] - 2026-12-05

Details: [docs/en/changelogs/0.3.0.md](docs/en/changelogs/0.3.0.md)

- Every property of a schema is sent as required. An array of objects whose properties were all optional kept the
  model generating without end, until macOS refused every model request for memory pressure.
- **Changed**: the model gives a value for every property, so a parameter's default is not used and a nullable value
  is never null. A property that refers to a type through `$ref` keeps what the schema said.

## [0.2.0] - 2026-12-05

Details: [docs/en/changelogs/0.2.0.md](docs/en/changelogs/0.2.0.md)

- Tools: the model can call the functions in `ChatOptions.Tools`, which `UseFunctionInvocation()` runs as with any
  other client. Requiring a call needs macOS 27 or later.
- Structured output: a `ChatResponseFormatJson` with a schema, including `GetResponseAsync<T>`.

## [0.1.0] - 2026-12-05

Details: [docs/en/changelogs/0.1.0.md](docs/en/changelogs/0.1.0.md)

- First release. `AppleIntelligenceChatClient`, an `IChatClient` for Apple's on-device Foundation Models: text conversations, streamed
  or whole, with instructions, `Temperature`, `MaxOutputTokens` and cancellation. `GetAvailability()` says whether the
  model can be used and why not, and `GetContextSize()` gives the model's context in tokens. Failures are thrown as
  `AppleIntelligenceException`, whose `Kind` says what went wrong.
