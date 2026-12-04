using System.Runtime.InteropServices;
using Microsoft.Extensions.AI;

namespace Polhem.AI.Apple.UnitTests;

/// <summary>
/// The real native bridge, without generating text: these tests check that the library loads and that a request
/// travels through the C ABI and back. They never ask a working model for an answer.
/// </summary>
public class NativeBridgeTests
{
    private static bool IsAppleSilicon =>
        OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    [Fact(DisplayName = "Availability is reported without throwing, and as unsupported off Apple Silicon Macs")]
    public void Availability_IsReported()
    {
        using var client = new AppleIntelligenceChatClient();

        var availability = client.GetAvailability();

        if (IsAppleSilicon)
        {
            // NOTE: On a Mac the native library must have loaded; an unsupported platform here means it did not.
            Assert.NotEqual(AppleIntelligenceAvailability.UnsupportedPlatform, availability);
        }
        else
        {
            Assert.Equal(AppleIntelligenceAvailability.UnsupportedPlatform, availability);
        }
    }

    [Fact(DisplayName = "Where the model is unavailable, a request fails with Unavailable through the native bridge")]
    public async Task Request_WhenUnavailable_Fails()
    {
        using var client = new AppleIntelligenceChatClient();
        if (client.GetAvailability() == AppleIntelligenceAvailability.Available)
        {
            // A working model would answer, and the tests do not call a real model.
            return;
        }

        var ex = await Assert.ThrowsAsync<AppleIntelligenceException>(
            () => client.GetResponseAsync([new(ChatRole.System, "Be brief."), new(ChatRole.User, "Hi")]));

        Assert.Equal(AppleIntelligenceErrorKind.Unavailable, ex.Kind);
        Assert.False(string.IsNullOrEmpty(ex.Message));
    }
}
