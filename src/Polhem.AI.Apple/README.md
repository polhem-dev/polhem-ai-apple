# Polhem.AI.Apple

A [Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) `IChatClient` for Apple's
on-device Foundation Models, the model behind Apple Intelligence. No key, no server, nothing sent over the network.

It needs macOS 26 or later on Apple Silicon with Apple Intelligence turned on. Everywhere else it loads and reports the
model as unavailable, so an application can reference it on every platform. A plain `net10.0` application can use it:
no MAUI and no platform-specific target framework.

```csharp
using Microsoft.Extensions.AI;
using Polhem.AI.Apple;

using var client = new AppleIntelligenceChatClient();
if (client.GetAvailability() == AppleIntelligenceAvailability.Available)
{
    await foreach (var update in client.GetStreamingResponseAsync([new(ChatRole.User, "What is Markdown?")]))
    {
        Console.Write(update.Text);
    }
}
```

Text conversations, streaming, instructions, temperature, output limits and cancellation are supported. Tools,
structured output and images are not yet. The model's context is small; `GetContextSize()` gives it in tokens.

Source, documentation and issues: <https://github.com/polhem-dev/polhem-ai-apple>
