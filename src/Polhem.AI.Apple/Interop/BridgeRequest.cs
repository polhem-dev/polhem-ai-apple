using System.Text.Json.Serialization;

namespace Polhem.AI.Apple.Interop;

/// <summary>
/// One request to the native bridge, sent as JSON. The property names match the <c>Request</c> struct in
/// native/AppleIntelligenceBridge.swift and must change with it.
/// </summary>
internal sealed record BridgeRequest(
    [property: JsonPropertyName("instructions")] string? Instructions,
    [property: JsonPropertyName("history")] IReadOnlyList<BridgeTurn> History,
    [property: JsonPropertyName("prompt")] string Prompt,
    [property: JsonPropertyName("temperature")] double? Temperature,
    [property: JsonPropertyName("maximumResponseTokens")] int? MaximumResponseTokens);
