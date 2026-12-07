using System.Text.Json.Serialization;

namespace Polhem.AI.Apple.Interop;

/// <summary>
/// One request to the native bridge, sent as JSON. The property names match the <c>Request</c> struct in
/// native/AppleIntelligenceBridge.swift and must change with it.
/// </summary>
/// <param name="Instructions">The instructions, or <see langword="null"/> without any.</param>
/// <param name="History">The conversation before <paramref name="Prompt"/>.</param>
/// <param name="Prompt">The last user message, or empty when the conversation ends with tool results.</param>
/// <param name="Temperature">The sampling temperature, if set.</param>
/// <param name="MaximumResponseTokens">The most tokens the response may take, if set.</param>
/// <param name="Schema">JSON Schema for a structured response, already in the form the framework reads.</param>
/// <param name="Tools">The tools the model may call.</param>
/// <param name="ToolChoice"><c>required</c> to make the model call one of the tools.</param>
/// <param name="PromptAttachments">The pictures that go with <paramref name="Prompt"/>.</param>
internal sealed record BridgeRequest(
    [property: JsonPropertyName("instructions")] string? Instructions,
    [property: JsonPropertyName("history")] IReadOnlyList<BridgeTurn> History,
    [property: JsonPropertyName("prompt")] string Prompt,
    [property: JsonPropertyName("temperature")] double? Temperature,
    [property: JsonPropertyName("maximumResponseTokens")] int? MaximumResponseTokens,
    [property: JsonPropertyName("schema")] string? Schema = null,
    [property: JsonPropertyName("tools")] IReadOnlyList<BridgeTool>? Tools = null,
    [property: JsonPropertyName("toolChoice")] string? ToolChoice = null,
    [property: JsonPropertyName("promptAttachments")] IReadOnlyList<BridgeAttachment>? PromptAttachments = null)
{
    /// <summary>Gets a value indicating whether the request carries a picture anywhere.</summary>
    public bool HasPictures =>
        PromptAttachments is { Count: > 0 } || History.Any(turn => turn.Attachments is { Count: > 0 });
}
