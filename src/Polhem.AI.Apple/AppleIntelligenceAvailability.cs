namespace Polhem.AI.Apple;

/// <summary>
/// Whether Apple's on-device model can be used on this device, as reported by
/// <see cref="AppleIntelligenceChatClient.GetAvailability"/>.
/// </summary>
public enum AppleIntelligenceAvailability
{
    /// <summary>The model is ready.</summary>
    Available,

    /// <summary>
    /// The platform cannot run the model: not macOS or iOS, not Apple Silicon, a macOS or iOS older than 26, or the
    /// native bridge is missing.
    /// </summary>
    UnsupportedPlatform,

    /// <summary>The device does not support Apple Intelligence.</summary>
    DeviceNotEligible,

    /// <summary>The device supports Apple Intelligence, but the user has not turned it on in System Settings.</summary>
    AppleIntelligenceNotEnabled,

    /// <summary>Apple Intelligence is on, but the model is not ready yet, for example while it downloads.</summary>
    ModelNotReady,

    /// <summary>The system reported a reason this version of the package does not know.</summary>
    Unknown,
}
