using System.Text.Json.Serialization;

namespace Polhem.AI.Apple.Interop;

/// <summary>
/// An earlier entry of the conversation. <see cref="Role"/> is <c>user</c> with <see cref="Text"/> and
/// <see cref="Attachments"/>, <c>assistant</c> with <see cref="Text"/>, <c>toolCalls</c> with <see cref="Calls"/>, or
/// <c>toolOutput</c> with <see cref="CallId"/>, <see cref="ToolName"/> and <see cref="Text"/>. The names match the <c>Turn</c> struct in
/// native/AppleIntelligenceBridge.swift.
/// </summary>
internal sealed record BridgeTurn(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("text")] string? Text,
    [property: JsonPropertyName("calls")] IReadOnlyList<BridgeToolCall>? Calls = null,
    [property: JsonPropertyName("callId")] string? CallId = null,
    [property: JsonPropertyName("toolName")] string? ToolName = null,
    [property: JsonPropertyName("attachments")] IReadOnlyList<BridgeAttachment>? Attachments = null)
{
    public const string User = "user";
    public const string Assistant = "assistant";
    public const string ToolCalls = "toolCalls";
    public const string ToolOutput = "toolOutput";
}
