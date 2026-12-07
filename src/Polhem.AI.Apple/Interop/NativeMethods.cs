using System.Runtime.InteropServices;

namespace Polhem.AI.Apple.Interop;

/// <summary>
/// The C functions of native/AppleIntelligenceBridge.swift. Their signatures must change with it.
/// </summary>
internal static unsafe partial class NativeMethods
{
    // Resolved as libPolhemAppleIntelligence.dylib: under runtimes/osx-arm64/native for a package reference, or next
    // to the assembly for a project reference.
    private const string LibraryName = "PolhemAppleIntelligence";

    [LibraryImport(LibraryName, EntryPoint = "pai_availability")]
    internal static partial int Availability();

    [LibraryImport(LibraryName, EntryPoint = "pai_supports_images")]
    internal static partial int SupportsImages();

    [LibraryImport(LibraryName, EntryPoint = "pai_context_size")]
    internal static partial int ContextSize();

    [LibraryImport(LibraryName, EntryPoint = "pai_respond", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint Respond(
        string requestJson,
        nint context,
        delegate* unmanaged[Cdecl]<nint, byte*, void> onText,
        delegate* unmanaged[Cdecl]<nint, int, byte*, void> onDone);

    [LibraryImport(LibraryName, EntryPoint = "pai_cancel")]
    internal static partial void Cancel(nint handle);

    [LibraryImport(LibraryName, EntryPoint = "pai_release")]
    internal static partial void Release(nint handle);
}
