using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace TOTP.Platform.Linux.Security;

public sealed class LinuxSystemAuthentication(ILogger<LinuxSystemAuthentication> logger) : ILinuxPamAuthenticationRuntime
{
    public const string Action = "io.github.legends.otp-harbor.unlock";
    private readonly bool _isFlatpak = OperatingSystem.IsLinux() && File.Exists("/.flatpak-info");
    public bool IsPlatformSupported => OperatingSystem.IsLinux();
    public bool IsConfigured => IsPlatformSupported && (_isFlatpak
        ? FlatpakPolicyKit.IsConfigured
        : File.Exists("/usr/bin/pkcheck") && File.Exists("/usr/share/polkit-1/actions/io.github.legends.otp-harbor.policy"));

    public async Task<LinuxPamAuthenticationStatus> AuthenticateAsync(CancellationToken cancellationToken = default)
    {
        if (!IsConfigured) return LinuxPamAuthenticationStatus.NotConfigured;
        try
        {
            if (_isFlatpak) return await FlatpakPolicyKit.AuthenticateAsync(cancellationToken);
            var subject = await GetSubjectAsync(cancellationToken);
            return await RequireChallengeAsync(interactive => CheckAsync(subject, interactive, cancellationToken));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning("System authentication unavailable. Failure type: {Type}", ex.GetType().Name);
            return LinuxPamAuthenticationStatus.Unavailable;
        }
    }

    internal static async Task<LinuxPamAuthenticationStatus> RequireChallengeAsync(Func<bool, Task<int>> check)
    {
        // A silent grant or denial cannot prove fresh presence.
        if (await check(false) != 2) return LinuxPamAuthenticationStatus.Failed;
        return await check(true) switch
        {
            0 => LinuxPamAuthenticationStatus.Succeeded,
            3 => LinuxPamAuthenticationStatus.Cancelled,
            2 => LinuxPamAuthenticationStatus.Unavailable,
            _ => LinuxPamAuthenticationStatus.Failed
        };
    }

    private static async Task<string> GetSubjectAsync(CancellationToken cancellationToken)
    {
        var stat = await File.ReadAllTextAsync("/proc/self/stat", cancellationToken);
        // Field 22, counted after the parenthesized comm (field 2).
        var start = ulong.Parse(stat[(stat.LastIndexOf(')') + 2)..].Split(' ')[19], CultureInfo.InvariantCulture);
        return FormattableString.Invariant($"{Environment.ProcessId},{start},{getuid()}");
    }

    internal async Task<bool> IsChallengeAvailableAsync(CancellationToken cancellationToken)
    {
        if (_isFlatpak) return await FlatpakPolicyKit.IsChallengeAvailableAsync(cancellationToken);
        var subject = await GetSubjectAsync(cancellationToken);
        return await CheckAsync(subject, interactive: false, cancellationToken) == 2;
    }

    private async Task<int> CheckAsync(string subject, bool interactive, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo("/usr/bin/pkcheck") { UseShellExecute = false };
        foreach (var argument in new[] { "--action-id", Action, "--process", subject }) start.ArgumentList.Add(argument);
        if (interactive) start.ArgumentList.Add("--allow-user-interaction");
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        try { await process.WaitForExitAsync(token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill();
            await process.WaitForExitAsync();
            throw;
        }
        var exitCode = process.ExitCode;
        if (interactive ? exitCode is not (0 or 3) : exitCode != 2)
            logger.LogWarning("PolicyKit quick-unlock check failed. interactive={Interactive} exit_code={ExitCode}",
                interactive, exitCode);
        return exitCode;
    }

    [DllImport("libc")]
    private static extern uint getuid();
}
