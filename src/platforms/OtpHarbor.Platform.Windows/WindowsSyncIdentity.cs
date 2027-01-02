using System.ComponentModel;
using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using TOTP.Core.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace TOTP.Platform.Windows;

[SupportedOSPlatform("windows")]
public sealed class WindowsSyncIdentity(ILogger<WindowsSyncIdentity>? logger = null) : IDesktopSyncIdentity, ISyncDiscovery
{
    private static string Name(Guid pairId) => $"OtpHarbor.Sync.{pairId:N}";

    public Task<ECDsa> OpenAsync(Guid pairId, bool create, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var key = create
            ? CngKey.Create(CngAlgorithm.ECDsaP256, Name(pairId), new CngKeyCreationParameters
            {
                ExportPolicy = CngExportPolicies.None,
                KeyUsage = CngKeyUsages.Signing
            })
            : CngKey.Open(Name(pairId));
        try
        {
            if (create) SetGeneration(key, new SyncWitness(Guid.Empty, null));
            return Task.FromResult<ECDsa>(new ECDsaCng(key));
        }
        catch
        {
            if (create) key.Delete();
            throw;
        }
    }

    private const string GenerationProperty = "OtpHarbor.Sync.Generation";

    public Task<SyncWitness?> ReadWitnessAsync(Guid pairId)
    {
        using var key = CngKey.Open(Name(pairId));
        var witness = SyncWitness.Decode(key.GetProperty(GenerationProperty, CngPropertyOptions.CustomProperty).GetValue());
        return Task.FromResult(witness is { Current: var current, Pending: null } && current == Guid.Empty ? null : witness);
    }

    public Task WriteWitnessAsync(Guid pairId, SyncWitness witness)
    {
        using var key = CngKey.Open(Name(pairId));
        SetGeneration(key, witness);
        return Task.CompletedTask;
    }

    private static void SetGeneration(CngKey key, SyncWitness witness) =>
        key.SetProperty(new CngProperty(GenerationProperty, witness.Encode(),
            CngPropertyOptions.CustomProperty | CngPropertyOptions.Persist));

    public Task DeleteAsync(Guid pairId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (CngKey.Exists(Name(pairId)))
        {
            using var key = CngKey.Open(Name(pairId));
            key.Delete();
        }
        return Task.CompletedTask;
    }

    public async Task<IAsyncDisposable?> AdvertiseAsync(IReadOnlyList<IPAddress> addresses, int port, string pin,
        bool requested, CancellationToken token)
    {
        var advertisements = new List<WindowsSyncAdvertisement>();
        try
        {
            foreach (var address in addresses)
            {
                token.ThrowIfCancellationRequested();
                try { advertisements.Add(await WindowsSyncAdvertisement.StartAsync(address, port, pin, requested)); }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    logger?.LogWarning("Device sync discovery could not advertise on one adapter. failure_type={FailureType}",
                        ex.GetType().Name);
                }
            }
            token.ThrowIfCancellationRequested();
            return advertisements.Count == 0 ? null : new Advertisements(advertisements);
        }
        catch
        {
            await new Advertisements(advertisements).DisposeAsync();
            throw;
        }
    }

    public Task<IReadOnlyList<string>> FindAsync(string pin, bool requestsOnly, CancellationToken token) =>
        throw new NotSupportedException();

    private sealed class Advertisements(IReadOnlyList<WindowsSyncAdvertisement> items) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await Task.WhenAll(items.Select(item => item.DisposeAsync().AsTask()));
    }
}
