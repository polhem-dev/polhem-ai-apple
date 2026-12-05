# Polhem.AI.Apple

**English** | [繁體中文](README.zh-TW.md)

[![Build CI](https://github.com/polhem-dev/polhem-ai-apple/actions/workflows/build-ci.yml/badge.svg)](https://github.com/polhem-dev/polhem-ai-apple/actions/workflows/build-ci.yml)
[![Quality Gate Status](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=alert_status)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Bugs](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=bugs)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Vulnerabilities](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=vulnerabilities)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=code_smells)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Coverage](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=coverage)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![NuGet](https://img.shields.io/nuget/v/Polhem.AI.Apple.svg)](https://www.nuget.org/packages/Polhem.AI.Apple)

A [Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) `IChatClient` for Apple's
on-device Foundation Models, the model behind Apple Intelligence. The model runs on the device: no key, no server, and
nothing sent over the network.

Apple offers the model only as a Swift API, so the package carries a small native bridge
([native/AppleIntelligenceBridge.swift](native/AppleIntelligenceBridge.swift)) and calls it through P/Invoke. It needs no
MAUI, no platform-specific target framework and no local server: a plain `net10.0` application, such as an Avalonia
desktop app, can use it.

The package is at 0.x: a minor version may still change the API.

## Install

```bash
dotnet add package Polhem.AI.Apple
```

## Requirements

- .NET 10.
- macOS 26 or later on Apple Silicon, with Apple Intelligence turned on and its model downloaded.
- Everywhere else the package loads and reports the model as unavailable, so an application can reference it on every
  platform and offer the model only where it works.

## Examples

A conversation, streamed:

```csharp
using Microsoft.Extensions.AI;
using Polhem.AI.Apple;

using var client = new AppleIntelligenceChatClient();
if (client.GetAvailability() != AppleIntelligenceAvailability.Available)
{
    return; // Offer another model instead, or tell the user why (not enabled, still downloading, ...).
}

await foreach (var update in client.GetStreamingResponseAsync(
    [new(ChatRole.System, "Answer in Traditional Chinese."), new(ChatRole.User, "What is Markdown?")]))
{
    Console.Write(update.Text);
}
```

Tools, run by `UseFunctionInvocation()` as with any other client:

```csharp
using var apple = new AppleIntelligenceChatClient();
using var client = apple.AsBuilder().UseFunctionInvocation().Build();

var weather = AIFunctionFactory.Create(
    (string city) => $"Sunny and 31°C in {city}.", "get_weather", "Gets the current weather for a city.");
var response = await client.GetResponseAsync(
    "What's the weather in Taipei?", new ChatOptions { Tools = [weather] });
Console.WriteLine(response.Text);
```

Structured output, as a type:

```csharp
var review = await client.GetResponseAsync<Review>("Review the novel Dune in one sentence, with a score from 1 to 5.");
Console.WriteLine($"{review.Result.Score}: {review.Result.Summary}");

record Review(string Summary, int Score);
```

[samples/AppleIntelligenceConsole](samples/AppleIntelligenceConsole) is a small chat in the terminal to try it by hand.

## What it supports

- Text conversations, streamed or whole. Each request carries the whole conversation, as with other `IChatClient`
  implementations.
- System messages and `ChatOptions.Instructions` as the model's instructions; `Temperature` and `MaxOutputTokens`.
- Tools: functions in `ChatOptions.Tools`. A response in which the model calls them ends with a
  `FunctionCallContent` for each call, so `UseFunctionInvocation()` runs them and sends the results back as with any
  other client. Requiring a call (`ChatToolMode.RequireAny`, or one function) needs macOS 27 or later.
- Structured output: a `ChatResponseFormatJson` with a schema, which includes `GetResponseAsync<T>`. The JSON arrives
  in one piece once the response is complete.
- Cancellation, which stops the model.
- Failures as `AppleIntelligenceException`, whose `Kind` says what went wrong (context exceeded, guardrail, language
  not supported, ...).

Tool parameters and response formats are JSON Schema, of which the model reads a subset:

- **Supported**: objects, strings, numbers, booleans, arrays, string enums, nested objects and references to
  definitions. A nullable type is sent as its non-null type.
- **Refused** with `NotSupportedException`: alternatives (`oneOf`, `allOf`, a value of several types) and a value with
  no type. `pattern` and limits such as `minLength` are not enforced.
- **Every property is sent as required**, because an optional one can keep the model generating without end. The model
  gives a value for each, so a parameter's default is not used and a nullable value is never null; where a value can be
  left out, accept an empty one instead. A property that refers to a type through `$ref` stays as the schema has it, so
  a type that refers to itself can end.

Not yet: images, and iOS. They throw `NotSupportedException` rather than being ignored.

## Using a small model well

The model is small, and its context is too: `GetContextSize()` gives it in tokens.

- Send a selection or a summary rather than a long document. A request that does not fit fails with
  `AppleIntelligenceErrorKind.ContextSizeExceeded`.
- Offer few tools, each with a clear name and description. The model sometimes answers in text where it should have
  called a tool.
- Let the user check what the model did rather than trusting its reply about it: it can, for example, say that a
  change was accepted when it was only proposed.
- It suits short work: summaries, questions about a text, small edits, extracting a few fields.

## Publishing

The package's native bridge, `libPolhemAppleIntelligence.dylib`, is for `osx-arm64`. A single-file publish
(`PublishSingleFile`) leaves it out of the executable, as a separate file that has to stay next to it, for example in
the `Contents/MacOS` folder of an `.app` bundle. Without it, requests throw `AppleIntelligenceException` saying the
native bridge could not be loaded. To put it inside the executable, publish with
`-p:IncludeNativeLibrariesForSelfExtract=true`.

## Compared with Microsoft.Maui.Essentials.AI

Microsoft's [Microsoft.Maui.Essentials.AI](https://learn.microsoft.com/dotnet/maui/ai/chat/apple) also has an
`IChatClient` for this model, with more of its features, such as images. When this was
written, it shipped its Apple client only for the iOS, Mac Catalyst and macOS target frameworks (`net11.0-ios` and the
like), and only as a preview. An application that already targets one of those can use it; this package is for a plain
`net10.0` application.

## Build

On macOS, with the Xcode that [native/build.sh](native/build.sh) names:

```bash
dotnet build Polhem.AI.Apple.slnx --configuration Release
dotnet test Polhem.AI.Apple.slnx --configuration Release --no-build
```

The build compiles the native bridge itself. Elsewhere the library still builds and its tests run, but the package
cannot be packed.

## License

[MIT](LICENSE)
