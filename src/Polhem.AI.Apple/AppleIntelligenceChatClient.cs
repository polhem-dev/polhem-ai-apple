using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.AI;
using Polhem.AI.Apple.Interop;

namespace Polhem.AI.Apple;

/// <summary>
/// An <see cref="IChatClient"/> for Apple's on-device Foundation Models, the model behind Apple Intelligence.
/// </summary>
/// <remarks>
/// <para>
/// The model runs on the device, needs no key and sends nothing over the network. It needs macOS 26 or later on Apple
/// Silicon with Apple Intelligence turned on; call <see cref="GetAvailability"/> before offering it, since on any other
/// device every request fails with <see cref="AppleIntelligenceErrorKind.Unavailable"/>.
/// </para>
/// <para>
/// Each request is independent: the whole conversation is sent every time, as with other <see cref="IChatClient"/>
/// implementations. The model's context is small (see <see cref="GetContextSize"/>), so long conversations or documents
/// fail with <see cref="AppleIntelligenceErrorKind.ContextSizeExceeded"/>.
/// </para>
/// <para>
/// Text is supported, not images. System messages and <see cref="ChatOptions.Instructions"/> become the model's
/// instructions; <see cref="ChatOptions.Temperature"/> and <see cref="ChatOptions.MaxOutputTokens"/> are passed on.
/// </para>
/// <para>
/// Functions in <see cref="ChatOptions.Tools"/> are offered to the model. A response in which the model calls them
/// ends with a <see cref="FunctionCallContent"/> for each call and <see cref="ChatFinishReason.ToolCalls"/>, for the
/// caller to run them, as <c>FunctionInvokingChatClient</c> does; the next request carries the results. Requiring a
/// tool call (<see cref="ChatToolMode.RequireAny"/> or a specific function) needs macOS 27 or later.
/// </para>
/// <para>
/// A <see cref="ChatResponseFormatJson"/> with a schema makes the model answer with JSON that matches it, sent as one
/// piece of text when the response is complete. The model reads a subset of JSON Schema; a schema it cannot follow,
/// a JSON format without a schema, and tools other than functions throw <see cref="NotSupportedException"/>.
/// </para>
/// </remarks>
public sealed class AppleIntelligenceChatClient : IChatClient
{
    private const string ProviderName = "apple";
    private const string ModelId = "apple-on-device";

    private readonly IAppleIntelligenceBridge _bridge;
    private readonly ChatClientMetadata _metadata = new(ProviderName, defaultModelId: ModelId);

    /// <summary>Initializes a new client for the system's on-device model.</summary>
    public AppleIntelligenceChatClient()
        : this(NativeAppleIntelligenceBridge.Instance)
    {
    }

    internal AppleIntelligenceChatClient(IAppleIntelligenceBridge bridge)
    {
        _bridge = bridge;
    }

    /// <summary>Reports whether the on-device model can be used now.</summary>
    /// <remarks>
    /// The answer can change while the application runs, for example when the model finishes downloading or the user
    /// turns Apple Intelligence on, so ask again rather than caching it.
    /// </remarks>
    /// <returns>Whether the model is available, or why not.</returns>
    public AppleIntelligenceAvailability GetAvailability() => _bridge.GetAvailability() switch
    {
        BridgeAvailability.Available => AppleIntelligenceAvailability.Available,
        BridgeAvailability.UnsupportedOperatingSystem => AppleIntelligenceAvailability.UnsupportedPlatform,
        BridgeAvailability.DeviceNotEligible => AppleIntelligenceAvailability.DeviceNotEligible,
        BridgeAvailability.AppleIntelligenceNotEnabled => AppleIntelligenceAvailability.AppleIntelligenceNotEnabled,
        BridgeAvailability.ModelNotReady => AppleIntelligenceAvailability.ModelNotReady,
        _ => AppleIntelligenceAvailability.Unknown,
    };

    /// <summary>Gets the size of the model's context, in tokens, which the conversation and the response share.</summary>
    /// <returns>The context size, or 0 when the model is not available.</returns>
    public int GetContextSize() => _bridge.GetContextSize();

    /// <inheritdoc />
    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        await GetStreamingResponseAsync(messages, options, cancellationToken).ToChatResponseAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return StreamAsync(CreateRequest(messages, options), cancellationToken);
    }

    private async IAsyncEnumerable<ChatResponseUpdate> StreamAsync(
        BridgeRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var texts = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
        var status = BridgeStatus.Completed;
        string? message = null;
        var operation = _bridge.Respond(
            request,
            text => texts.Writer.TryWrite(text),
            (doneStatus, doneMessage) =>
            {
                // Written before the channel completes, so the reader sees them once it has read everything.
                status = doneStatus;
                message = doneMessage;
                texts.Writer.TryComplete();
            });

        var responseId = Guid.NewGuid().ToString("N");
        var messageId = Guid.NewGuid().ToString("N");
        var createdAt = DateTimeOffset.UtcNow;
        var finished = false;
        try
        {
            using (cancellationToken.Register(static state => ((IBridgeOperation)state!).Cancel(), operation))
            {
                // The token is not passed here: cancelling stops the model, which then completes the channel.
                await foreach (var text in texts.Reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
                {
                    yield return new ChatResponseUpdate(ChatRole.Assistant, text)
                    {
                        ResponseId = responseId,
                        MessageId = messageId,
                        CreatedAt = createdAt,
                        ModelId = ModelId,
                    };
                }
            }

            finished = true;
        }
        finally
        {
            // The caller stopped reading early: the model has no one to answer, so it is stopped.
            if (!finished)
            {
                operation.Cancel();
            }
        }

        List<AIContent> calls = [];
        switch (status)
        {
            case BridgeStatus.Completed:
                break;
            case BridgeStatus.ToolCalls:
                calls = ToFunctionCalls(message);
                break;
            case BridgeStatus.Cancelled:
                throw new OperationCanceledException(cancellationToken);
            default:
                throw new AppleIntelligenceException(ToErrorKind(status), message ?? $"The on-device model failed ({status}).");
        }

        yield return new ChatResponseUpdate
        {
            Role = ChatRole.Assistant,
            Contents = calls,
            ResponseId = responseId,
            MessageId = messageId,
            CreatedAt = createdAt,
            ModelId = ModelId,
            FinishReason = calls.Count > 0 ? ChatFinishReason.ToolCalls : ChatFinishReason.Stop,
        };
    }

    /// <inheritdoc />
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (serviceKey is not null)
        {
            return null;
        }

        if (serviceType == typeof(ChatClientMetadata))
        {
            return _metadata;
        }

        return serviceType.IsInstanceOfType(this) ? this : null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        // Nothing to release: each request owns its native state and frees it when it ends.
    }

    internal static BridgeRequest CreateRequest(IEnumerable<ChatMessage> messages, ChatOptions? options)
    {
        var (tools, toolChoice) = CreateTools(options);
        var schema = options?.ResponseFormat switch
        {
            ChatResponseFormatJson { Schema: { } json } => FoundationModelsSchema.Prepare(json, "the response format"),
            ChatResponseFormatJson => throw new NotSupportedException(
                "The on-device model client needs a JSON schema for a JSON response format."),
            _ => null,
        };

        var instructions = new List<string>();
        if (!string.IsNullOrWhiteSpace(options?.Instructions))
        {
            instructions.Add(options.Instructions);
        }

        var turns = new List<BridgeTurn>();
        var callNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var message in messages)
        {
            if (message.Role == ChatRole.System)
            {
                if (!string.IsNullOrWhiteSpace(message.Text))
                {
                    instructions.Add(message.Text);
                }
            }
            else
            {
                AddTurns(message, turns, callNames, nameof(messages));
            }
        }

        var (prompt, history) = SplitPrompt(turns, nameof(messages));
        return new BridgeRequest(
            instructions.Count == 0 ? null : string.Join("\n\n", instructions),
            history,
            prompt,
            options?.Temperature,
            options?.MaxOutputTokens,
            schema,
            tools,
            toolChoice);
    }

    /// <summary>Adds what the model reads of a user, assistant or tool message to <paramref name="turns"/>.</summary>
    private static void AddTurns(ChatMessage message, List<BridgeTurn> turns, Dictionary<string, string> callNames, string paramName)
    {
        if (message.Role != ChatRole.User && message.Role != ChatRole.Assistant && message.Role != ChatRole.Tool)
        {
            throw new NotSupportedException(
                $"The on-device model client does not support messages with the role '{message.Role}'.");
        }

        // A message with no text, such as one that carried only usage or an image, has nothing the model can read,
        // so its text is left out.
        if (message.Role != ChatRole.Tool && !string.IsNullOrEmpty(message.Text))
        {
            turns.Add(new BridgeTurn(message.Role == ChatRole.User ? BridgeTurn.User : BridgeTurn.Assistant, message.Text));
        }

        var calls = message.Contents.OfType<FunctionCallContent>().ToList();
        if (calls.Count > 0)
        {
            foreach (var call in calls)
            {
                callNames[call.CallId] = call.Name;
            }

            turns.Add(new BridgeTurn(BridgeTurn.ToolCalls, null, [.. calls.Select(c => new BridgeToolCall(c.CallId, c.Name, ArgumentsJson(c.Arguments)))]));
        }

        foreach (var result in message.Contents.OfType<FunctionResultContent>())
        {
            if (!callNames.TryGetValue(result.CallId, out var name))
            {
                throw new ArgumentException(
                    $"The result for the call '{result.CallId}' has no call of that id before it in the conversation.", paramName);
            }

            turns.Add(new BridgeTurn(BridgeTurn.ToolOutput, ResultText(result.Result), CallId: result.CallId, ToolName: name));
        }
    }

    /// <summary>
    /// Splits the turns into the prompt and the history before it: the last user message is the prompt, and after the
    /// tools' results the model goes on with no new prompt.
    /// </summary>
    private static (string Prompt, IReadOnlyList<BridgeTurn> History) SplitPrompt(List<BridgeTurn> turns, string paramName) => turns switch
    {
        [.., { Role: BridgeTurn.User } last] => (last.Text!, turns[..^1]),
        [.., { Role: BridgeTurn.ToolOutput }] => (string.Empty, turns),
        _ => throw new ArgumentException(
            "The conversation must end with a user message that has text, or with the results of tool calls.", paramName),
    };

    private static (IReadOnlyList<BridgeTool>? Tools, string? Choice) CreateTools(ChatOptions? options)
    {
        if (options?.Tools is not { Count: > 0 } offered || options.ToolMode is NoneChatToolMode)
        {
            return (null, null);
        }

        var functions = offered.Select(tool => tool as AIFunctionDeclaration ?? throw new NotSupportedException(
            $"The on-device model client supports only functions as tools, not '{tool.Name}'.")).ToList();
        string? choice = null;
        if (options.ToolMode is RequiredChatToolMode required)
        {
            if (!OperatingSystem.IsMacOSVersionAtLeast(27))
            {
                throw new NotSupportedException("Requiring the on-device model to call a tool needs macOS 27 or later.");
            }

            choice = "required";
            if (required.RequiredFunctionName is { } name)
            {
                // The framework can require a call but not of a given function, so only that function is offered.
                functions = [functions.Find(f => string.Equals(f.Name, name, StringComparison.Ordinal))
                    ?? throw new ArgumentException($"The required function '{name}' is not among the tools.", nameof(options))];
            }
        }

        return ([.. functions.Select(f => new BridgeTool(
            f.Name, f.Description, FoundationModelsSchema.Prepare(f.JsonSchema, $"the parameters of '{f.Name}'")))], choice);
    }

    private static string ArgumentsJson(IDictionary<string, object?>? arguments) =>
        arguments is null ? "{}" : JsonSerializer.Serialize(arguments, AIJsonUtilities.DefaultOptions.GetTypeInfo(typeof(IDictionary<string, object?>)));

    private static string ResultText(object? result) => result switch
    {
        null => string.Empty,
        string text => text,
        JsonElement element => element.GetRawText(),
        _ => JsonSerializer.Serialize(result, AIJsonUtilities.DefaultOptions.GetTypeInfo(typeof(object))),
    };

    private static List<AIContent> ToFunctionCalls(string? message)
    {
        var calls = message is null ? null : JsonSerializer.Deserialize(message, BridgeJsonContext.Default.ListBridgeToolCall);
        return [.. (calls ?? []).Select(call => FunctionCallContent.CreateFromParsedArguments(
            call.Arguments, call.Id, call.Name, ParseArguments))];
    }

    private static Dictionary<string, object?>? ParseArguments(string json) =>
        JsonSerializer.Deserialize(json, BridgeJsonContext.Default.DictionaryStringJsonElement)?
            .ToDictionary(p => p.Key, p => (object?)p.Value, StringComparer.Ordinal);

    private static AppleIntelligenceErrorKind ToErrorKind(BridgeStatus status) => status switch
    {
        BridgeStatus.Unavailable => AppleIntelligenceErrorKind.Unavailable,
        BridgeStatus.ContextSizeExceeded => AppleIntelligenceErrorKind.ContextSizeExceeded,
        BridgeStatus.GuardrailViolation => AppleIntelligenceErrorKind.GuardrailViolation,
        BridgeStatus.UnsupportedLanguage => AppleIntelligenceErrorKind.UnsupportedLanguage,
        BridgeStatus.RateLimited => AppleIntelligenceErrorKind.RateLimited,
        BridgeStatus.Refusal => AppleIntelligenceErrorKind.Refusal,
        _ => AppleIntelligenceErrorKind.Failed,
    };
}
