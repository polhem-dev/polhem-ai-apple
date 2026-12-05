# Polhem.AI.Apple

**English** | [繁體中文](README.zh-TW.md)

[![Build CI](https://github.com/polhem-dev/polhem-ai-apple/actions/workflows/build-ci.yml/badge.svg)](https://github.com/polhem-dev/polhem-ai-apple/actions/workflows/build-ci.yml)

A [Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) `IChatClient` for Apple's
on-device Foundation Models, the model behind Apple Intelligence. The model runs on the device: no key, no server, and
nothing sent over the network.

Apple offers the model only as a Swift API, so the package carries a small native bridge
([native/AppleIntelligenceBridge.swift](native/AppleIntelligenceBridge.swift)) and calls it through P/Invoke. It needs no
MAUI, no platform-specific target framework and no local server: a plain `net10.0` application, such as an Avalonia
desktop app, can use it.

The package is at 0.x: a minor version may still change the API.

## Requirements

- macOS 26 or later on Apple Silicon, with Apple Intelligence turned on and its model downloaded.
- Everywhere else the package loads and reports the model as unavailable, so an application can reference it on every
  platform and offer the model only where it works.

## Example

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

The model reads a subset of JSON Schema, for tool parameters and response formats alike: objects, strings, numbers,
booleans, arrays, string enums, nested objects and nullable values. Alternatives (`oneOf`, `allOf`, a value of several
types) and a value with no type throw `NotSupportedException`; `pattern` and limits such as `minLength` are not
enforced. Every property is sent as required, because an optional one can keep the model generating without end: the
model gives a value for each, so a parameter's default is not used and a nullable value is never null. A property that
refers to a type through `$ref` stays as it was, so a type that refers to itself can end.

Not yet: images, and iOS. They throw `NotSupportedException` rather than being ignored.

The model's context is small: `GetContextSize()` gives it in tokens. Send a selection or a summary rather than a long
document.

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
