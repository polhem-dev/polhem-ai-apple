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
    Failed = 99,
}
