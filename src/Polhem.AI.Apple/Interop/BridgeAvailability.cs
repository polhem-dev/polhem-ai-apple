namespace Polhem.AI.Apple.Interop;

/// <summary>
/// The values <c>pai_availability</c> returns. They mirror the <c>Availability</c> enum in
/// native/AppleIntelligenceBridge.swift and must change with it.
/// </summary>
internal enum BridgeAvailability
{
    Available = 0,
    UnsupportedOperatingSystem = 1,
    DeviceNotEligible = 2,
    AppleIntelligenceNotEnabled = 3,
    ModelNotReady = 4,
    Unknown = 9,
}
