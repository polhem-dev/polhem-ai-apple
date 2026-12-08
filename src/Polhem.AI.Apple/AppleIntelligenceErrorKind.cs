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

    /// <summary>
    /// While streaming, the model revised text it had already sent, so the text received is not its final response.
    /// </summary>
    /// <remarks>
    /// Streamed text cannot be taken back, so the response fails at its end instead of completing with the wrong text.
    /// Only <see cref="AppleIntelligenceChatClient.GetStreamingResponseAsync"/> reports it:
    /// <see cref="AppleIntelligenceChatClient.GetResponseAsync"/> returns the final response. Sending the request again,
    /// or without streaming, is the remedy.
    /// </remarks>
    StreamRevised,
}
