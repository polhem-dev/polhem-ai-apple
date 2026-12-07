namespace Polhem.AI.Apple.Interop;

/// <summary>
/// The calls <see cref="AppleIntelligenceChatClient"/> makes into the native bridge. The tests replace it with a
/// scripted one, so the client is tested without the model.
/// </summary>
internal interface IAppleIntelligenceBridge
{
    BridgeAvailability GetAvailability();

    int GetContextSize();

    bool SupportsImages();

    /// <summary>
    /// Starts a response. <paramref name="onText"/> receives each new piece of text and <paramref name="onDone"/> is
    /// called exactly once at the end, on any thread, possibly before this method returns.
    /// </summary>
    IBridgeOperation Respond(BridgeRequest request, Action<string> onText, Action<BridgeStatus, string?> onDone);
}
