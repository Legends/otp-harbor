using System.Runtime.InteropServices;
using TOTP.Platform.Linux.Security;

namespace TOTP.Tests.Unix;

public sealed class LinuxAuthenticationRuntimeTests
{
    [Theory]
    [InlineData(0, 0, LinuxPamAuthenticationStatus.Failed)]
    [InlineData(1, 0, LinuxPamAuthenticationStatus.Failed)]
    [InlineData(2, 0, LinuxPamAuthenticationStatus.Succeeded)]
    [InlineData(2, 1, LinuxPamAuthenticationStatus.Failed)]
    [InlineData(2, 2, LinuxPamAuthenticationStatus.Unavailable)]
    [InlineData(2, 3, LinuxPamAuthenticationStatus.Cancelled)]
    public async Task PolkitRequiresChallengeBeforePrompt(int initial, int interactive, LinuxPamAuthenticationStatus expected)
    {
        var calls = new List<bool>();
        var status = await LinuxSystemAuthentication.RequireChallengeAsync(prompt =>
        {
            calls.Add(prompt);
            return Task.FromResult(prompt ? interactive : initial);
        });
        Assert.Equal(expected, status);
        Assert.Equal(initial == 2 ? new[] { false, true } : new[] { false }, calls);
    }

    [Theory]
    [InlineData(true, false, false, false, 0)]
    [InlineData(false, true, false, false, 2)]
    [InlineData(false, false, false, false, 1)]
    [InlineData(false, false, true, false, 3)]
    [InlineData(true, false, false, true, 1)]
    [InlineData(true, true, false, false, 1)]
    public void FlatpakPolkit_MapsHostResult(bool authorized, bool challenge, bool dismissed, bool temporary, int expected)
    {
        Assert.Equal(expected, FlatpakPolicyKit.GetCheckResult(authorized, challenge, dismissed, temporary));
    }

    [Theory]
    [InlineData("[Context]\nsockets=wayland;fallback-x11;", false)]
    [InlineData("[Session Bus Policy]\norg.freedesktop.PolicyKit1=talk", false)]
    [InlineData("[System Bus Policy]\norg.freedesktop.PolicyKit1=none", false)]
    [InlineData("[System Bus Policy]\norg.freedesktop.PolicyKit1Aux=talk", false)]
    [InlineData("[System Bus Policy]\nother.name=talk\n[Instance]\norg.freedesktop.PolicyKit1=talk", false)]
    [InlineData("[System Bus Policy]\norg.freedesktop.PolicyKit1=talk", true)]
    public void FlatpakPolkit_UsesEffectiveSystemBusPolicy(string metadata, bool expected)
    {
        Assert.Equal(expected, FlatpakPolicyKit.HasAuthorityPermission(metadata.Split('\n')));
    }

    [Theory]
    [InlineData(3, 0)]
    [InlineData(1, 19)]
    [InlineData(2, 19)]
    public void PamConversationHandlesEveryMessageAndOnlyAcknowledgesInformation(int secondStyle, int expected)
    {
        if (!OperatingSystem.IsLinux()) return;
        var messages = Marshal.AllocHGlobal(2 * IntPtr.Size);
        var first = Marshal.AllocHGlobal(2 * IntPtr.Size);
        var second = Marshal.AllocHGlobal(2 * IntPtr.Size);
        var output = Marshal.AllocHGlobal(IntPtr.Size);
        try
        {
            Marshal.WriteInt32(first, 4);
            Marshal.WriteInt32(second, secondStyle);
            Marshal.WriteIntPtr(messages, first);
            Marshal.WriteIntPtr(messages, IntPtr.Size, second);
            Marshal.WriteIntPtr(output, IntPtr.Zero);
            Assert.Equal(expected, LinuxPamAuthenticationRuntime.Conversation(2, messages, output, IntPtr.Zero));
            var responses = Marshal.ReadIntPtr(output);
            if (expected == 0)
            {
                Assert.NotEqual(IntPtr.Zero, responses);
                try
                {
                    Assert.Equal(IntPtr.Zero, Marshal.ReadIntPtr(responses));
                    Assert.Equal(IntPtr.Zero, Marshal.ReadIntPtr(responses, 2 * IntPtr.Size));
                }
                finally { Marshal.FreeHGlobal(responses); }
            }
            else Assert.Equal(IntPtr.Zero, responses);
        }
        finally
        {
            Marshal.FreeHGlobal(output);
            Marshal.FreeHGlobal(second);
            Marshal.FreeHGlobal(first);
            Marshal.FreeHGlobal(messages);
        }
    }
}
