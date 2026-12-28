using TOTP.Camera.OpenCv;

namespace TOTP.Tests.Services;

public sealed class OpenCvNativeRuntimeProbeTests
{
    [Fact]
    public void Probe_LoadsAlignedWindowsNativeRuntime()
    {
        var result = OpenCvNativeRuntimeProbe.Probe();

        Assert.True(result.IsAvailable);
        Assert.Equal("4.14.0", result.Version);
    }
}
