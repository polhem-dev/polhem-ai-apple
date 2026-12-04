namespace Polhem.AI.Apple;

/// <summary>
/// The exception <see cref="AppleIntelligenceChatClient"/> throws when the on-device model fails a request.
/// </summary>
public sealed class AppleIntelligenceException : Exception
{
    /// <summary>Initializes a new instance with the kind of failure and the framework's description of it.</summary>
    /// <param name="kind">What went wrong.</param>
    /// <param name="message">The description of the failure.</param>
    public AppleIntelligenceException(AppleIntelligenceErrorKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    /// <summary>What went wrong.</summary>
    public AppleIntelligenceErrorKind Kind { get; }
}
