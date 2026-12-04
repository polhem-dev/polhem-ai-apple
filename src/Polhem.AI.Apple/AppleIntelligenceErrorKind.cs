namespace Polhem.AI.Apple;

/// <summary>What went wrong in a request, as carried by <see cref="AppleIntelligenceException.Kind"/>.</summary>
public enum AppleIntelligenceErrorKind
{
    /// <summary>A failure the framework did not classify further.</summary>
    Failed,

    /// <summary>
    /// The model cannot be used. <see cref="AppleIntelligenceChatClient.GetAvailability"/> tells why.
    /// </summary>
    Unavailable,

    /// <summary>
    /// The conversation and the response do not fit in the model's context.
    /// <see cref="AppleIntelligenceChatClient.GetContextSize"/> gives its size.
    /// </summary>
    ContextSizeExceeded,

    /// <summary>The system's safety guardrails blocked the prompt or the response.</summary>
    GuardrailViolation,

    /// <summary>The model does not support the language of the conversation.</summary>
    UnsupportedLanguage,

    /// <summary>The system is limiting requests, for example for an application in the background.</summary>
    RateLimited,

    /// <summary>The model declined to answer.</summary>
    Refusal,
}
