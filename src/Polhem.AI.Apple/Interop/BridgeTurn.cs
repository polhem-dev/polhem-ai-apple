using System.Text.Json.Serialization;

namespace Polhem.AI.Apple.Interop;

/// <summary>An earlier message of the conversation. <see cref="Role"/> is <c>user</c> or <c>assistant</c>.</summary>
internal sealed record BridgeTurn(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("text")] string Text);
