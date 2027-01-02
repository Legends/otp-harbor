using System.Net;
using Android.Content;
using Android.Net.Nsd;
using Android.Net.Wifi;
using Android.OS;
using Android.Util;

using TOTP.Core.Services.Interfaces;

namespace TOTP.Avalonia.Android;

internal sealed class AndroidSyncDiscovery(Context context) : ISyncDiscovery
{
    public Task<IAsyncDisposable?> AdvertiseAsync(IReadOnlyList<IPAddress> addresses, int port, string pin,
        bool requested, CancellationToken token) =>
        throw new NotSupportedException();

    public async Task<IReadOnlyList<string>> FindAsync(string pin, bool requestsOnly, CancellationToken cancellationToken)
    {
        if (context.GetSystemService(Context.NsdService) is not NsdManager manager) return [];

        // Android versions before T extension 7 need a multicast lock for Wi-Fi discovery.
        using var multicast = !OperatingSystem.IsAndroidVersionAtLeast(34)
            ? (context.ApplicationContext?.GetSystemService(Context.WifiService) as WifiManager)?.CreateMulticastLock("OtpHarborSync")
            : null;
        multicast?.Acquire();
        try
        {
            return await FindOnNetworkAsync(manager, pin, requestsOnly, cancellationToken);
        }
        finally
        {
            if (multicast?.IsHeld == true) multicast.Release();
        }
    }

    private static async Task<IReadOnlyList<string>> FindOnNetworkAsync(NsdManager manager, string pin, bool requestsOnly,
        CancellationToken cancellationToken)
    {
        var listener = new DiscoveryListener(SyncDiscovery.InstanceName(pin, requested: true),
            requestsOnly ? null : SyncDiscovery.InstanceName(pin, requested: false));
        manager.DiscoverServices(SyncDiscovery.ServiceType, NsdProtocol.DnsSd, listener);
        NsdServiceInfo? service;
        try
        {
            service = requestsOnly ? await listener.Found.Task.WaitAsync(cancellationToken) :
                await listener.Found.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        }
        catch (TimeoutException)
        {
            return [];
        }
        finally
        {
            try { manager.StopServiceDiscovery(listener); }
            catch (Java.Lang.IllegalArgumentException)
            {
                // Android may have removed the listener after a discovery start failure.
            }
        }

        if (service is null) return [];
        var resolver = new ResolutionListener();
        // ResolveService supports the Android 9 baseline. The single lookup is bounded below.
#pragma warning disable CS0618, CA1422
        manager.ResolveService(service, resolver);
#pragma warning restore CS0618, CA1422
        try
        {
            return await resolver.Resolved.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        }
        catch (TimeoutException)
        {
            return [];
        }
    }

    private sealed class DiscoveryListener(string requested, string? ready) : Java.Lang.Object, NsdManager.IDiscoveryListener
    {
        public TaskCompletionSource<NsdServiceInfo?> Found { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnDiscoveryStarted(string? serviceType) { }
        public void OnDiscoveryStopped(string? serviceType) => Found.TrySetResult(null);
        public void OnServiceLost(NsdServiceInfo? serviceInfo) { }

        public void OnServiceFound(NsdServiceInfo? serviceInfo)
        {
            if (serviceInfo is not null && (serviceInfo.ServiceName == requested ||
                ready is not null && serviceInfo.ServiceName == ready))
                Found.TrySetResult(serviceInfo);
        }

        public void OnStartDiscoveryFailed(string? serviceType, NsdFailure errorCode)
        {
            Log.Warn("OtpHarborSync", $"Local discovery start failed ({errorCode}).");
            Found.TrySetResult(null);
        }

        public void OnStopDiscoveryFailed(string? serviceType, NsdFailure errorCode) =>
            Log.Warn("OtpHarborSync", $"Local discovery stop failed ({errorCode}).");
    }

    private sealed class ResolutionListener : Java.Lang.Object, NsdManager.IResolveListener
    {
        public TaskCompletionSource<IReadOnlyList<string>> Resolved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnResolveFailed(NsdServiceInfo? serviceInfo, NsdFailure errorCode) => Resolved.TrySetResult([]);

        public void OnServiceResolved(NsdServiceInfo? serviceInfo)
        {
            if (serviceInfo is null || serviceInfo.Port is < 1 or > 65535)
            {
                Resolved.TrySetResult([]);
                return;
            }

            if (OperatingSystem.IsAndroidVersionAtLeast(34))
            {
                var endpoints = serviceInfo.HostAddresses.Select(host => ToEndpoint(host.HostAddress, serviceInfo.Port))
                    .OfType<string>().Distinct().Take(SyncDiscovery.MaximumEndpoints).ToArray();
                Resolved.TrySetResult(endpoints);
                return;
            }

            // HostAddresses was added in API 34. The legacy binding carries the resolved address on older devices.
#pragma warning disable CS0618, CA1422
            Resolved.TrySetResult(ToEndpoint(serviceInfo.Host?.HostAddress, serviceInfo.Port) is { } endpoint ? [endpoint] : []);
#pragma warning restore CS0618, CA1422
        }

        private static string? ToEndpoint(string? address, int port) =>
            IPAddress.TryParse(address, out var ip) && SyncDiscovery.IsLocalAddress(ip)
                ? new IPEndPoint(ip, port).ToString()
                : null;
    }
}
