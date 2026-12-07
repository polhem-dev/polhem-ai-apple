# Polhem.AI.Apple

Use Apple's on-device Foundation Models, the model behind Apple Intelligence, from any .NET application through the
standard [Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) `IChatClient`
abstraction.

- **Private and free to run.** The model runs on the user's Mac. There is no API key, no account, no server and no
  per-token cost, and the conversation never leaves the device.
- **A standard `IChatClient`.** Streaming, tool calling, structured output and the `ChatClientBuilder` pipeline work as
  they do with any other provider.
- **No platform-specific target framework.** A plain `net10.0` application, such as an Avalonia or console app, can use
  it. It needs neither MAUI nor a local server.
- **Safe to reference everywhere.** On any other platform the package loads and reports the model as unavailable, so a
  cross-platform application ships one build and offers the model only where it runs.
- **Trimming and Native AOT compatible.**

## Requirements

- .NET 10 or later.
- To run the model: macOS 26 or later on Apple Silicon, with Apple Intelligence turned on and its model downloaded.

## Getting started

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

Tools run through `UseFunctionInvocation()`, as with any other client:

```csharp
using var client = new AppleIntelligenceChatClient()
    .AsBuilder()
    .UseFunctionInvocation()
    .Build();

var getWeather = AIFunctionFactory.Create(
    (string city) => $"Sunny and 31°C in {city}.", "get_weather", "Gets the current weather for a city.");

var response = await client.GetResponseAsync(
    "What's the weather in Taipei?", new ChatOptions { Tools = [getWeather] });
```

Structured output deserializes into your own type:

```csharp
var review = await client.GetResponseAsync<BookReview>(
    "Review the novel Dune in one sentence, with a score from 1 to 5.");

record BookReview(string Summary, int Score);
```

## Features

- Text conversations, streamed or whole, with system messages, `ChatOptions.Instructions`, `Temperature` and
  `MaxOutputTokens`.
- Tool calling with `AIFunction`. Requiring a tool call needs macOS 27 or later.
- Structured output with `ChatResponseFormatJson` and `GetResponseAsync<T>`, for a subset of JSON Schema.
- Pictures in user messages on macOS 27 or later (`SupportsImages()` tells), and text files sent as text.
- Cancellation, which stops the model.
- Failures as `AppleIntelligenceException`, whose `Kind` tells, for example, a context overflow from a guardrail
  violation.

Not yet supported: other files such as PDF, and iOS. Content the client cannot send to the model throws `NotSupportedException` rather
than being dropped silently.

The on-device model is small, and so is its context: `GetContextSize()` returns it in tokens. It suits summaries,
questions about a text, short rewrites and extracting a few fields.

## Learn more

- [Documentation](https://github.com/polhem-dev/polhem-ai-apple#readme): availability checks, dependency injection,
  error handling, JSON Schema support, deployment, and a comparison with Microsoft.Maui.Essentials.AI.
- [Changelog](https://github.com/polhem-dev/polhem-ai-apple/blob/main/CHANGELOG.md). The package is at 0.x: a minor
  version may still change the API.
- [Issues](https://github.com/polhem-dev/polhem-ai-apple/issues).
