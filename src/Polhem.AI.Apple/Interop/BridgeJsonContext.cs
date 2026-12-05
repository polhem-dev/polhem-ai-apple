using System.Text.Json;
using System.Text.Json.Serialization;

namespace Polhem.AI.Apple.Interop;

/// <summary>Source-generated serialization of the bridge's JSON, so the package works trimmed and AOT.</summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(BridgeRequest))]
[JsonSerializable(typeof(List<BridgeToolCall>))]
[JsonSerializable(typeof(Dictionary<string, JsonElement>))]
internal sealed partial class BridgeJsonContext : JsonSerializerContext;
