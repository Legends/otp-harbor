using System.ComponentModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using TOTP.Core.Services.Interfaces;

namespace TOTP.Platform.Windows;

[SupportedOSPlatform("windows")]
internal sealed class WindowsSyncAdvertisement(IntPtr registeredInstance, uint interfaceIndex) : IAsyncDisposable
{
    private const uint Pending = 9506; // DNS_REQUEST_PENDING from winerror.h.
    private static readonly DnsCompletion Complete = OnCompleted;
    private IntPtr _instance = registeredInstance;

    public static async Task<WindowsSyncAdvertisement> StartAsync(IPAddress address, int port, string pin, bool requested)
    {
        var index = NetworkInterface.GetAllNetworkInterfaces().Select(adapter => adapter.GetIPProperties())
            .FirstOrDefault(properties => properties.UnicastAddresses.Any(entry => entry.Address.Equals(address)))
            ?.GetIPv4Properties()?.Index ?? throw new InvalidOperationException("The selected network interface is unavailable.");
        if (index <= 0) throw new InvalidOperationException("The selected network interface is unavailable.");

        var ipv4 = BitConverter.ToUInt32(address.GetAddressBytes());
        var serviceName = $"{SyncDiscovery.InstanceName(pin, requested)}.{SyncDiscovery.ServiceType}.local.";
        var hostName = $"{Dns.GetHostName().Split('.')[0]}.local.";
        var instance = DnsServiceConstructInstance(serviceName, hostName, ref ipv4, IntPtr.Zero,
            checked((ushort)port), 0, 0, 0, IntPtr.Zero, IntPtr.Zero);
        if (instance == IntPtr.Zero) throw new InvalidOperationException("Unable to describe the local discovery service.");

        var registered = IntPtr.Zero;
        try
        {
            registered = await ChangeAsync(instance, checked((uint)index), register: true).ConfigureAwait(false);
            if (registered == IntPtr.Zero) throw new InvalidOperationException("Service registration was not confirmed.");
            return new WindowsSyncAdvertisement(registered, checked((uint)index));
        }
        finally
        {
            if (registered != instance) DnsServiceFreeInstance(instance);
        }
    }

    public async ValueTask DisposeAsync()
    {
        var instance = Interlocked.Exchange(ref _instance, IntPtr.Zero);
        if (instance == IntPtr.Zero) return;
        try
        {
            var deregistered = await ChangeAsync(instance, interfaceIndex, register: false).ConfigureAwait(false);
            if (deregistered != IntPtr.Zero && deregistered != instance) DnsServiceFreeInstance(deregistered);
        }
        finally
        {
            DnsServiceFreeInstance(instance);
        }
    }

    private static async Task<IntPtr> ChangeAsync(IntPtr instance, uint index, bool register)
    {
        var completion = new TaskCompletionSource<(uint Status, IntPtr Instance)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var context = GCHandle.Alloc(completion);
        var native = Marshal.AllocHGlobal(Marshal.SizeOf<DnsRequest>());
        try
        {
            Marshal.StructureToPtr(new DnsRequest
            {
                Version = 1,
                InterfaceIndex = index,
                Instance = instance,
                Callback = Marshal.GetFunctionPointerForDelegate(Complete),
                Context = GCHandle.ToIntPtr(context)
            }, native, fDeleteOld: false);

            var result = register ? DnsServiceRegister(native, IntPtr.Zero) : DnsServiceDeRegister(native, IntPtr.Zero);
            if (result != Pending) throw new Win32Exception((int)result);

            var response = await completion.Task.ConfigureAwait(false);
            if (response.Status == 0) return response.Instance;
            if (response.Instance != IntPtr.Zero && response.Instance != instance) DnsServiceFreeInstance(response.Instance);
            throw new Win32Exception((int)response.Status);
        }
        finally
        {
            Marshal.FreeHGlobal(native);
            context.Free();
        }
    }

    private static void OnCompleted(uint status, IntPtr context, IntPtr instance) =>
        ((TaskCompletionSource<(uint, IntPtr)>)GCHandle.FromIntPtr(context).Target!).SetResult((status, instance));

    [StructLayout(LayoutKind.Sequential)]
    private struct DnsRequest
    {
        public uint Version;
        public uint InterfaceIndex;
        public IntPtr Instance;
        public IntPtr Callback;
        public IntPtr Context;
        public IntPtr Credentials;
        public int UnicastEnabled;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void DnsCompletion(uint status, IntPtr context, IntPtr instance);

    [DllImport("dnsapi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr DnsServiceConstructInstance(string service, string host, ref uint ipv4,
        IntPtr ipv6, ushort port, ushort priority, ushort weight, uint propertyCount, IntPtr keys, IntPtr values);

    [DllImport("dnsapi.dll", ExactSpelling = true)]
    private static extern void DnsServiceFreeInstance(IntPtr instance);

    [DllImport("dnsapi.dll", ExactSpelling = true)]
    private static extern uint DnsServiceRegister(IntPtr request, IntPtr cancellation);

    [DllImport("dnsapi.dll", ExactSpelling = true)]
    private static extern uint DnsServiceDeRegister(IntPtr request, IntPtr cancellation);
}
