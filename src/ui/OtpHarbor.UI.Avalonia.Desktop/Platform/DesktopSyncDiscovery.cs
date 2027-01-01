using System.Diagnostics;
using System.Globalization;
using System.Net;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Avalonia.Desktop.Platform;

/// <summary>Use the system publisher when available. The listener also supports manual addressing.</summary>
internal sealed class DesktopSyncDiscovery : ISyncDiscovery
{
    public Task<IReadOnlyList<string>> FindAsync(string pin, bool requestsOnly, CancellationToken token) =>
        throw new NotSupportedException();

    public Task<IAsyncDisposable?> AdvertiseAsync(IReadOnlyList<IPAddress> addresses, int port, string pin,
        bool requested, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var tool = OperatingSystem.IsMacOS() ? "/usr/bin/dns-sd" : "/usr/bin/avahi-publish-service";
        if (!File.Exists(tool)) return Task.FromResult<IAsyncDisposable?>(null);
        var start = new ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true };
        if (OperatingSystem.IsMacOS()) start.ArgumentList.Add("-R");
        start.ArgumentList.Add(SyncDiscovery.InstanceName(pin, requested));
        start.ArgumentList.Add(SyncDiscovery.ServiceType);
        if (OperatingSystem.IsMacOS()) start.ArgumentList.Add("local.");
        start.ArgumentList.Add(port.ToString(CultureInfo.InvariantCulture));
        var process = Process.Start(start) ?? throw new IOException("Unable to start DNS-SD.");
        return Task.FromResult<IAsyncDisposable?>(new Advertisement(process));
    }

    private sealed class Advertisement(Process publisher) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            using (publisher)
            {
                if (!publisher.HasExited) publisher.Kill();
                await publisher.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2));
            }
        }
    }
}
