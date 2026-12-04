using System.Text.Json.Serialization;

namespace Polhem.AI.Apple.Interop;

/// <summary>Source-generated serialization of <see cref="BridgeRequest"/>, so the package works trimmed and AOT.</summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(BridgeRequest))]
internal sealed partial class BridgeJsonContext : JsonSerializerContext;
