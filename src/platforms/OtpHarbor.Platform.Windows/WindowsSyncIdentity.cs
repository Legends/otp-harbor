using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Platform.Windows;

[SupportedOSPlatform("windows")]
public sealed class WindowsSyncIdentity : IDesktopSyncIdentity, ISyncDiscovery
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

    public async Task<IAsyncDisposable?> AdvertiseAsync(IPAddress address, int port, string pin, bool requested, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return await WindowsSyncAdvertisement.StartAsync(address, port, pin, requested);
    }

    public Task<string?> FindAsync(string pin, bool requestsOnly, CancellationToken token) => throw new NotSupportedException();
}
