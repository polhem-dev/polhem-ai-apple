using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Polhem.AI.Apple.Interop;

/// <summary>The bridge that calls native/AppleIntelligenceBridge.swift through <see cref="NativeMethods"/>.</summary>
internal sealed unsafe class NativeAppleIntelligenceBridge : IAppleIntelligenceBridge
{
    // Runs before any member of the bridge, and so before the first native call.
    static NativeAppleIntelligenceBridge()
    {
        if (IsIos)
        {
            NativeMethods.UseIosFramework();
        }
    }

    private NativeAppleIntelligenceBridge()
    {
    }

    public static NativeAppleIntelligenceBridge Instance { get; } = new();

    // `OperatingSystem.IsIOS` is also true on Mac Catalyst, for which no bridge is built.
    private static bool IsIos => OperatingSystem.IsIOS() && !OperatingSystem.IsMacCatalyst();

    // Apple Intelligence runs on Apple Silicon only, so an Intel Mac, or the iOS simulator on one, is left out. Checking
    // first also keeps other platforms from probing for a library that is not there.
    private static bool IsSupportedPlatform =>
        (OperatingSystem.IsMacOS() || IsIos) && RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    public BridgeAvailability GetAvailability()
    {
        if (!IsSupportedPlatform)
        {
            return BridgeAvailability.UnsupportedOperatingSystem;
        }

        try
        {
            return (BridgeAvailability)NativeMethods.Availability();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return BridgeAvailability.UnsupportedOperatingSystem;
        }
    }

    public int GetContextSize()
    {
        if (!IsSupportedPlatform)
        {
            return 0;
        }

        try
        {
            return NativeMethods.ContextSize();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return 0;
        }
    }

    public bool SupportsImages()
    {
        if (!IsSupportedPlatform)
        {
            return false;
        }

        try
        {
            return NativeMethods.SupportsImages() != 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    public IBridgeOperation Respond(BridgeRequest request, Action<string> onText, Action<BridgeStatus, string?> onDone)
    {
        var operation = new NativeOperation(onText, onDone);
        if (!IsSupportedPlatform)
        {
            operation.Complete(BridgeStatus.Unavailable, "Apple Intelligence runs only on macOS and iOS on Apple Silicon.");
            return operation;
        }

        var json = JsonSerializer.Serialize(request, BridgeJsonContext.Default.BridgeRequest);
        nint handle;
        try
        {
            handle = NativeMethods.Respond(json, operation.Context, &OnText, &OnDone);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            operation.Complete(BridgeStatus.Unavailable, "The native bridge of Polhem.AI.Apple could not be loaded.");
            return operation;
        }

        operation.Attach(handle);
        return operation;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnText(nint context, byte* text)
    {
        NativeOperation.FromContext(context).Text(Marshal.PtrToStringUTF8((nint)text) ?? string.Empty);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnDone(nint context, int status, byte* message)
    {
        NativeOperation.FromContext(context).Complete((BridgeStatus)status, Marshal.PtrToStringUTF8((nint)message));
    }

    /// <summary>
    /// One response. The native side may report the end before <see cref="NativeMethods.Respond"/> has returned the
    /// handle, so the handle is released by whichever of <see cref="Attach"/> and <see cref="Complete"/> comes second.
    /// </summary>
    private sealed class NativeOperation : IBridgeOperation
    {
        private readonly Action<string> _onText;
        private readonly Action<BridgeStatus, string?> _onDone;
        private readonly Lock _gate = new();
        private GCHandle _self;
        private nint _handle;
        private bool _completed;

        public NativeOperation(Action<string> onText, Action<BridgeStatus, string?> onDone)
        {
            _onText = onText;
            _onDone = onDone;
            _self = GCHandle.Alloc(this);
        }

        public nint Context => GCHandle.ToIntPtr(_self);

        public static NativeOperation FromContext(nint context) => (NativeOperation)GCHandle.FromIntPtr(context).Target!;

        public void Attach(nint handle)
        {
            lock (_gate)
            {
                if (_completed)
                {
                    NativeMethods.Release(handle);
                }
                else
                {
                    _handle = handle;
                }
            }
        }

        public void Text(string text) => _onText(text);

        public void Complete(BridgeStatus status, string? message)
        {
            lock (_gate)
            {
                _completed = true;
                if (_handle != 0)
                {
                    NativeMethods.Release(_handle);
                    _handle = 0;
                }
            }

            _self.Free();
            _onDone(status, message);
        }

        public void Cancel()
        {
            lock (_gate)
            {
                // IMPORTANT: The handle is cleared when it is released, and the native object behind it is gone after
                // that, so it is used only while the lock shows it is still held.
                if (_handle != 0)
                {
                    NativeMethods.Cancel(_handle);
                }
            }
        }
    }
}
