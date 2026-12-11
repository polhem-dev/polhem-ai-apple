using System.Runtime.CompilerServices;
using System.Text;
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
/// Silicon, or iOS 26 or later on an iPhone or iPad that supports Apple Intelligence, with Apple Intelligence turned on; call <see cref="GetAvailability"/> before offering it, since on any other
/// device every request fails with <see cref="AppleIntelligenceErrorKind.Unavailable"/>.
/// </para>
/// <para>
/// Each request is independent: the whole conversation is sent every time, as with other <see cref="IChatClient"/>
/// implementations. The model's context is small (see <see cref="GetContextSize"/>), so long conversations or documents
/// fail with <see cref="AppleIntelligenceErrorKind.ContextSizeExceeded"/>.
/// </para>
/// <para>
/// System messages and <see cref="ChatOptions.Instructions"/> become the model's instructions;
/// <see cref="ChatOptions.Temperature"/> and <see cref="ChatOptions.MaxOutputTokens"/> are passed on.
/// </para>
/// <para>
/// User messages may carry files as <see cref="DataContent"/>. Pictures (<c>image/*</c>) go to the model as pictures,
/// which needs macOS 27 or iOS 27 or later (see <see cref="SupportsImages"/>). Text files (<c>text/*</c> and
/// <c>application/json</c>) are read as UTF-8 and sent as text, each wrapped in a <c>file</c> element that gives its
/// name, in the place the content has in the message. The model reads no other files, so other types, and pictures
/// given by URL (<see cref="UriContent"/>), throw <see cref="NotSupportedException"/>. Files in other messages are
/// left out.
/// </para>
/// <para>
/// Functions in <see cref="ChatOptions.Tools"/> are offered to the model. A response in which the model calls them
/// ends with a <see cref="FunctionCallContent"/> for each call and <see cref="ChatFinishReason.ToolCalls"/>, for the
/// caller to run them, as <c>FunctionInvokingChatClient</c> does; the next request carries the results. Requiring a
/// tool call (<see cref="ChatToolMode.RequireAny"/> or a specific function) needs macOS 27 or iOS 27 or later.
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

    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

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

    /// <summary>Reports whether the model reads pictures in user messages.</summary>
    /// <remarks>
    /// Pictures need macOS 27 or iOS 27 or later and a model that can see them. Like <see cref="GetAvailability"/>, the answer can
    /// change while the application runs, so ask again rather than caching it. A request with a picture throws
    /// <see cref="NotSupportedException"/> when this is <see langword="false"/>.
    /// </remarks>
    /// <returns><see langword="true"/> when pictures can be sent.</returns>
    public bool SupportsImages() => _bridge.SupportsImages();

    /// <summary>Gets the size of the model's context, in tokens, which the conversation and the response share.</summary>
    /// <returns>The context size, or 0 when the model is not available.</returns>
    public int GetContextSize() => _bridge.GetContextSize();

    /// <inheritdoc />
    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        await RespondAsync(messages, options, streaming: false, cancellationToken).ToChatResponseAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    /// <remarks>
    /// When the model revises text it has already sent, the response throws <see cref="AppleIntelligenceException"/>
    /// with <see cref="AppleIntelligenceErrorKind.StreamRevised"/> at its end, since streamed text cannot be taken back.
    /// </remarks>
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        RespondAsync(messages, options, streaming: true, cancellationToken);

    /// <summary>
    /// Validates the request when called and returns its updates. Without <paramref name="streaming"/>, the text comes
    /// in one update at the end, so a response the model revised after sending part of it still completes with the
    /// final text.
    /// </summary>
    private IAsyncEnumerable<ChatResponseUpdate> RespondAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options, bool streaming, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var request = CreateRequest(messages, options);
        if (request.HasPictures && !_bridge.SupportsImages())
        {
            throw new NotSupportedException(
                "The on-device model reads pictures on macOS 27 or iOS 27 or later, with a model that can see them; check SupportsImages first.");
        }

        return StreamAsync(request, streaming, cancellationToken);
    }

    private async IAsyncEnumerable<ChatResponseUpdate> StreamAsync(
        BridgeRequest request, bool streaming, [EnumeratorCancellation] CancellationToken cancellationToken)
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
        var buffered = new StringBuilder();
        try
        {
            using (cancellationToken.Register(static state => ((IBridgeOperation)state!).Cancel(), operation))
            {
                // The token is not passed here: cancelling stops the model, which then completes the channel.
                await foreach (var text in texts.Reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
                {
                    if (!streaming)
                    {
                        buffered.Append(text);
                        continue;
                    }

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
            case BridgeStatus.StreamRevised when !streaming:
                // Nothing has reached the caller yet, so the final response replaces the pieces.
                buffered.Clear().Append(message);
                break;
            case BridgeStatus.StreamRevised:
                throw new AppleIntelligenceException(
                    AppleIntelligenceErrorKind.StreamRevised,
                    "The on-device model revised text it had already streamed, so the text received is not its final response.");
            case BridgeStatus.Cancelled:
                throw new OperationCanceledException(cancellationToken);
            default:
                throw new AppleIntelligenceException(ToErrorKind(status), message ?? $"The on-device model failed ({status}).");
        }

        List<AIContent> contents = buffered.Length > 0 ? [new TextContent(buffered.ToString()), .. calls] : calls;
        yield return new ChatResponseUpdate
        {
            Role = ChatRole.Assistant,
            Contents = contents,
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

        var (prompt, pictures, history) = SplitPrompt(turns, nameof(messages));
        return new BridgeRequest(
            instructions.Count == 0 ? null : string.Join("\n\n", instructions),
            history,
            prompt,
            options?.Temperature,
            options?.MaxOutputTokens,
            schema,
            tools,
            toolChoice,
            pictures);
    }

    /// <summary>Adds what the model reads of a user, assistant or tool message to <paramref name="turns"/>.</summary>
    private static void AddTurns(ChatMessage message, List<BridgeTurn> turns, Dictionary<string, string> callNames, string paramName)
    {
        if (message.Role != ChatRole.User && message.Role != ChatRole.Assistant && message.Role != ChatRole.Tool)
        {
            throw new NotSupportedException(
                $"The on-device model client does not support messages with the role '{message.Role}'.");
        }

        if (message.Role == ChatRole.User)
        {
            AddUserTurn(message, turns);
        }
        else if (message.Role == ChatRole.Assistant && !string.IsNullOrEmpty(message.Text))
        {
            // An assistant message with no text, such as one that carried only usage, has nothing the model can read.
            turns.Add(new BridgeTurn(BridgeTurn.Assistant, message.Text));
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
    /// Adds a user message as a turn of its text, its text files and its pictures, or nothing when it has none.
    /// </summary>
    private static void AddUserTurn(ChatMessage message, List<BridgeTurn> turns)
    {
        var parts = new List<string>();
        var text = new StringBuilder();
        List<BridgeAttachment>? pictures = null;
        foreach (var content in message.Contents)
        {
            switch (content)
            {
                case TextContent textContent:
                    text.Append(textContent.Text);
                    break;
                case DataContent data when data.HasTopLevelMediaType("image"):
                    (pictures ??= []).Add(new BridgeAttachment(data.MediaType, data.Data));
                    break;
                case DataContent data when IsTextFile(data.MediaType):
                    FlushText(text, parts);
                    parts.Add(FileText(data));
                    break;
                case DataContent data:
                    throw new NotSupportedException(
                        $"The on-device model reads pictures and text files, not files of the type '{data.MediaType}'.");
                case UriContent uri:
                    throw new NotSupportedException(
                        $"The on-device model client does not fetch files by URL ('{uri.MediaType}'); send the content as a DataContent.");
            }
        }

        FlushText(text, parts);
        if (parts.Count > 0 || pictures is not null)
        {
            turns.Add(new BridgeTurn(BridgeTurn.User, string.Join("\n\n", parts), Attachments: pictures));
        }
    }

    private static void FlushText(StringBuilder text, List<string> parts)
    {
        if (text.Length > 0)
        {
            parts.Add(text.ToString());
            text.Clear();
        }
    }

    private static bool IsTextFile(string mediaType)
    {
        var type = mediaType.Split(';', 2)[0].Trim();
        return type.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
            || string.Equals(type, "application/json", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The content of a text file, wrapped in a <c>file</c> element that gives its name.</summary>
    private static string FileText(DataContent data)
    {
        string content;
        try
        {
            content = s_strictUtf8.GetString(data.Data.Span).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException ex)
        {
            throw new ArgumentException($"The file '{data.Name}' of the type '{data.MediaType}' is not UTF-8 text.", ex);
        }

        var name = System.Security.SecurityElement.Escape(data.Name ?? "attachment");
        return $"<file name=\"{name}\">\n{content}\n</file>";
    }

    /// <summary>
    /// Splits the turns into the prompt and the history before it: the last user message is the prompt, and after the
    /// tools' results the model goes on with no new prompt.
    /// </summary>
    private static (string Prompt, IReadOnlyList<BridgeAttachment>? Pictures, IReadOnlyList<BridgeTurn> History) SplitPrompt(List<BridgeTurn> turns, string paramName) => turns switch
    {
        [.., { Role: BridgeTurn.User } last] => (last.Text!, last.Attachments, turns[..^1]),
        [.., { Role: BridgeTurn.ToolOutput }] => (string.Empty, null, turns),
        _ => throw new ArgumentException(
            "The conversation must end with a user message that has text or a file, or with the results of tool calls.", paramName),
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
            if (!OperatingSystem.IsMacOSVersionAtLeast(27) && !OperatingSystem.IsIOSVersionAtLeast(27))
            {
                throw new NotSupportedException("Requiring the on-device model to call a tool needs macOS 27 or iOS 27 or later.");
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
