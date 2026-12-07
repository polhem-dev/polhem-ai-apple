using Polhem.AI.Apple.Interop;

namespace Polhem.AI.Apple.UnitTests;

/// <summary>
/// A bridge that replays a fixed list of text pieces and then a status, standing in for the native model. With
/// <see cref="WaitForCancel"/> set it sends the pieces and then waits until it is cancelled, like a model that is still
/// generating.
/// </summary>
internal sealed class ScriptedBridge : IAppleIntelligenceBridge
{
    private readonly string[] _texts;
    private readonly BridgeStatus _status;
    private readonly string? _message;

    public ScriptedBridge(params string[] texts)
        : this(BridgeStatus.Completed, null, texts)
    {
    }

    public ScriptedBridge(BridgeStatus status, string? message, params string[] texts)
    {
        _status = status;
        _message = message;
        _texts = texts;
    }

    public BridgeAvailability Availability { get; init; } = BridgeAvailability.Available;

    public bool WaitForCancel { get; init; }

    public BridgeRequest? LastRequest { get; private set; }

    public Operation? LastOperation { get; private set; }

    public BridgeAvailability GetAvailability() => Availability;

    public int GetContextSize() => 4096;

    public bool ImagesSupported { get; init; } = true;

    public bool SupportsImages() => ImagesSupported;

    public IBridgeOperation Respond(BridgeRequest request, Action<string> onText, Action<BridgeStatus, string?> onDone)
    {
        LastRequest = request;
        foreach (var text in _texts)
        {
            onText(text);
        }

        var operation = new Operation(onDone);
        LastOperation = operation;
        if (!WaitForCancel)
        {
            operation.Finish(_status, _message);
        }

        return operation;
    }

    internal sealed class Operation(Action<BridgeStatus, string?> onDone) : IBridgeOperation
    {
        private int _finished;

        public bool WasCancelled { get; private set; }

        public void Cancel()
        {
            WasCancelled = true;
            Finish(BridgeStatus.Cancelled, null);
        }

        public void Finish(BridgeStatus status, string? message)
        {
            if (Interlocked.Exchange(ref _finished, 1) == 0)
            {
                onDone(status, message);
            }
        }
    }
}
