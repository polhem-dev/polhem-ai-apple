using Microsoft.Extensions.AI;
using Polhem.AI.Apple.Interop;

namespace Polhem.AI.Apple.UnitTests;

/// <summary>The client over a scripted bridge: how it builds requests, streams text and reports failures.</summary>
public class AppleIntelligenceChatClientTests
{
    [Fact(DisplayName = "System messages and the options' instructions become the instructions, in order")]
    public void CreateRequest_JoinsInstructions()
    {
        var request = AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.System, "Be brief."), new(ChatRole.User, "Hi")],
            new ChatOptions { Instructions = "Answer in Markdown." });

        Assert.Equal("Answer in Markdown.\n\nBe brief.", request.Instructions);
    }

    [Fact(DisplayName = "Without instructions none are sent")]
    public void CreateRequest_NoInstructions()
    {
        var request = AppleIntelligenceChatClient.CreateRequest([new(ChatRole.User, "Hi")], null);

        Assert.Null(request.Instructions);
    }

    [Fact(DisplayName = "The last user message is the prompt and the earlier messages are the history")]
    public void CreateRequest_SplitsHistoryAndPrompt()
    {
        var request = AppleIntelligenceChatClient.CreateRequest(
            [
                new(ChatRole.User, "My name is Ming."),
                new(ChatRole.Assistant, "Hello, Ming!"),
                new(ChatRole.User, "What is my name?"),
            ],
            null);

        Assert.Equal("What is my name?", request.Prompt);
        Assert.Equal(
            [new BridgeTurn("user", "My name is Ming."), new BridgeTurn("assistant", "Hello, Ming!")],
            request.History);
    }

    [Fact(DisplayName = "Messages without text are left out of the history")]
    public void CreateRequest_SkipsMessagesWithoutText()
    {
        var request = AppleIntelligenceChatClient.CreateRequest(
            [
                new(ChatRole.User, "First"),
                new(ChatRole.Assistant, [new UsageContent(new UsageDetails { TotalTokenCount = 3 })]),
                new(ChatRole.User, "Second"),
            ],
            null);

        Assert.Equal([new BridgeTurn("user", "First")], request.History);
    }

    [Fact(DisplayName = "Temperature and the output limit are passed on")]
    public void CreateRequest_PassesOptions()
    {
        var request = AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.User, "Hi")],
            new ChatOptions { Temperature = 0.5f, MaxOutputTokens = 200 });

        Assert.Equal(0.5, request.Temperature);
        Assert.Equal(200, request.MaximumResponseTokens);
    }

    [Fact(DisplayName = "A conversation that does not end with a user message is rejected")]
    public void CreateRequest_RequiresUserLast()
    {
        Assert.Throws<ArgumentException>(() => AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.User, "Hi"), new(ChatRole.Assistant, "Hello")], null));
        Assert.Throws<ArgumentException>(() => AppleIntelligenceChatClient.CreateRequest([], null));
    }

    [Fact(DisplayName = "Streaming rejects a conversation it cannot send when called, before any update is read")]
    public async Task Streaming_RejectsWhenCalled()
    {
        using var client = new AppleIntelligenceChatClient(new ScriptedBridge("Hi"));

        var error = Assert.Throws<ArgumentException>(() => client.GetStreamingResponseAsync([new(ChatRole.Assistant, "Hello")]));
        Assert.Equal("messages", error.ParamName);
        Assert.Throws<ArgumentNullException>(() => client.GetStreamingResponseAsync(null!));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetResponseAsync([new(ChatRole.Assistant, "Hello")]));
    }

    [Fact(DisplayName = "Tools other than functions and a JSON format without a schema are not supported")]
    public void CreateRequest_RejectsUnsupported()
    {
        Assert.Throws<NotSupportedException>(() => AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.User, "Hi")], new ChatOptions { Tools = [new HostedWebSearchTool()] }));
        Assert.Throws<NotSupportedException>(() => AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.User, "Hi")], new ChatOptions { ResponseFormat = ChatResponseFormat.Json }));
    }

    [Fact(DisplayName = "Streaming yields each piece of text as an assistant update of one response, then a stop")]
    public async Task Streaming_YieldsPieces()
    {
        using var client = new AppleIntelligenceChatClient(new ScriptedBridge("Hel", "lo", "!"));

        var updates = new List<ChatResponseUpdate>();
        await foreach (var update in client.GetStreamingResponseAsync([new(ChatRole.User, "Hi")]))
        {
            updates.Add(update);
        }

        Assert.Equal(["Hel", "lo", "!", ""], updates.Select(u => u.Text));
        Assert.All(updates, u => Assert.Equal(ChatRole.Assistant, u.Role));
        Assert.Single(updates.Select(u => u.ResponseId).Distinct());
        Assert.Equal(ChatFinishReason.Stop, updates[^1].FinishReason);
    }

    [Fact(DisplayName = "A response joins the pieces into one assistant message")]
    public async Task Response_JoinsPieces()
    {
        using var client = new AppleIntelligenceChatClient(new ScriptedBridge("Hel", "lo", "!"));

        var response = await client.GetResponseAsync([new(ChatRole.User, "Hi")]);

        Assert.Equal("Hello!", response.Text);
        Assert.Equal(ChatRole.Assistant, Assert.Single(response.Messages).Role);
        Assert.Equal(ChatFinishReason.Stop, response.FinishReason);
    }

    [Theory(DisplayName = "A failure of the model throws with its kind and message")]
    [InlineData(BridgeStatus.ContextSizeExceeded, AppleIntelligenceErrorKind.ContextSizeExceeded)]
    [InlineData(BridgeStatus.GuardrailViolation, AppleIntelligenceErrorKind.GuardrailViolation)]
    [InlineData(BridgeStatus.UnsupportedLanguage, AppleIntelligenceErrorKind.UnsupportedLanguage)]
    [InlineData(BridgeStatus.Unavailable, AppleIntelligenceErrorKind.Unavailable)]
    [InlineData(BridgeStatus.RateLimited, AppleIntelligenceErrorKind.RateLimited)]
    [InlineData(BridgeStatus.Refusal, AppleIntelligenceErrorKind.Refusal)]
    [InlineData(BridgeStatus.InvalidRequest, AppleIntelligenceErrorKind.Failed)]
    [InlineData(BridgeStatus.Failed, AppleIntelligenceErrorKind.Failed)]
    internal async Task Failure_Throws(BridgeStatus status, AppleIntelligenceErrorKind kind)
    {
        using var client = new AppleIntelligenceChatClient(new ScriptedBridge(status, "It went wrong."));

        var ex = await Assert.ThrowsAsync<AppleIntelligenceException>(
            () => client.GetResponseAsync([new(ChatRole.User, "Hi")]));

        Assert.Equal(kind, ex.Kind);
        Assert.Equal("It went wrong.", ex.Message);
    }

    [Fact(DisplayName = "Streaming a response the model revised after sending it yields the pieces, then throws StreamRevised")]
    public async Task Streaming_RevisedAfterSent_Throws()
    {
        using var client = new AppleIntelligenceChatClient(new ScriptedBridge(BridgeStatus.StreamRevised, "abd", "ab", "c"));

        var texts = new List<string>();
        var ex = await Assert.ThrowsAsync<AppleIntelligenceException>(async () =>
        {
            await foreach (var update in client.GetStreamingResponseAsync([new(ChatRole.User, "Hi")]))
            {
                texts.Add(update.Text);
            }
        });

        Assert.Equal(["ab", "c"], texts);
        Assert.Equal(AppleIntelligenceErrorKind.StreamRevised, ex.Kind);
        Assert.DoesNotContain("abd", ex.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "A response the model revised after sending part of it completes with the final text")]
    public async Task Response_RevisedAfterSent_ReturnsFinalText()
    {
        using var client = new AppleIntelligenceChatClient(new ScriptedBridge(BridgeStatus.StreamRevised, "abd", "ab", "c"));

        var response = await client.GetResponseAsync([new(ChatRole.User, "Hi")]);

        Assert.Equal("abd", response.Text);
        Assert.Equal(ChatRole.Assistant, Assert.Single(response.Messages).Role);
        Assert.Equal(ChatFinishReason.Stop, response.FinishReason);
    }

    [Fact(DisplayName = "Cancelling the token stops the model and throws OperationCanceledException")]
    public async Task Cancel_StopsTheModel()
    {
        var bridge = new ScriptedBridge("Hel") { WaitForCancel = true };
        using var client = new AppleIntelligenceChatClient(bridge);
        using var cts = new CancellationTokenSource();

        var received = new List<string>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var update in client.GetStreamingResponseAsync([new(ChatRole.User, "Hi")], cancellationToken: cts.Token))
            {
                received.Add(update.Text);
                await cts.CancelAsync();
            }
        });

        Assert.Equal(["Hel"], received);
        Assert.True(bridge.LastOperation!.WasCancelled);
    }

    [Fact(DisplayName = "Stopping reading early stops the model")]
    public async Task EarlyExit_StopsTheModel()
    {
        var bridge = new ScriptedBridge("Hel", "lo") { WaitForCancel = true };
        using var client = new AppleIntelligenceChatClient(bridge);

        await foreach (var _ in client.GetStreamingResponseAsync([new(ChatRole.User, "Hi")]))
        {
            break;
        }

        Assert.True(bridge.LastOperation!.WasCancelled);
    }

    [Fact(DisplayName = "An already cancelled token throws without starting the model")]
    public async Task CancelledToken_DoesNotStart()
    {
        var bridge = new ScriptedBridge("Hi");
        using var client = new AppleIntelligenceChatClient(bridge);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GetResponseAsync([new(ChatRole.User, "Hi")], cancellationToken: new CancellationToken(true)));

        Assert.Null(bridge.LastRequest);
    }

    [Theory(DisplayName = "Availability maps every value the bridge reports")]
    [InlineData(BridgeAvailability.Available, AppleIntelligenceAvailability.Available)]
    [InlineData(BridgeAvailability.UnsupportedOperatingSystem, AppleIntelligenceAvailability.UnsupportedPlatform)]
    [InlineData(BridgeAvailability.DeviceNotEligible, AppleIntelligenceAvailability.DeviceNotEligible)]
    [InlineData(BridgeAvailability.AppleIntelligenceNotEnabled, AppleIntelligenceAvailability.AppleIntelligenceNotEnabled)]
    [InlineData(BridgeAvailability.ModelNotReady, AppleIntelligenceAvailability.ModelNotReady)]
    [InlineData(BridgeAvailability.Unknown, AppleIntelligenceAvailability.Unknown)]
    internal void Availability_Maps(BridgeAvailability reported, AppleIntelligenceAvailability expected)
    {
        using var client = new AppleIntelligenceChatClient(new ScriptedBridge { Availability = reported });

        Assert.Equal(expected, client.GetAvailability());
    }

    [Fact(DisplayName = "The metadata names the provider and the model")]
    public void Metadata_IsAvailable()
    {
        using var client = new AppleIntelligenceChatClient(new ScriptedBridge());

        var metadata = client.GetService<ChatClientMetadata>();

        Assert.NotNull(metadata);
        Assert.Equal("apple", metadata.ProviderName);
        Assert.Equal("apple-on-device", metadata.DefaultModelId);
        Assert.Same(client, client.GetService<AppleIntelligenceChatClient>());
        Assert.Null(client.GetService<ChatClientMetadata>("key"));
    }
}
