using System.Text.Json.Serialization;

namespace Polhem.AI.Apple.Interop;

/// <summary>
/// A picture in a user turn or the prompt, with its bytes sent in base64. The names match the <c>Picture</c> struct in
/// native/AppleIntelligenceBridge.swift.
/// </summary>
internal sealed record BridgeAttachment(
    [property: JsonPropertyName("mediaType")] string MediaType,
    [property: JsonPropertyName("data")] ReadOnlyMemory<byte> Data);
