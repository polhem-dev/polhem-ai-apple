# Polhem.AI.Apple

**English** | [繁體中文](README.zh-TW.md)

[![NuGet](https://img.shields.io/nuget/v/Polhem.AI.Apple.svg)](https://www.nuget.org/packages/Polhem.AI.Apple)
[![Build CI](https://github.com/polhem-dev/polhem-ai-apple/actions/workflows/build-ci.yml/badge.svg)](https://github.com/polhem-dev/polhem-ai-apple/actions/workflows/build-ci.yml)
[![Quality Gate Status](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=alert_status)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Bugs](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=bugs)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Vulnerabilities](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=vulnerabilities)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=code_smells)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Coverage](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=coverage)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)

Use Apple's on-device Foundation Models, the model behind Apple Intelligence, from any .NET application through the
standard [Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) `IChatClient`
abstraction.

- **Private and free to run.** The model runs on the user's Mac, iPhone or iPad. There is no API key, no account, no server and no
  per-token cost, and the conversation never leaves the device.
- **A standard `IChatClient`.** Streaming, tool calling, structured output and the `ChatClientBuilder` pipeline work as
  they do with any other provider, so switching between this model and a cloud model is a matter of which client you
  create.
- **No platform-specific target framework.** A plain `net10.0` application, such as an Avalonia or console app, can use
  it, and so can an iOS app that targets `net10.0-ios`, such as an Avalonia app for iPhone and iPad. It needs neither
  MAUI nor a local server.
- **Safe to reference everywhere.** On any other platform the package loads and reports the model as unavailable, so a
  cross-platform application ships one build and offers the model only where it runs.
- **Trimming and Native AOT compatible.**

Apple publishes the model only as a Swift API. The package carries a small native bridge
([native/AppleIntelligenceBridge.swift](native/AppleIntelligenceBridge.swift)) and calls it through P/Invoke.

## Contents

- [Requirements](#requirements)
- [Installation](#installation)
- [Quick start](#quick-start)
- [Usage](#usage)
- [Feature support](#feature-support)
- [Working with a small model](#working-with-a-small-model)
- [Deployment](#deployment)
- [Compared with Microsoft.Maui.Essentials.AI](#compared-with-microsoftmauiessentialsai)
- [Versioning](#versioning)
- [Building from source](#building-from-source)
- [License](#license)

## Requirements

| | |
|---|---|
| .NET | .NET 10 or later |
| To run the model | macOS 26 or later on Apple Silicon, or iOS 26 or later on an iPhone or iPad that supports Apple Intelligence, with Apple Intelligence turned on in Settings and its model downloaded |
| Tool choice `RequireAny` or a specific function | macOS 27 or iOS 27 or later |
| Other platforms, including Mac Catalyst | The package loads; `GetAvailability()` reports why the model cannot be used, and requests fail with `AppleIntelligenceException` |

## Installation

```bash
dotnet add package Polhem.AI.Apple
```

## Quick start

```csharp
using Microsoft.Extensions.AI;
using Polhem.AI.Apple;

using var client = new AppleIntelligenceChatClient();
if (client.GetAvailability() != AppleIntelligenceAvailability.Available)
{
    Console.WriteLine("Apple Intelligence is not available on this device.");
    return;
}

await foreach (var update in client.GetStreamingResponseAsync(
    [new(ChatRole.System, "Answer briefly."), new(ChatRole.User, "What is Markdown?")]))
{
    Console.Write(update.Text);
}
```

[samples/AppleIntelligenceConsole](samples/AppleIntelligenceConsole) is a small terminal chat for trying the model by
hand.

## Usage

### Checking availability

Whether the model can be used depends on the device and on the user's settings, and it can change while the
application runs: the model may finish downloading, or the user may turn Apple Intelligence on. Ask
`GetAvailability()` when you are about to offer the model rather than caching the answer, and tell the user what to do
when it is not available:

```csharp
string? reason = client.GetAvailability() switch
{
    AppleIntelligenceAvailability.Available => null,
    AppleIntelligenceAvailability.AppleIntelligenceNotEnabled => "Turn on Apple Intelligence in System Settings.",
    AppleIntelligenceAvailability.ModelNotReady => "The model is still downloading. Try again later.",
    _ => "This device cannot run Apple Intelligence.",
};
```

### Tool calling

Functions in `ChatOptions.Tools` are offered to the model. When it calls them, the response ends with a
`FunctionCallContent` for each call, and `UseFunctionInvocation()` runs them and sends the results back, as with any
other client:

```csharp
using var client = new AppleIntelligenceChatClient()
    .AsBuilder()
    .UseFunctionInvocation()
    .Build();

var getWeather = AIFunctionFactory.Create(
    (string city) => $"Sunny and 31°C in {city}.", "get_weather", "Gets the current weather for a city.");

var response = await client.GetResponseAsync(
    "What's the weather in Taipei?", new ChatOptions { Tools = [getWeather] });
Console.WriteLine(response.Text);
```

### Structured output

`GetResponseAsync<T>` asks the model for JSON that matches the schema of `T` and deserializes it:

```csharp
var review = await client.GetResponseAsync<BookReview>(
    "Review the novel Dune in one sentence, with a score from 1 to 5.");
Console.WriteLine($"{review.Result.Score}: {review.Result.Summary}");

record BookReview(string Summary, int Score);
```

The JSON arrives in one piece when the response is complete, also when streaming. The model reads a subset of JSON
Schema; see [JSON Schema support](#json-schema-support).

### Pictures and text files

A user message can carry files as `DataContent`. Pictures go to the model as pictures, which needs macOS 27 or iOS 27 or later;
ask `SupportsImages()` before offering them, since a request with a picture throws `NotSupportedException` where the
model cannot see:

```csharp
if (client.SupportsImages())
{
    var photo = new DataContent(File.ReadAllBytes("receipt.jpg"), "image/jpeg");
    var response = await client.GetResponseAsync(
        [new(ChatRole.User, [new TextContent("What is the total on this receipt?"), photo])]);
    Console.WriteLine(response.Text);
}
```

The model scales pictures down itself, so one costs at most about 150 tokens of its context. Text files (`text/*` and
`application/json`) are read as UTF-8 and sent as text, each in a `<file name="…">` element; they work on macOS 26 and iOS 26 too,
but count against the small context in full. The model reads no other files, such as PDF.

### Dependency injection

Register the client like any other `IChatClient`. `AddChatClient` comes from the
[Microsoft.Extensions.AI](https://www.nuget.org/packages/Microsoft.Extensions.AI) package:

```csharp
builder.Services
    .AddChatClient(new AppleIntelligenceChatClient())
    .UseFunctionInvocation();
```

To fall back to another model where Apple Intelligence is not available, choose the client when the application
starts:

```csharp
var apple = new AppleIntelligenceChatClient();
IChatClient client = apple.GetAvailability() == AppleIntelligenceAvailability.Available
    ? apple
    : CreateCloudClient(); // any other IChatClient
```

### Handling errors

A failed request throws `AppleIntelligenceException`, whose `Kind` says what went wrong, so the application can give
the user a useful message:

```csharp
try
{
    var response = await client.GetResponseAsync(messages);
}
catch (AppleIntelligenceException ex) when (ex.Kind == AppleIntelligenceErrorKind.ContextSizeExceeded)
{
    // Send less: a selection or a summary instead of the whole document.
}
catch (AppleIntelligenceException ex) when (ex.Kind == AppleIntelligenceErrorKind.GuardrailViolation)
{
    // The system's safety guardrails blocked the prompt or the response.
}
```

`AppleIntelligenceErrorKind` lists every kind. Cancelling the token stops the model and throws
`OperationCanceledException`.

While streaming, the model can revise text it has already sent. Streamed text cannot be taken back, so when the
response ends that way, `GetStreamingResponseAsync` throws with `AppleIntelligenceErrorKind.StreamRevised` after the
last update instead of completing with text that is not the model's response. `GetResponseAsync` returns the final
response in that case.

## Feature support

| Feature | Support |
|---------|---------|
| Text conversations, streamed or whole | ✅ Each request carries the whole conversation, as with other `IChatClient` implementations |
| System messages and `ChatOptions.Instructions` | ✅ Become the model's instructions |
| `Temperature`, `MaxOutputTokens` | ✅ |
| Tools (`AIFunction` in `ChatOptions.Tools`) | ✅ `ChatToolMode.RequireAny` or a specific function needs macOS 27 or iOS 27 or later |
| Structured output (`ChatResponseFormatJson` with a schema, `GetResponseAsync<T>`) | ✅ A subset of JSON Schema |
| Cancellation | ✅ Stops the model |
| `ChatClientMetadata` through `GetService` | ✅ Provider `apple`, model `apple-on-device` |
| Pictures in user messages (`DataContent` with `image/*`) | ✅ macOS 27 or iOS 27 or later; ask `SupportsImages()` |
| Text files in user messages (`text/*`, `application/json`) | ✅ Sent as text |
| Other files (PDF, …) and content by URL (`UriContent`) | ❌ Throws `NotSupportedException` |
| JSON output without a schema, tools other than functions | ❌ Throws `NotSupportedException` |
| iOS and iPadOS | ✅ In an app that targets `net10.0-ios` |

Content the client cannot send to the model throws `NotSupportedException` rather than being dropped silently. The
exception is files in assistant and tool messages, which are left out.

### JSON Schema support

Tool parameters and response formats are JSON Schema, of which the model reads a subset:

- **Supported:** objects, strings, numbers, booleans, arrays, string enums, nested objects and references to
  definitions. A nullable type is sent as its non-null type.
- **Not supported**, throwing `NotSupportedException`: alternatives (`oneOf`, `allOf`, a value of several types) and
  a value with no type.
- **Ignored:** `pattern` and limits such as `minLength`; the model is not held to them.
- **Every property is sent as required,** because an optional property can keep the model generating without end. The
  model gives a value for each, so a parameter's default is not used and a nullable value is never null. Where a value
  can be left out, accept an empty one instead. A property that refers to a type through `$ref` keeps what the schema
  says, so a type that refers to itself can end.

## Working with a small model

The on-device model is small, and so is its context, which the conversation and the response share.
`GetContextSize()` returns it in tokens.

- **Send less.** Pass a selection or a summary rather than a long document. A request that does not fit fails with
  `AppleIntelligenceErrorKind.ContextSizeExceeded`.
- **Offer few tools,** each with a clear name and description. The model sometimes answers in text where it should
  have called a tool.
- **Verify, don't trust.** Let the user check what the model did rather than relying on its account of it: it may, for
  example, say a change was accepted when it was only proposed.
- **Pick tasks that suit it:** summaries, questions about a text, short rewrites and extracting a few fields.

## Deployment

The native bridge, `libPolhemAppleIntelligence.dylib`, ships in the package under `runtimes/osx-arm64/native`, where
.NET finds it when the application runs and copies it when the application is published.

A single-file publish (`PublishSingleFile`) keeps it as a separate file, which must stay next to the executable, for
example in the `Contents/MacOS` folder of an `.app` bundle. Without it, `GetAvailability()` reports
`UnsupportedPlatform` and requests fail with `AppleIntelligenceErrorKind.Unavailable`. To embed it in the executable instead, publish with
`-p:IncludeNativeLibrariesForSelfExtract=true`.

On iOS the bridge is a framework, `libPolhemAppleIntelligence.framework`, which the package carries under
`runtimes/ios/native` for devices and `runtimes/iossimulator/native` for the simulator. The .NET iOS SDK embeds it in
the app's `Frameworks` folder and signs it with the app, so an app that references the package needs no setup.

## Compared with Microsoft.Maui.Essentials.AI

Microsoft's [Microsoft.Maui.Essentials.AI](https://learn.microsoft.com/dotnet/maui/ai/chat/apple) also provides an
`IChatClient` for this model. When this was written, its Apple client
shipped only for the iOS, Mac Catalyst and macOS target frameworks (`net11.0-ios` and the like), and only as a
preview.

| | Polhem.AI.Apple | Microsoft.Maui.Essentials.AI |
|---|---|---|
| Target framework | `net10.0`, which iOS apps on `net10.0-ios` also take | Platform target frameworks (`net11.0-ios`, `net11.0-macos`, …) |
| Works in Avalonia, console and other non-MAUI apps | ✅ | Only in apps that target those frameworks |
| Images | ✅ macOS 27 or iOS 27 or later | ✅ |
| iOS | ✅ | ✅ |
| Mac Catalyst | ❌ | ✅ |

An application that already targets those frameworks can use Microsoft's package; this one is for plain `net10.0`
applications, and for iOS apps on .NET 10 that do not use MAUI.

## Versioning

The package follows [Semantic Versioning](https://semver.org/). It is at 0.x, so a minor version may still change the
API; the [CHANGELOG](CHANGELOG.md) says when it does.

## Building from source

On macOS, with the Xcode that [native/build.sh](native/build.sh) names:

```bash
dotnet build Polhem.AI.Apple.slnx --configuration Release
dotnet test Polhem.AI.Apple.slnx --configuration Release --no-build
```

The build compiles the native bridge itself: the macOS library and the iOS frameworks for devices and the simulator,
so that Xcode needs its iOS SDK as well. On other platforms the library builds and its tests run, but the package
cannot be packed.

Issues and pull requests are welcome; see the polhem-dev
[contributing guide](https://github.com/polhem-dev/.github/blob/main/CONTRIBUTING.md).

## License

[MIT](LICENSE)
