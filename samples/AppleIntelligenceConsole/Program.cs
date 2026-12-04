// Talks to the on-device model from the terminal, to try the package by hand on a Mac with Apple Intelligence.
//
//   dotnet run --project samples/AppleIntelligenceConsole
//
// Each line you type is sent with the conversation so far; an empty line ends. Ctrl+C stops the answer in progress.

using Microsoft.Extensions.AI;
using Polhem.AI.Apple;

using var client = new AppleIntelligenceChatClient();

var availability = client.GetAvailability();
Console.WriteLine($"Availability: {availability}, context size: {client.GetContextSize()} tokens");
if (availability != AppleIntelligenceAvailability.Available)
{
    return 1;
}

List<ChatMessage> history = [new(ChatRole.System, "You are a concise writing assistant. Answer in the user's language.")];
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Cancel();
};

while (true)
{
    Console.Write("> ");
    var line = Console.ReadLine();
    if (string.IsNullOrWhiteSpace(line))
    {
        return 0;
    }

    history.Add(new(ChatRole.User, line));
    List<ChatResponseUpdate> updates = [];
    try
    {
        await foreach (var update in client.GetStreamingResponseAsync(history, cancellationToken: stop.Token))
        {
            Console.Write(update.Text);
            updates.Add(update);
        }

        history.AddMessages(updates);
    }
    catch (OperationCanceledException)
    {
        Console.Write(" [stopped]");
        history.RemoveAt(history.Count - 1);
    }
    catch (AppleIntelligenceException ex)
    {
        Console.Write($"[{ex.Kind}] {ex.Message}");
        history.RemoveAt(history.Count - 1);
    }

    Console.WriteLine();
    if (!stop.TryReset())
    {
        return 0;
    }
}
