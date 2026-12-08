namespace Polhem.AI.Apple.Interop;

/// <summary>
/// The statuses the native done callback reports. They mirror the <c>Status</c> enum in
/// native/AppleIntelligenceBridge.swift and must change with it.
/// </summary>
internal enum BridgeStatus
{
    Completed = 0,
    Cancelled = 1,
    ContextSizeExceeded = 2,
    GuardrailViolation = 3,
    UnsupportedLanguage = 4,
    Unavailable = 5,
    InvalidRequest = 6,
    RateLimited = 7,
    Refusal = 8,

    /// <summary>The model called tools; the message is a JSON array of <see cref="BridgeToolCall"/>.</summary>
    ToolCalls = 10,

    /// <summary>
    /// The framework revised text that had already been streamed, so the pieces sent are not the final response; the
    /// message is the final response.
    /// </summary>
    StreamRevised = 11,
    Failed = 99,
}
