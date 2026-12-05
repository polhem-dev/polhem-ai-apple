using System.Text.Json.Serialization;

namespace Polhem.AI.Apple.Interop;

/// <summary>
/// A call of a tool, in a request's history or in the message of <see cref="BridgeStatus.ToolCalls"/>.
/// <see cref="Arguments"/> is a JSON object. The names match the <c>Call</c> struct in
/// native/AppleIntelligenceBridge.swift.
/// </summary>
internal sealed record BridgeToolCall(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("arguments")] string Arguments);
