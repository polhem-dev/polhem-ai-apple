using System.Runtime.InteropServices;

namespace Polhem.AI.Apple.Interop;

/// <summary>
/// The C functions of native/AppleIntelligenceBridge.swift. Their signatures must change with it.
/// </summary>
internal static unsafe partial class NativeMethods
{
    // On macOS, resolved as libPolhemAppleIntelligence.dylib: under runtimes/osx-arm64/native for a package reference,
    // or next to the assembly for a project reference. On iOS, see UseIosFramework.
    private const string LibraryName = "PolhemAppleIntelligence";

    // The .NET iOS SDK puts the frameworks under runtimes/ios/native and runtimes/iossimulator/native into the app's
    // Frameworks folder, which is on the app's run path but not among the places .NET probes for a library name.
    private const string IosFramework = "@rpath/libPolhemAppleIntelligence.framework/libPolhemAppleIntelligence";

    /// <summary>
    /// Loads the imports from the bridge's framework, for iOS. Call it before the first import is used; a static
    /// constructor of this class would not do, because calling an import does not run it.
    /// </summary>
    internal static void UseIosFramework()
    {
        NativeLibrary.SetDllImportResolver(typeof(NativeMethods).Assembly, (name, _, _) =>
            string.Equals(name, LibraryName, StringComparison.Ordinal) && NativeLibrary.TryLoad(IosFramework, out var handle)
                ? handle
                : 0);
    }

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
