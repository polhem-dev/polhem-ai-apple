namespace Polhem.AI.Apple.Interop;

/// <summary>A response in progress, returned by <see cref="IAppleIntelligenceBridge.Respond"/>.</summary>
internal interface IBridgeOperation
{
    /// <summary>
    /// Asks the model to stop. The done callback still runs, with <see cref="BridgeStatus.Cancelled"/> unless the
    /// response finished first. Calling it after the end has no effect.
    /// </summary>
    void Cancel();
}
