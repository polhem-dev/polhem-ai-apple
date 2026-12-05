using System.Text.Json.Serialization;

namespace Polhem.AI.Apple.Interop;

/// <summary>
/// A tool the model may call. <see cref="Parameters"/> is JSON Schema in the form the framework reads. The names match
/// the <c>ToolSpec</c> struct in native/AppleIntelligenceBridge.swift.
/// </summary>
internal sealed record BridgeTool(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("parameters")] string Parameters);
