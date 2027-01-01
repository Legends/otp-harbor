using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TOTP.Core.Backup;
using TOTP.Core.Models;
using TOTP.Core.Enums;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Infrastructure.Sync;

public sealed class DeviceSyncService(
    bool isDesktop, IAccountDAL vault, IAuthorizationService authorization, ISyncIdentity identity,
    ISyncDiscovery discovery, IAutomaticBackupCoordinator backup, SyncRecovery recovery, ILogger<DeviceSyncService> logger) : IDeviceSync
{
    private static readonly TimeSpan DesktopHandshakeTimeout = TimeSpan.FromSeconds(5);
    private readonly SemaphoreSlim _session = new(1, 1);
    public bool IsDesktop => isDesktop;
    public string? RecoveryFile => recovery.RecoveryFile;

    private bool Authorized => authorization.State.IsConfigured && authorization.State.IsUnlocked;

    private async Task<SyncStatus?> AuthorizeSelectedMethodAsync(CancellationToken token)
    {
        if (!Authorized) return SyncStatus.Unauthorized;
        var method = authorization.State.PreferredUnlockMethod;
        // The Linux session PIN unlocks the app only. Security settings require the master password.
        if (method is PreferredUnlockMethod.Password or PreferredUnlockMethod.AppPin) return null;
        var result = await authorization.AuthorizeSensitiveOperationAsync(method, token);
        token.ThrowIfCancellationRequested();
        if (!Authorized || authorization.State.PreferredUnlockMethod != method) return SyncStatus.Unauthorized;
        return result switch
        {
            AuthorizationResult.Success => null,
            AuthorizationResult.Cancelled => SyncStatus.AuthorizationCancelled,
            _ => SyncStatus.AuthorizationFailed
        };
    }

    private async Task<SyncStatus?> AuthorizeRevocationAsync(ISyncInteraction interaction, CancellationToken token)
    {
        if (await AuthorizeSelectedMethodAsync(token) is { } failure) return failure;
        if (authorization.State.PreferredUnlockMethod is PreferredUnlockMethod.PlatformQuickUnlock
            or PreferredUnlockMethod.PlatformDeviceCredential) return null;
        var password = await interaction.RequestPasswordAsync(false, token);
        if (string.IsNullOrEmpty(password)) return SyncStatus.Cancelled;
        if (!Authorized) return SyncStatus.Unauthorized;
        var verified = await authorization.TryUnlockWithPasswordAsync(password, token);
        return verified == AuthorizationResult.Success && Authorized ? null : SyncStatus.PasswordRejected;
    }

    public async Task<SyncStatus> GetStatusAsync()
    {
        if (!Authorized) return SyncStatus.Unauthorized;
        var snapshot = await vault.ReadSnapshotAsync();
        if (!Authorized) return SyncStatus.Unauthorized;
        if (snapshot.IsFailed) return SyncStatus.StorageFailed;
        if (snapshot.Value.History is { CleanupPending: true }) return SyncStatus.CleanupPending;
        if (snapshot.Value.RequiresReview) return SyncStatus.ReviewRequired;
        if (snapshot.Value.History is { Revoked: false, ExceedsLimit: true }) return SyncStatus.HistoryFull;
        return snapshot.Value.History is { Revoked: false } ? SyncStatus.Paired : SyncStatus.Unpaired;
    }

    private async Task<IReadOnlyList<string>> GetDesktopAddressesAsync()
    {
        if (!IsDesktop) return [];
        try
        {
            return await Task.Run(() => PreferDesktopAddresses(NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
                .SelectMany(adapter =>
                {
                    var properties = adapter.GetIPProperties();
                    var hasGateway = !OperatingSystem.IsAndroid() && properties.GatewayAddresses.Any(gateway =>
                        gateway.Address.AddressFamily == AddressFamily.InterNetwork && !gateway.Address.Equals(IPAddress.Any));
                    return properties.UnicastAddresses.Select(entry => (entry.Address, adapter.NetworkInterfaceType, hasGateway));
                })));
        }
        catch (NetworkInformationException ex)
        {
            logger.LogWarning("Device sync address enumeration failed. failure_type={FailureType}", ex.GetType().Name);
            return [];
        }
    }

    internal static IReadOnlyList<string> PreferDesktopAddresses(
        IEnumerable<(IPAddress Address, NetworkInterfaceType Type, bool HasGateway)> addresses) =>
        addresses
            .Where(candidate => SyncDiscovery.IsLocalAddress(candidate.Address))
            .OrderBy(candidate => candidate.Type is NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp)
            .ThenByDescending(candidate => candidate.HasGateway)
            .ThenByDescending(candidate => candidate.Type is NetworkInterfaceType.Wireless80211
                or NetworkInterfaceType.Ethernet or NetworkInterfaceType.Ethernet3Megabit
                or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx
                or NetworkInterfaceType.GigabitEthernet)
            .Select(candidate => candidate.Address.ToString())
            .Distinct()
            .ToArray();

    public async Task<SyncStatus> ForgetAsync(ISyncInteraction interaction, CancellationToken token)
    {
        if (!await _session.WaitAsync(0, token)) return SyncStatus.ConnectionFailed;
        try
        {
            if (!Authorized) return SyncStatus.Unauthorized;
            var snapshot = await vault.ReadSnapshotAsync();
            if (snapshot.IsFailed) return SyncStatus.StorageFailed;
            if (snapshot.Value.History is not { } history || history is { Revoked: true, CleanupPending: false })
                return SyncStatus.Unpaired;
            if (await AuthorizeRevocationAsync(interaction, token) is { } failure) return failure;
            token.ThrowIfCancellationRequested();
            if (!history.Revoked)
            {
                var result = await CommitAsync(snapshot.Value, snapshot.Value.Accounts,
                    history with { Revoked = true, CleanupPending = true }, token);
                if (result != SyncStatus.Complete) return result;
            }
            await identity.DeleteAsync(history.PairId, CancellationToken.None);
            var revoked = await vault.ReadSnapshotAsync();
            if (revoked.IsFailed || revoked.Value.History is not { CleanupPending: true } pending
                || pending.PairId != history.PairId) return SyncStatus.CleanupPending;
            var cleared = await CommitAsync(revoked.Value, revoked.Value.Accounts,
                pending with { CleanupPending = false }, CancellationToken.None);
            return cleared == SyncStatus.Complete ? SyncStatus.Unpaired : SyncStatus.CleanupPending;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return SyncStatus.Cancelled;
        }
        catch (Exception ex)
        {
            logger.LogWarning("Device sync revocation failed. failure_type={FailureType}", ex.GetType().Name);
            return SyncStatus.StorageFailed;
        }
        finally
        {
            _session.Release();
        }
    }

    public Task<SyncStatus> RunAsync(string? address, string? offer, ISyncInteraction interaction, CancellationToken token) =>
        RunAsync(address, offer, interaction, passive: false, token);

    public Task<SyncStatus> ReceiveAsync(ISyncInteraction interaction, CancellationToken token) =>
        RunAsync(null, null, interaction, passive: true, token);

    private async Task<SyncStatus> RunAsync(string? address, string? offer, ISyncInteraction interaction,
        bool passive, CancellationToken token)
    {
        var trace = new DeviceSyncTrace(logger, IsDesktop);
        trace.MoveTo(DeviceSyncStage.Preflight);
        if (!await _session.WaitAsync(0, token)) return trace.Finish(SyncStatus.ConnectionFailed);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        void OnAuthorizationChanged(object? sender, EventArgs args)
        {
            if (!Authorized) lifetime.Cancel();
        }

        authorization.State.Changed += OnAuthorizationChanged;
        try
        {
            return trace.Finish(await RunSessionAsync(address, offer, interaction, passive, lifetime, trace));
        }
        catch (OperationCanceledException ex) when (lifetime.IsCancellationRequested)
        {
            var status = !Authorized ? SyncStatus.Unauthorized
                : token.IsCancellationRequested ? SyncStatus.Cancelled : SyncStatus.Expired;
            return trace.Finish(status, ex);
        }
        catch (AuthenticationException ex)
        {
            return trace.Finish(SyncStatus.PeerMismatch, ex);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            return trace.Finish(SyncStatus.InvalidData, ex);
        }
        catch (Exception ex)
        {
            return trace.Finish(ex is CryptographicException ? SyncStatus.StorageFailed : SyncStatus.ConnectionFailed, ex);
        }
        finally
        {
            authorization.State.Changed -= OnAuthorizationChanged;
            _session.Release();
        }
    }

    private async Task<SyncStatus> RunSessionAsync(string? address, string? offer, ISyncInteraction interaction,
        bool passive, CancellationTokenSource lifetime, DeviceSyncTrace trace)
    {
        if (!Authorized) return SyncStatus.Unauthorized;
        var read = await vault.ReadSnapshotAsync();
        lifetime.Token.ThrowIfCancellationRequested();
        if (read.IsFailed) return SyncStatus.StorageFailed;
        var snapshot = read.Value;
        if (snapshot.RequiresReview) return SyncStatus.ReviewRequired;
        if (snapshot.History is { CleanupPending: true }) return SyncStatus.CleanupPending;
        if (snapshot.History is { Revoked: false, ExceedsLimit: true } ||
            snapshot.Accounts.Count > VaultSyncHistory.MaximumRecords) return SyncStatus.HistoryFull;
        var history = snapshot.History is { Revoked: false } active ? active : null;
        if (history is not null && history.IsDesktop != IsDesktop) return SyncStatus.Unauthorized;
        var enrolling = history is null;
        if (passive && enrolling) return SyncStatus.Unpaired;
        lifetime.CancelAfter(enrolling ? TimeSpan.FromMinutes(2) : TimeSpan.FromMinutes(5));
        var ct = lifetime.Token;
        trace.SetOperation(enrolling, passive);
        trace.MoveTo(DeviceSyncStage.Invitation);
        var scanned = !IsDesktop && enrolling ? SyncOffer.Parse(offer) : null;
        if (!IsDesktop && enrolling && scanned is null) return SyncStatus.InvalidData;
        var pairId = history?.PairId ?? scanned?.PairId ?? Guid.NewGuid();
        if (enrolling && snapshot.History?.PairId == pairId) return SyncStatus.Unauthorized;
        if (!enrolling && !passive) interaction.ReportProgress(SyncProgress.WaitingForPeer);
        var created = false;
        try
        {
            var pin = history?.PeerPin ?? scanned?.Pin;
            SyncOffer? invitation = scanned;
            if (IsDesktop)
            {
                if (address is not null && (!IPAddress.TryParse(address, out var selected) || !SyncDiscovery.IsLocalAddress(selected)))
                    return SyncStatus.InvalidAddress;
                var candidates = address is null
                    ? (await GetDesktopAddressesAsync()).Take(SyncDiscovery.MaximumEndpoints).Select(IPAddress.Parse)
                    : [IPAddress.Parse(address)];
                trace.MoveTo(DeviceSyncStage.DesktopListener);
                using var key = await ((IDesktopSyncIdentity)identity).OpenAsync(pairId, enrolling, ct);
                created = enrolling;
                ct.ThrowIfCancellationRequested();
                using var listeners = new SyncListeners();
                listeners.Start(candidates, logger, ct);
                var addresses = listeners.Addresses;
                if (addresses.Count == 0) return SyncStatus.InvalidAddress;

                using var certificate = SyncCertificate.Create(key);
                var endpoints = addresses.Select(value => new IPEndPoint(value, listeners.Port).ToString()).ToArray();
                var localPin = SyncCertificate.Pin(certificate);
                if (enrolling)
                    invitation = new SyncOffer(endpoints.Length == 1 ? SyncOffer.CurrentVersion : SyncOffer.MultipleEndpointsVersion,
                        pairId, endpoints[0], localPin, RandomNumberGenerator.GetHexString(64),
                        endpoints.Length == 1 ? null : endpoints[1..]);

                if (!passive)
                    interaction.ShowStatus(SyncStatus.Waiting, invitation is null ? string.Join(Environment.NewLine, endpoints) :
                        JsonSerializer.Serialize(invitation, SyncJson.Default.SyncOffer));
                await using var advertisement = enrolling ? null : await AdvertiseAsync(addresses, listeners.Port, localPin, !passive, ct);
                return await AcceptAndExchangeAsync(listeners, certificate, pin, invitation, snapshot, interaction, lifetime, trace, passive);
            }

            IEnumerable<string> targets;
            if (scanned is not null)
                targets = scanned.Endpoints();
            else if (!string.IsNullOrWhiteSpace(address))
                targets = [address];
            else
            {
                trace.MoveTo(DeviceSyncStage.Discovery);
                if (!passive) interaction.ShowStatus(SyncStatus.Searching);
                var discovered = await discovery.FindAsync(pin!, passive, ct);
                if (discovered.Count == 0) return SyncStatus.DiscoveryFailed;
                targets = discovered;
                if (passive) lifetime.CancelAfter(TimeSpan.FromMinutes(5));
            }

            trace.MoveTo(DeviceSyncStage.Connecting);
            var endpointsToTry = targets.Take(SyncDiscovery.MaximumEndpoints)
                .Select(value => SyncDiscovery.TryEndpoint(value, out var endpoint) ? endpoint : null)
                .OfType<IPEndPoint>().Distinct().ToArray();
            if (endpointsToTry.Length == 0) return SyncStatus.InvalidAddress;
            if (!passive) interaction.ShowStatus(SyncStatus.Connecting);
            await using var stream = await ConnectToPeerAsync(pairId, enrolling, endpointsToTry, pin!, ct);
            created = enrolling;
            return await ExchangeAuthenticatedAsync(stream, pin!, invitation, snapshot, interaction, ct, trace, passive);
        }
        finally
        {
            if (created)
            {
                // A lost acknowledgement can follow a successful local commit.
                // Keep the key whenever the vault still references it or cannot be read.
                var current = await vault.ReadSnapshotAsync();
                if (current.IsSuccess && current.Value.History?.PairId != pairId)
                    await identity.DeleteAsync(pairId, CancellationToken.None);
            }
        }
    }

    private async Task<Stream> ConnectToPeerAsync(Guid pairId, bool enrolling, IReadOnlyList<IPEndPoint> endpoints,
        string pin, CancellationToken token)
    {
        var connector = (IAndroidSyncIdentity)identity;
        // Keep Keystore enrollment and cleanup serial. Each later address uses the same identity check.
        foreach (var endpoint in endpoints.Take(endpoints.Count - 1))
        {
            token.ThrowIfCancellationRequested();
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(token);
            attempt.CancelAfter(TimeSpan.FromSeconds(3));
            try
            {
                return await connector.ConnectAsync(pairId, enrolling, endpoint, pin, attempt.Token);
            }
            catch (Exception ex) when (!token.IsCancellationRequested &&
                (ex is IOException or SocketException or AuthenticationException ||
                 ex is OperationCanceledException && attempt.IsCancellationRequested))
            {
                logger.LogInformation("Trying the next local sync address. failure_type={FailureType}", ex.GetType().Name);
            }
        }
        return await connector.ConnectAsync(pairId, enrolling, endpoints[^1], pin, token);
    }

    private async Task<IAsyncDisposable?> AdvertiseAsync(IReadOnlyList<IPAddress> addresses, int port, string pin,
        bool requested, CancellationToken token)
    {
        try
        {
            return await discovery.AdvertiseAsync(addresses, port, pin, requested, token);
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            // The listener remains usable through manual entry when the OS rejects advertisement.
            logger.LogWarning("Device sync discovery unavailable. failure_type={FailureType}", ex.GetType().Name);
            return null;
        }
    }

    internal async Task<SyncStatus> AcceptAndExchangeAsync(SyncListeners listeners, X509Certificate2 certificate,
        string? pin, SyncOffer? offer, AccountVaultSnapshot snapshot, ISyncInteraction interaction,
        CancellationTokenSource lifetime, DeviceSyncTrace trace, bool passive)
    {
        var token = lifetime.Token;
        while (true)
        {
            trace.MoveTo(DeviceSyncStage.WaitingForPeer);
            using var socket = await listeners.AcceptAsync(token);
            using var stream = CreateTlsStream(socket, pin);
            string? peerPin;
            using (var attempt = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                attempt.CancelAfter(DesktopHandshakeTimeout);
                trace.MoveTo(DeviceSyncStage.Handshake);
                try
                {
                    peerPin = await AuthenticatePeerAsync(stream, certificate, pin, attempt.Token);
                }
                catch (Exception ex) when (!token.IsCancellationRequested &&
                    (ex is AuthenticationException or IOException or SocketException ||
                     ex is OperationCanceledException && attempt.IsCancellationRequested))
                {
                    logger.LogInformation("Device sync is waiting again after a failed TLS handshake. failure_type={FailureType}",
                        ex.GetType().Name);
                    continue;
                }
            }
            token.ThrowIfCancellationRequested();
            if (peerPin is null) continue;

            listeners.Dispose();
            if (passive) lifetime.CancelAfter(TimeSpan.FromMinutes(5));
            return await ExchangeAuthenticatedAsync(stream, peerPin, offer, snapshot, interaction, token, trace, passive);
        }
    }

    internal async Task<SyncStatus> ExchangeAsync(TcpClient socket, X509Certificate2 certificate,
        string? pin, SyncOffer? offer, AccountVaultSnapshot snapshot, ISyncInteraction interaction, CancellationToken token,
        DeviceSyncTrace? trace = null, bool passive = false)
    {
        trace ??= new DeviceSyncTrace(logger, IsDesktop);
        trace.SetOperation(offer is not null, passive);
        trace.MoveTo(DeviceSyncStage.Handshake);
        using var stream = CreateTlsStream(socket, pin);
        var peerPin = await AuthenticatePeerAsync(stream, certificate, pin, token);
        return peerPin is null ? SyncStatus.Unauthorized :
            await ExchangeAuthenticatedAsync(stream, peerPin, offer, snapshot, interaction, token, trace, passive);
    }

    private static SslStream CreateTlsStream(TcpClient socket, string? pin) =>
        new(socket.GetStream(), false, (_, remote, _, _) =>
            remote is not null && (pin is null || SyncCertificate.Pin(remote) == pin));

    private async Task<string?> AuthenticatePeerAsync(SslStream stream, X509Certificate2 certificate,
        string? pin, CancellationToken token)
    {
        if (IsDesktop)
        {
            await stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificate = certificate,
                ClientCertificateRequired = true,
                AllowTlsResume = false,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }, token);
        }
        else
        {
            await stream.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = "OTP-Harbor",
                ClientCertificates = [certificate],
                LocalCertificateSelectionCallback = (_, _, _, _, _) => certificate,
                AllowTlsResume = false,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }, token);
        }

        if (!stream.IsMutuallyAuthenticated || stream.RemoteCertificate is null) return null;
        var peerPin = SyncCertificate.Pin(stream.RemoteCertificate);
        return pin is null || peerPin == pin ? peerPin : null;
    }

    private async Task<SyncStatus> ExchangeAuthenticatedAsync(Stream stream, string peerPin, SyncOffer? offer,
        AccountVaultSnapshot snapshot, ISyncInteraction interaction, CancellationToken token, DeviceSyncTrace trace, bool passive)
    {
        trace.MoveTo(DeviceSyncStage.ProtocolHello);
        var wire = new SyncWire(stream, token);
        var pairId = offer?.PairId ?? snapshot.History!.PairId;
        await wire.SendAsync(new SyncHello(SyncHello.CurrentVersion, pairId, IsDesktop ? null : offer?.Token, passive),
            SyncJson.Default.SyncHello);
        var hello = await wire.ReadAsync(SyncJson.Default.SyncHello);
        if (hello.Version != SyncHello.CurrentVersion) return SyncStatus.Incompatible;
        if (hello.PairId != pairId || !ValidToken(IsDesktop ? offer?.Token : null, hello.Token))
            return SyncStatus.Unauthorized;
        if (passive && hello.Passive) return SyncStatus.Cancelled;
        token.ThrowIfCancellationRequested();

        if (offer is not null)
        {
            trace.MoveTo(DeviceSyncStage.CodeApproval);
            var code = IsDesktop ? RandomNumberGenerator.GetHexString(6)
                : (await wire.ReadAsync(SyncJson.Default.SyncCode)).Code;
            if (code is not { Length: 6 } || !code.All(char.IsAsciiHexDigit)) return SyncStatus.InvalidData;
            if (IsDesktop) await wire.SendAsync(new SyncCode(code), SyncJson.Default.SyncCode);
            var approved = await interaction.ConfirmCodeAsync(code, token);
            if (approved) interaction.ShowStatus(SyncStatus.AwaitingApproval);
            if (!await ConfirmBothAsync(wire, approved)) return SyncStatus.Cancelled;
            var failure = await AuthorizeSelectedMethodAsync(token);
            if (!await ConfirmBothAsync(wire, failure is null)) return failure ?? SyncStatus.Cancelled;
            trace.MoveTo(DeviceSyncStage.RecoveryCheckpoint);
            // Only the master password can prove the portable copy is independently recoverable.
            var password = await interaction.RequestPasswordAsync(true, token);
            var enrolled = VaultSyncHistory.Enroll(pairId, peerPin, IsDesktop, snapshot.Accounts, snapshot.History);
            var ready = enrolled.ExceedsLimit ? SyncStatus.HistoryFull : string.IsNullOrEmpty(password) ? SyncStatus.Cancelled
                : await recovery.CreateVerifiedAsync(snapshot, password, token) ? SyncStatus.Complete : SyncStatus.RecoveryFailed;
            return await FinishAsync(wire, snapshot, snapshot.Accounts, enrolled, ready, true, interaction, token, trace);
        }

        // Simultaneous starts choose the desktop as the sole reviewer.
        var initiator = !passive && (hello.Passive || IsDesktop);
        var available = !passive || await interaction.BeginIncomingAsync(token);
        if (!await ConfirmBothAsync(wire, available)) return SyncStatus.Cancelled;

        // The user can edit the vault while discovery or the listener is waiting for its peer.
        var current = await vault.ReadSnapshotAsync();
        token.ThrowIfCancellationRequested();
        if (!Authorized) return SyncStatus.Unauthorized;
        if (current.IsFailed) return SyncStatus.StorageFailed;
        if (current.Value.RequiresReview) return SyncStatus.ReviewRequired;
        if (current.Value.History is not { Revoked: false, CleanupPending: false } history ||
            history.PairId != pairId || history.PeerPin != peerPin || history.IsDesktop != IsDesktop)
            return SyncStatus.Unauthorized;
        if (history.ExceedsLimit || current.Value.Accounts.Count > VaultSyncHistory.MaximumRecords)
            return SyncStatus.HistoryFull;
        snapshot = current.Value;

        trace.MoveTo(DeviceSyncStage.AccountExchange);
        token.ThrowIfCancellationRequested();
        interaction.ReportProgress(SyncProgress.ExchangingAccounts);
        var local = SyncBatch.From(snapshot);
        if (IsDesktop) await wire.SendAsync(local, SyncJson.Default.SyncBatch);
        var remoteBatch = await wire.ReadAsync(SyncJson.Default.SyncBatch);
        if (remoteBatch.Records is null || remoteBatch.GroupRecords is null
            || remoteBatch.Records.Count + remoteBatch.GroupRecords.Count > VaultSyncHistory.MaximumRecords)
            return SyncStatus.InvalidData;
        var preview = DeviceSyncMerge.Preview(history, IsDesktop ? local : remoteBatch, IsDesktop ? remoteBatch : local);
        if (preview.IsFailed) return SyncStatus.InvalidData;
        if (!IsDesktop) await wire.SendAsync(local, SyncJson.Default.SyncBatch);

        var plan = preview.Value;
        if (plan.ExceedsLimit) return SyncStatus.HistoryFull;
        Dictionary<SyncKey, SyncSide> choices = [];
        if (plan.HasChanges)
        {
            trace.MoveTo(DeviceSyncStage.ReviewApproval);
            interaction.ReportProgress(SyncProgress.ReviewingChanges);
            var reviewed = await ReviewChangesAsync(wire, plan, interaction, initiator, token);
            if (reviewed is null) return SyncStatus.Cancelled;
            choices = reviewed;
        }
        var merged = plan.Resolve(history, choices);
        if (merged.IsFailed) return SyncStatus.InvalidData;

        var next = history with { Records = merged.Value.Records, GroupRecords = merged.Value.GroupRecords };
        var write = !DeviceSyncMerge.IsCurrent(local, merged.Value);
        return await FinishAsync(wire, snapshot, merged.Value.Accounts, next, SyncStatus.Complete, write, interaction, token, trace);
    }

    private static async Task<Dictionary<SyncKey, SyncSide>?> ReviewChangesAsync(
        SyncWire wire, DeviceSyncMerge plan, ISyncInteraction interaction, bool initiator, CancellationToken token)
    {
        if (!initiator)
        {
            interaction.ShowStatus(SyncStatus.WaitingForInitiator);
            var decision = await wire.ReadAsync(SyncJson.Default.SyncApproval);
            await wire.SendAsync(decision, SyncJson.Default.SyncApproval);
            if (!decision.Accepted) return null;
            var selected = await wire.ReadAsync(SyncJson.Default.SyncChoiceArray);
            if (selected.Length != plan.Conflicts.Count)
                throw new InvalidDataException("A sync choice is required for every conflict.");
            var choices = new Dictionary<SyncKey, SyncSide>();
            foreach (var choice in selected)
                if (choice is null || !choices.TryAdd(choice.Key, choice.Side))
                    throw new InvalidDataException("Invalid sync choices.");
            return choices;
        }

        interaction.ShowStatus(SyncStatus.Reviewing);
        using var reviewLifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        var review = interaction.ReviewAsync(plan.Review, reviewLifetime.Token);
        // A stopped receiver must dismiss the review even if the initiator has not made a choice.
        var acknowledgement = wire.ReadAsync(SyncJson.Default.SyncApproval);
        if (await Task.WhenAny(review, acknowledgement) == acknowledgement)
        {
            reviewLifetime.Cancel();
            try { await acknowledgement; }
            catch (EndOfStreamException) { return null; }
            throw new InvalidDataException("Unexpected sync acknowledgement.");
        }
        var selectedChoices = await review;
        await wire.SendAsync(new SyncApproval(selectedChoices is not null), SyncJson.Default.SyncApproval);
        if (!(await acknowledgement).Accepted || selectedChoices is null) return null;
        var decisions = selectedChoices.Select(choice => new SyncChoice(choice.Key, choice.Value)).ToArray();
        await wire.SendAsync(decisions, SyncJson.Default.SyncChoiceArray);
        return new Dictionary<SyncKey, SyncSide>(selectedChoices);
    }

    private static async Task<bool> ConfirmBothAsync(SyncWire wire, bool approved)
    {
        await wire.SendAsync(new SyncApproval(approved), SyncJson.Default.SyncApproval);
        // Drain the peer's reply even on refusal so closing TLS cannot reset their write.
        var other = await wire.ReadAsync(SyncJson.Default.SyncApproval);
        return approved && other.Accepted;
    }

    private async Task<SyncStatus> FinishAsync(SyncWire wire, AccountVaultSnapshot expected,
        IReadOnlyList<Account> accounts, VaultSyncHistory history, SyncStatus ready, bool write,
        ISyncInteraction interaction, CancellationToken token, DeviceSyncTrace trace)
    {
        if (ready == SyncStatus.Complete)
        {
            trace.MoveTo(DeviceSyncStage.CommitReadiness);
            var current = await vault.ReadSnapshotAsync();
            if (current.IsFailed) ready = SyncStatus.StorageFailed;
            else if (!Authorized) ready = SyncStatus.Unauthorized;
            else if (current.Value.RequiresReview) ready = SyncStatus.ReviewRequired;
            else if (current.Value.Revision != expected.Revision) ready = SyncStatus.Stale;
        }
        if (!await ConfirmBothAsync(wire, ready == SyncStatus.Complete))
            return ready == SyncStatus.Complete ? SyncStatus.Cancelled : ready;

        try
        {
            var paired = expected.History is { Revoked: false };
            if (paired) interaction.ReportProgress(SyncProgress.Finishing);
            if (write) trace.MoveTo(DeviceSyncStage.VaultCommit);
            var result = write ? await CommitAsync(expected, accounts, history, token) : SyncStatus.Complete;
            if (result == SyncStatus.Complete)
            {
                trace.MoveTo(DeviceSyncStage.Acknowledgement);
                if (paired) interaction.ReportProgress(SyncProgress.AwaitingConfirmation);
            }
            await wire.SendAsync(new SyncApproval(result == SyncStatus.Complete), SyncJson.Default.SyncApproval);
            if (result != SyncStatus.Complete) return result;
            if (!(await wire.ReadAsync(SyncJson.Default.SyncApproval)).Accepted) return SyncStatus.Interrupted;
            if (!paired) return SyncStatus.Paired;
            return write ? SyncStatus.Complete : SyncStatus.NoChanges;
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or JsonException or InvalidDataException)
        {
            // Once both peers are ready, a disconnect can hide a successful replacement.
            trace.RecordFailure(ex);
            return SyncStatus.Interrupted;
        }
    }

    private static bool ValidToken(string? expected, string? supplied)
    {
        if (expected is null) return supplied is null;
        return supplied is { Length: 64 } && supplied.All(char.IsAsciiHexDigit)
            && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(expected), Convert.FromHexString(supplied));
    }

    private async Task<SyncStatus> CommitAsync(AccountVaultSnapshot expected, IReadOnlyList<Account> accounts,
        VaultSyncHistory history, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Authorized) return SyncStatus.Unauthorized;
        var result = await vault.CommitSyncAsync(expected, accounts, history, token);
        if (result.IsFailed) return SyncStatus.StorageFailed;
        if (!result.Value) return SyncStatus.Stale;
        backup.RequestBackup();
        return SyncStatus.Complete;
    }
}
