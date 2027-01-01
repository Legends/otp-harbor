using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TOTP.Core.Backup;
using TOTP.Core.Enums;
using TOTP.Core.Models;
using TOTP.Core.Security;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;
using TOTP.Infrastructure.Services;
using FluentResults;
using TOTP.Core.Services.Interfaces;
using TOTP.DAL.Services;
using TOTP.Infrastructure.Security;
using TOTP.Infrastructure.Sync;
using TOTP.Tests.Common;
using TOTP.Platform.Windows;

namespace TOTP.Tests.Integration;

public sealed class DeviceSyncTests
{
    [Fact]
    public void DesktopAddresses_PreferLanGatewayAndKeepPrivateAlternatives()
    {
        const NetworkInterfaceType virtualAdapterType = (NetworkInterfaceType)53;
        var addresses = DeviceSyncService.PreferDesktopAddresses(
        [
            (IPAddress.Parse("10.30.0.2"), virtualAdapterType, true),
            (IPAddress.Parse("172.20.0.1"), NetworkInterfaceType.Ethernet, false),
            (IPAddress.Parse("10.0.0.2"), NetworkInterfaceType.Tunnel, true),
            (IPAddress.Parse("192.168.1.5"), NetworkInterfaceType.Wireless80211, true),
            (IPAddress.Parse("192.168.1.5"), NetworkInterfaceType.Ethernet, false),
            (IPAddress.Loopback, NetworkInterfaceType.Loopback, false),
            (IPAddress.Parse("203.0.113.1"), NetworkInterfaceType.Ethernet, true),
        ]);

        Assert.Equal(["192.168.1.5", "10.30.0.2", "172.20.0.1", "10.0.0.2"], addresses);
    }

    [Fact]
    public void PairingOffer_AcceptsOneToFourDistinctPrivateEndpoints()
    {
        string[] endpoints = ["192.168.1.5:1234", "10.0.0.2:1234", "172.20.0.1:1234", "192.168.1.6:1234"];
        var single = new SyncOffer(SyncOffer.CurrentVersion, Guid.NewGuid(), endpoints[0],
            new string('A', 64), new string('B', 64));
        var multiple = single with { Version = SyncOffer.MultipleEndpointsVersion, AlternateEndpoints = endpoints[1..] };

        Assert.Equal(endpoints[..1], Parse(single)!.Endpoints());
        Assert.Equal(endpoints, Parse(multiple)!.Endpoints());
        Assert.Null(Parse(single with { AlternateEndpoints = endpoints[1..] }));
        Assert.Null(Parse(multiple with { AlternateEndpoints = [] }));
        Assert.Null(Parse(multiple with { AlternateEndpoints = [.. endpoints[1..], "10.0.0.3:1234"] }));
        Assert.Null(Parse(multiple with { AlternateEndpoints = [endpoints[0]] }));
        Assert.Null(Parse(multiple with { AlternateEndpoints = ["203.0.113.1:1234"] }));

        static SyncOffer? Parse(SyncOffer offer) => SyncOffer.Parse(JsonSerializer.Serialize(offer, SyncJson.Default.SyncOffer));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AndroidConnect_FallsBackToSecondEndpointWithSamePeerIdentity(bool discover)
    {
        var identity = new Mock<IAndroidSyncIdentity>();
        var discovery = new Mock<ISyncDiscovery>();
        using var desktop = new Device(true);
        using var phone = new Device(false, identity.Object, discovery.Object);
        var first = IPEndPoint.Parse("192.168.1.5:1234");
        var second = IPEndPoint.Parse("10.0.0.2:1234");
        var offer = new SyncOffer(SyncOffer.MultipleEndpointsVersion, Guid.NewGuid(), first.ToString(),
            SyncCertificate.Pin(desktop.Certificate), RandomNumberGenerator.GetHexString(64), [second.ToString()]);
        if (discover)
            Assert.Equal((SyncStatus.Paired, SyncStatus.Paired), await ExchangeAsync(desktop, phone, offer));
        discovery.Setup(value => value.FindAsync(offer.Pin, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync([first.ToString(), second.ToString()]);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        var attempts = new MockSequence();
        identity.InSequence(attempts)
            .Setup(value => value.ConnectAsync(offer.PairId, !discover, first, offer.Pin, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("Synthetic unavailable adapter"));
        identity.InSequence(attempts)
            .Setup(value => value.ConnectAsync(offer.PairId, !discover, second, offer.Pin, It.IsAny<CancellationToken>()))
            .Returns(async (Guid _, bool _, IPEndPoint _, string pin, CancellationToken token) =>
            {
                await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token);
                var stream = new SslStream(client.GetStream(), false, (_, remote, _, _) =>
                    remote is not null && SyncCertificate.Pin(remote) == pin);
                try
                {
                    await stream.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
                    {
                        TargetHost = "OTP-Harbor",
                        ClientCertificates = [phone.Certificate],
                        LocalCertificateSelectionCallback = (_, _, _, _, _) => phone.Certificate
                    }, token);
                    return stream;
                }
                catch
                {
                    await stream.DisposeAsync();
                    throw;
                }
            });

        var payload = discover ? null : JsonSerializer.Serialize(offer, SyncJson.Default.SyncOffer);
        var accept = listener.AcceptTcpClientAsync(timeout.Token).AsTask();
        var android = phone.Service.RunAsync(null, payload, phone, timeout.Token);
        Assert.Same(accept, await Task.WhenAny(accept, android));
        using var server = await accept;
        var snapshot = (await desktop.Vault.ReadSnapshotAsync()).Value;
        var windows = desktop.Service.ExchangeAsync(server, desktop.Certificate, snapshot.History?.PeerPin,
            discover ? null : offer, snapshot, desktop, timeout.Token);
        var expected = discover ? SyncStatus.NoChanges : SyncStatus.Paired;

        Assert.Equal([expected, expected], await Task.WhenAll(android, windows));
        identity.Verify(value => value.ConnectAsync(offer.PairId, !discover, first, offer.Pin, It.IsAny<CancellationToken>()), Times.Once);
        identity.Verify(value => value.ConnectAsync(offer.PairId, !discover, second, offer.Pin, It.IsAny<CancellationToken>()), Times.Once);
        discovery.Verify(value => value.FindAsync(offer.Pin, false, It.IsAny<CancellationToken>()), discover ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task DesktopPairing_StillAcceptsPeerAfterAnInterruptedHandshake()
    {
        using var desktop = new Device(true);
        using var phone = new Device(false);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var listeners = new SyncListeners();
        listeners.Start([IPAddress.Loopback], desktop.Log, timeout.Token);
        var endpoint = new IPEndPoint(IPAddress.Loopback, listeners.Port);
        var offer = new SyncOffer(SyncOffer.CurrentVersion, Guid.NewGuid(), endpoint.ToString(),
            SyncCertificate.Pin(desktop.Certificate), RandomNumberGenerator.GetHexString(64));
        var snapshot = (await desktop.Vault.ReadSnapshotAsync()).Value;
        var trace = new DeviceSyncTrace(desktop.Log, true);
        trace.SetOperation(pairing: true, passive: false);
        var receiving = desktop.Service.AcceptAndExchangeAsync(listeners, desktop.Certificate, null, offer,
            snapshot, desktop, timeout, trace, passive: false);

        using (var interrupted = new TcpClient())
        {
            await interrupted.ConnectAsync(endpoint, timeout.Token);
            using var interruptedStream = interrupted.GetStream();
            interrupted.Client.Shutdown(SocketShutdown.Send);
            Assert.Equal(0, await interruptedStream.ReadAsync(new byte[1], timeout.Token));
        }
        Assert.False(receiving.IsCompleted);
        Assert.Null(desktop.Code);

        using var connected = new TcpClient();
        await connected.ConnectAsync(endpoint, timeout.Token);
        var phoneSnapshot = (await phone.Vault.ReadSnapshotAsync()).Value;
        var connecting = phone.Service.ExchangeAsync(connected, phone.Certificate, offer.Pin, offer,
            phoneSnapshot, phone, timeout.Token);

        Assert.Equal([SyncStatus.Paired, SyncStatus.Paired], await Task.WhenAll(receiving, connecting));
        Assert.NotNull(desktop.Code);
        Assert.Equal(desktop.Code, phone.Code);
        Assert.Equal(SyncCertificate.Pin(phone.Certificate), (await desktop.Vault.ReadSnapshotAsync()).Value.History!.PeerPin);
    }

    [Fact]
    public async Task PairingDiagnostics_ReportTransportFailureWithoutInvitationOrExceptionDetails()
    {
        const string endpoint = "192.168.10.4:54321";
        const string exceptionDetail = "synthetic socket exception detail";
        var offer = new SyncOffer(SyncOffer.CurrentVersion, Guid.NewGuid(), endpoint, new string('A', 64), new string('B', 64));
        var identity = new Mock<IAndroidSyncIdentity>();
        identity.Setup(value => value.ConnectAsync(offer.PairId, true, It.IsAny<IPEndPoint>(), offer.Pin,
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException(exceptionDetail));
        using var phone = new Device(false, identity.Object);

        var status = await phone.Service.RunAsync(null, JsonSerializer.Serialize(offer, SyncJson.Default.SyncOffer),
            phone, TestContext.Current.CancellationToken);

        Assert.Equal(SyncStatus.ConnectionFailed, status);
        var failure = Assert.Single(phone.Log.Entries, entry => entry.EventId == DeviceSyncLogEvents.Outcome);
        Assert.Equal(LogLevel.Warning, failure.Level);
        Assert.Contains("role=Android operation=Pairing stage=Connecting outcome=ConnectionFailed failure_type=IOException",
            failure.Message, StringComparison.Ordinal);
        Assert.All(phone.Log.Entries, entry =>
        {
            Assert.Null(entry.Exception);
            Assert.DoesNotContain(endpoint, entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(offer.Pin, entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(offer.Token, entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(exceptionDetail, entry.Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task WindowsWitness_PersistsAcrossKeyReopenAndIsRemovedWithIdentity()
    {
        var identity = new WindowsSyncIdentity();
        var id = Guid.NewGuid();
        var token = TestContext.Current.CancellationToken;
        using var key = await identity.OpenAsync(id, true, token);
        try
        {
            Assert.Null(await identity.ReadWitnessAsync(id));
            var pending = new SyncWitness(Guid.NewGuid(), Guid.NewGuid());
            await identity.WriteWitnessAsync(id, pending);
            Assert.Equal(pending, await new WindowsSyncIdentity().ReadWitnessAsync(id));
            var committed = new SyncWitness(pending.Pending!.Value, null);
            await identity.WriteWitnessAsync(id, committed);
            Assert.Equal(committed, await new WindowsSyncIdentity().ReadWitnessAsync(id));
        }
        finally
        {
            await identity.DeleteAsync(id, CancellationToken.None);
        }
        Assert.False(CngKey.Exists($"OtpHarbor.Sync.{id:N}"));
    }

    [Fact]
    public async Task PairAndReconnect_RequiresBothCodesAndOneReviewForSimultaneousStarts()
    {
        using var desktop = new Device(true);
        using var phone = new Device(false);
        var id = Guid.NewGuid();
        var account = new Account(id, "Baseline", "AAAA");
        Assert.True((await desktop.Vault.AddNewAsync(account)).IsSuccess);
        Assert.True((await phone.Vault.AddNewAsync(account)).IsSuccess);

        var offer = new SyncOffer(1, Guid.NewGuid(), "192.168.1.1:1234",
            SyncCertificate.Pin(desktop.Certificate), RandomNumberGenerator.GetHexString(64));
        phone.Approve = false;
        await ExchangeAsync(desktop, phone, offer);
        Assert.Null((await desktop.Vault.ReadSnapshotAsync()).Value.History);
        Assert.Null((await phone.Vault.ReadSnapshotAsync()).Value.History);

        phone.Approve = true;
        Assert.Equal((SyncStatus.Paired, SyncStatus.Paired), await ExchangeAsync(desktop, phone, offer));
        Assert.Empty(desktop.Progress);
        Assert.Empty(phone.Progress);
        Assert.Equal(desktop.Code, phone.Code);
        Assert.Equal(6, desktop.Code!.Length);
        Assert.Contains(desktop.Log.Entries, entry => entry.EventId == DeviceSyncLogEvents.Progress &&
            entry.Message.Contains("operation=Pairing stage=RecoveryCheckpoint", StringComparison.Ordinal));
        Assert.Equal((SyncStatus.Complete, SyncStatus.Complete), await ExchangeAsync(desktop, phone));
        Assert.Equal([SyncProgress.ExchangingAccounts, SyncProgress.Finishing, SyncProgress.AwaitingConfirmation],
            desktop.Progress);
        var baseline = (await desktop.Vault.ReadSnapshotAsync()).Value;
        Assert.Equal((SyncStatus.NoChanges, SyncStatus.NoChanges), await ExchangeAsync(desktop, phone));
        Assert.Equal(baseline.Revision, (await desktop.Vault.ReadSnapshotAsync()).Value.Revision);
        Assert.True((await desktop.Vault.UpdateAsync(new Account(id, "Edited", "AAAA"))).IsSuccess);
        Assert.True((await phone.Vault.DeleteAsync(account)).IsSuccess);
        desktop.RefuseReview = true;
        Assert.Equal((SyncStatus.Cancelled, SyncStatus.Cancelled), await ExchangeAsync(desktop, phone));
        Assert.Contains(phone.Log.Entries, entry => entry.EventId == DeviceSyncLogEvents.Progress &&
            entry.Message.Contains("operation=Sync stage=ReviewApproval", StringComparison.Ordinal));
        Assert.Single((await desktop.Vault.GetAllAsync()).Value);
        Assert.Empty((await phone.Vault.GetAllAsync()).Value);

        desktop.RefuseReview = false;
        desktop.Choice = SyncSide.Android;
        phone.Choice = SyncSide.Desktop;
        Assert.Equal((SyncStatus.Complete, SyncStatus.Complete), await ExchangeAsync(desktop, phone));
        Assert.NotNull(desktop.LastPreview);
        Assert.Null(phone.LastPreview);
        Assert.Empty((await desktop.Vault.GetAllAsync()).Value);
        var deletion = Assert.Single((await desktop.Vault.ReadSnapshotAsync()).Value.History!.Records);
        Assert.True(deletion.Deleted);
        Assert.Equal(deletion, Assert.Single((await phone.Vault.ReadSnapshotAsync()).Value.History!.Records));
        Assert.Equal(SyncStatus.Unpaired, await desktop.Service.ForgetAsync(desktop, TestContext.Current.CancellationToken));
        Assert.True((await desktop.Vault.ReadSnapshotAsync()).Value.History!.Revoked);
        Assert.Equal(SyncStatus.Unpaired, await desktop.Service.GetStatusAsync());
        desktop.Authorization.Lock();
        Assert.Equal(SyncStatus.Unauthorized, await desktop.Service.GetStatusAsync());
    }

    [Fact]
    public async Task Pairing_RequiresVerifiedRecoveryOnBothSides()
    {
        using var desktop = new Device(true);
        using var phone = new Device(false) { Password = "incorrect" };
        var offer = new SyncOffer(1, Guid.NewGuid(), "192.168.1.1:1234",
            SyncCertificate.Pin(desktop.Certificate), RandomNumberGenerator.GetHexString(64));
        Assert.Equal((SyncStatus.Cancelled, SyncStatus.RecoveryFailed), await ExchangeAsync(desktop, phone, offer));
        Assert.Null((await desktop.Vault.ReadSnapshotAsync()).Value.History);
        Assert.Null((await phone.Vault.ReadSnapshotAsync()).Value.History);
    }

    [Theory]
    [InlineData(PreferredUnlockMethod.PlatformQuickUnlock)]
    [InlineData(PreferredUnlockMethod.PlatformDeviceCredential)]
    public async Task PairAndForget_UseSelectedPlatformMethodWithoutSilentFallback(PreferredUnlockMethod method)
    {
        using var desktop = new Device(true);
        using var phone = new Device(false);
        phone.Authorization.SetConfiguration(true, method);
        var token = TestContext.Current.CancellationToken;
        var prompt = phone.Authentication.Setup(value =>
            value.AuthorizeSensitiveOperationAsync(method, It.IsAny<CancellationToken>()));
        var offer = new SyncOffer(1, Guid.NewGuid(), "192.168.1.1:1234",
            SyncCertificate.Pin(desktop.Certificate), RandomNumberGenerator.GetHexString(64));
        prompt.ReturnsAsync(AuthorizationResult.Cancelled);
        Assert.Equal((SyncStatus.Cancelled, SyncStatus.AuthorizationCancelled), await ExchangeAsync(desktop, phone, offer));
        Assert.Empty(phone.PasswordPrompts);
        Assert.Null((await phone.Vault.ReadSnapshotAsync()).Value.History);
        prompt.ReturnsAsync(AuthorizationResult.Success);
        Assert.Equal((SyncStatus.Paired, SyncStatus.Paired), await ExchangeAsync(desktop, phone, offer));
        Assert.Equal([true], phone.PasswordPrompts);
        prompt.ReturnsAsync(AuthorizationResult.PasswordRequired);
        Assert.Equal(SyncStatus.AuthorizationFailed, await phone.Service.ForgetAsync(phone, token));
        Assert.Equal(SyncStatus.Paired, await phone.Service.GetStatusAsync());
        prompt.ReturnsAsync(AuthorizationResult.Success);
        Assert.Equal(SyncStatus.Unpaired, await phone.Service.ForgetAsync(phone, token));
        Assert.Equal([true], phone.PasswordPrompts);
        phone.Authentication.Verify(value => value.TryUnlockWithPasswordAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(PreferredUnlockMethod.Password)]
    [InlineData(PreferredUnlockMethod.PlatformQuickUnlock)]
    [InlineData(PreferredUnlockMethod.PlatformDeviceCredential)]
    public async Task PairedSync_UsesUnlockedVaultWithoutCredentialPrompt(PreferredUnlockMethod method)
    {
        var desktopIdentity = new Mock<IDesktopSyncIdentity>();
        desktopIdentity.Setup(value => value.OpenAsync(It.IsAny<Guid>(), false, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("Stop before binding a real LAN socket"));
        var phoneIdentity = new Mock<IAndroidSyncIdentity>();
        var discovery = new Mock<ISyncDiscovery>();
        using var desktop = new Device(true, desktopIdentity.Object);
        using var phone = new Device(false, phoneIdentity.Object, discovery.Object);
        desktop.Authorization.SetConfiguration(true, method);
        phone.Authorization.SetConfiguration(true, method);
        foreach (var device in new[] { desktop, phone })
            device.Authentication.Setup(value => value.AuthorizeSensitiveOperationAsync(method, It.IsAny<CancellationToken>()))
                .ReturnsAsync(AuthorizationResult.Success);
        var offer = new SyncOffer(SyncOffer.CurrentVersion, Guid.NewGuid(), "192.168.1.1:1234",
            SyncCertificate.Pin(desktop.Certificate), RandomNumberGenerator.GetHexString(64));
        Assert.Equal((SyncStatus.Paired, SyncStatus.Paired), await ExchangeAsync(desktop, phone, offer));
        var token = TestContext.Current.CancellationToken;
        var endpoint = IPEndPoint.Parse(offer.Endpoint);
        discovery.Setup(value => value.FindAsync(offer.Pin, true, It.IsAny<CancellationToken>())).ReturnsAsync([offer.Endpoint]);
        phoneIdentity.Setup(value => value.ConnectAsync(offer.PairId, false, endpoint, offer.Pin, It.IsAny<CancellationToken>()))
            .Returns((Guid _, bool _, IPEndPoint _, string _, CancellationToken sessionToken) =>
            {
                phone.Authorization.Lock();
                return Task.FromCanceled<Stream>(sessionToken);
            });

        Assert.Equal(SyncStatus.ConnectionFailed, await desktop.Service.RunAsync(endpoint.Address.ToString(), null, desktop, token));
        desktopIdentity.Verify(value => value.OpenAsync(offer.PairId, false, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(SyncStatus.Unauthorized, await phone.Service.ReceiveAsync(phone, token));
        Assert.Equal(SyncStatus.Unauthorized, await phone.Service.RunAsync(offer.Endpoint, null, phone, token));
        discovery.Verify(value => value.FindAsync(offer.Pin, true, It.IsAny<CancellationToken>()), Times.Once);
        phoneIdentity.Verify(value => value.ConnectAsync(offer.PairId, false, endpoint, offer.Pin, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal([true], desktop.PasswordPrompts);
        Assert.Equal([true], phone.PasswordPrompts);
        foreach (var device in new[] { desktop, phone })
            device.Authentication.Verify(value => value.AuthorizeSensitiveOperationAsync(method, It.IsAny<CancellationToken>()),
                method == PreferredUnlockMethod.Password ? Times.Never() : Times.Once());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PairedSync_RequiresOneInitiatorAndUsesCurrentVault(bool desktopInitiates)
    {
        using var desktop = new Device(true);
        using var phone = new Device(false);
        var offer = new SyncOffer(SyncOffer.CurrentVersion, Guid.NewGuid(), "192.168.1.1:1234",
            SyncCertificate.Pin(desktop.Certificate), RandomNumberGenerator.GetHexString(64));
        Assert.Equal((SyncStatus.Paired, SyncStatus.Paired), await ExchangeAsync(desktop, phone, offer));
        var source = desktopInitiates ? desktop : phone;
        var receiver = desktopInitiates ? phone : desktop;
        var waitingSnapshot = (await receiver.Vault.ReadSnapshotAsync()).Value;
        var account = new Account(Guid.NewGuid(), "Added while waiting", "AAAA");
        Assert.True((await receiver.Vault.AddNewAsync(account)).IsSuccess);

        Assert.Equal((SyncStatus.Cancelled, SyncStatus.Cancelled),
            await ExchangeAsync(desktop, phone, desktopPassive: true, phonePassive: true));
        Assert.Empty((await source.Vault.GetAllAsync()).Value);
        Assert.Null(source.LastPreview);
        Assert.Null(receiver.LastPreview);
        receiver.AllowIncoming = false;
        Assert.Equal((SyncStatus.Cancelled, SyncStatus.Cancelled),
            await ExchangeAsync(desktop, phone, desktopPassive: !desktopInitiates, phonePassive: desktopInitiates));
        Assert.Empty((await source.Vault.GetAllAsync()).Value);
        Assert.Null(source.LastPreview);
        receiver.AllowIncoming = true;

        var expected = desktopInitiates ? (SyncStatus.Complete, SyncStatus.NoChanges) :
            (SyncStatus.NoChanges, SyncStatus.Complete);
        Assert.Equal(expected, await ExchangeAsync(desktop, phone,
            desktopPassive: !desktopInitiates, phonePassive: desktopInitiates, waitingSnapshot: waitingSnapshot));
        Assert.Equal(account.ID, Assert.Single((await source.Vault.GetAllAsync()).Value).ID);
        Assert.Single(source.LastPreview!.Changes);
        Assert.Null(receiver.LastPreview);
        Assert.True(receiver.Incoming);
        Assert.Equal([true], desktop.PasswordPrompts);
        Assert.Equal([true], phone.PasswordPrompts);
    }

    [Fact]
    public async Task MixedOfflineChanges_RequireCompleteChoicesAndConvergeOnRetry()
    {
        using var desktop = new Device(true);
        using var phone = new Device(false);
        var baseline = Enumerable.Range(1, 42)
            .Select(index => new Account(Guid.NewGuid(), $"Example {index:D2}", "AAAA", $"demo{index:D2}@example.invalid"))
            .ToArray();
        baseline[2] = new Account(baseline[2].ID, "Mail", "AAAA", periodSeconds: 60, algorithm: "SHA256", digits: 8);
        baseline[9] = baseline[9].WithFavorite(true);
        baseline[11] = new Account(baseline[11].ID, "東京", "AAAA", "名@example.invalid");
        Assert.True((await desktop.Vault.CommitImportAsync(baseline)).IsSuccess);
        var offer = new SyncOffer(1, Guid.NewGuid(), "192.168.1.1:1234",
            SyncCertificate.Pin(desktop.Certificate), RandomNumberGenerator.GetHexString(64));
        Assert.Equal((SyncStatus.Paired, SyncStatus.Paired), await ExchangeAsync(desktop, phone, offer));
        Assert.Equal((SyncStatus.NoChanges, SyncStatus.Complete), await ExchangeAsync(desktop, phone, desktopPassive: true));
        Assert.Equal(42, phone.LastPreview!.Changes.Count);
        Assert.Empty(phone.LastPreview.Conflicts);
        Assert.Null(desktop.LastPreview);

        var left = baseline.ToArray();
        var right = baseline.ToArray();
        left[1] = new Account(baseline[1].ID, "Desktop edit", "AAAA");
        right[2] = new Account(baseline[2].ID, "Mail", "AAAA", periodSeconds: 30, algorithm: "SHA256", digits: 8);
        left[3] = right[3] = new Account(baseline[3].ID, "Matching edit", "AAAA");
        left[4] = new Account(baseline[4].ID, "Desktop title", "AAAA");
        right[4] = new Account(baseline[4].ID, "Android title", "AAAA");
        right[5] = new Account(baseline[5].ID, "Android edit", "AAAA");
        left[6] = new Account(baseline[6].ID, "Desktop edit", "AAAA");
        left[9] = baseline[9].WithFavorite(false);
        right[9] = baseline[9].WithGroup(new AccountGroup(Guid.NewGuid(), "Work", "#4C956C"));
        var recreated = new Account(Guid.NewGuid(), baseline[10].Issuer, "BBBB", baseline[10].AccountName);
        var addedDesktop = new Account(Guid.NewGuid(), "Duplicate", "AAAA", "test@example.invalid");
        var addedAndroid = new Account(Guid.NewGuid(), "Duplicate", "BBBB", "test@example.invalid");
        Assert.True((await desktop.Vault.CommitImportAsync(
            [.. left.Except([baseline[5], baseline[7], baseline[8], baseline[10]]), addedDesktop])).IsSuccess);
        Assert.True((await phone.Vault.CommitImportAsync(
            [.. right.Except([baseline[6], baseline[7]]), addedAndroid])).IsSuccess);
        var beforeDesktop = (await desktop.Vault.ReadSnapshotAsync()).Value;
        var beforePhone = (await phone.Vault.ReadSnapshotAsync()).Value;
        var choices = new Dictionary<SyncKey, SyncSide>
        {
            [new(baseline[4].ID)] = SyncSide.Android,
            [new(baseline[5].ID)] = SyncSide.Desktop,
            [new(baseline[6].ID)] = SyncSide.Android,
            [new(baseline[9].ID)] = SyncSide.Android
        };
        phone.RefuseReview = true;
        Assert.Equal((SyncStatus.Cancelled, SyncStatus.Cancelled), await ExchangeAsync(desktop, phone, desktopPassive: true));
        Assert.Equal(choices.Keys.OrderBy(key => key.Id), phone.LastPreview!.Conflicts.Select(conflict => conflict.Key));
        phone.RefuseReview = false;
        desktop.Choices = new Dictionary<SyncKey, SyncSide>();
        await Assert.ThrowsAsync<InvalidDataException>(() => ExchangeAsync(desktop, phone, phonePassive: true));
        Assert.Equal(beforeDesktop.Revision, (await desktop.Vault.ReadSnapshotAsync()).Value.Revision);
        Assert.Equal(beforePhone.Revision, (await phone.Vault.ReadSnapshotAsync()).Value.Revision);

        desktop.Choices = choices;
        Assert.Equal((SyncStatus.Complete, SyncStatus.Complete), await ExchangeAsync(desktop, phone, phonePassive: true));
        Assert.True((await phone.Vault.AddNewAsync(recreated)).IsSuccess);
        Assert.Equal((SyncStatus.Complete, SyncStatus.NoChanges), await ExchangeAsync(desktop, phone, desktopPassive: true));
        var expected = baseline.ToDictionary(account => account.ID);
        foreach (var account in new[] { left[1], right[2], right[3], right[4], right[9], addedDesktop, addedAndroid, recreated })
            expected[account.ID] = account;
        var deleted = new[] { 5, 6, 7, 8, 10 }.Select(index => baseline[index].ID).ToHashSet();
        foreach (var id in deleted) expected.Remove(id);
        var a = (await desktop.Vault.ReadSnapshotAsync()).Value;
        var b = (await phone.Vault.ReadSnapshotAsync()).Value;
        foreach (var snapshot in new[] { a, b })
        {
            Assert.Equal(expected.Keys.Order(), snapshot.Accounts.Select(account => account.ID).Order());
            Assert.All(snapshot.Accounts, account => Assert.True(VaultSyncHistory.SameContent(expected[account.ID], account)));
            Assert.True(deleted.SetEquals(snapshot.History!.Records.Where(record => record.Deleted).Select(record => record.Id)));
        }
        Assert.Equal(a.History!.Records.OrderBy(record => record.Id), b.History!.Records.OrderBy(record => record.Id));
        Assert.Equal(a.History.GroupRecords.OrderBy(record => record.Id), b.History.GroupRecords.OrderBy(record => record.Id));
        Assert.Equal((SyncStatus.NoChanges, SyncStatus.NoChanges), await ExchangeAsync(desktop, phone, phonePassive: true));
        Assert.Equal(a.Revision, (await desktop.Vault.ReadSnapshotAsync()).Value.Revision);
        Assert.Equal(b.Revision, (await phone.Vault.ReadSnapshotAsync()).Value.Revision);
    }

    [Fact]
    public async Task ReceiverStop_CancelsInitiatorReviewBeforeWritingEitherVault()
    {
        using var desktop = new Device(true);
        using var phone = new Device(false);
        var account = new Account(Guid.NewGuid(), "Example", "AAAA");
        Assert.True((await desktop.Vault.AddNewAsync(account)).IsSuccess);
        var offer = new SyncOffer(SyncOffer.CurrentVersion, Guid.NewGuid(), "192.168.1.1:1234",
            SyncCertificate.Pin(desktop.Certificate), RandomNumberGenerator.GetHexString(64));
        Assert.Equal((SyncStatus.Paired, SyncStatus.Paired), await ExchangeAsync(desktop, phone, offer));
        var desktopBefore = (await desktop.Vault.ReadSnapshotAsync()).Value.Revision;
        var phoneBefore = (await phone.Vault.ReadSnapshotAsync()).Value.Revision;
        using var stop = new CancellationTokenSource();
        var reviewPresented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reviewCancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        desktop.OnReviewWithCancellation = async token =>
        {
            reviewPresented.TrySetResult();
            using var registration = token.Register(() => reviewCancelled.TrySetResult());
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        };
        var exchange = ExchangeAsync(desktop, phone, phonePassive: true, phoneStop: stop);
        var testToken = TestContext.Current.CancellationToken;
        await reviewPresented.Task.WaitAsync(TimeSpan.FromSeconds(5), testToken);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => exchange);
        await reviewCancelled.Task.WaitAsync(TimeSpan.FromSeconds(2), testToken);
        Assert.Null(phone.LastPreview);
        Assert.Equal(desktopBefore, (await desktop.Vault.ReadSnapshotAsync()).Value.Revision);
        Assert.Equal(phoneBefore, (await phone.Vault.ReadSnapshotAsync()).Value.Revision);
    }

    [Fact]
    public async Task Preview_RefusalAndConcurrentEditsPreventWritesOnBothSides()
    {
        using var desktop = new Device(true);
        using var phone = new Device(false);
        var account = new Account(Guid.NewGuid(), "Example", "AAAA");
        Assert.True((await desktop.Vault.AddNewAsync(account)).IsSuccess);
        var offer = new SyncOffer(1, Guid.NewGuid(), "192.168.1.1:1234",
            SyncCertificate.Pin(desktop.Certificate), RandomNumberGenerator.GetHexString(64));
        Assert.Equal((SyncStatus.Paired, SyncStatus.Paired), await ExchangeAsync(desktop, phone, offer));
        phone.RefuseReview = true;
        Assert.Equal((SyncStatus.Cancelled, SyncStatus.Cancelled), await ExchangeAsync(desktop, phone, desktopPassive: true));
        var change = Assert.Single(phone.LastPreview!.Changes);
        Assert.Equal(SyncSide.Android, change.Target);
        Assert.Equal(SyncChangeKind.Added, change.Kind);
        Assert.Empty((await phone.Vault.GetAllAsync()).Value);
        phone.RefuseReview = false;
        desktop.OnReview = async () => Assert.True((await desktop.Vault.UpdateAsync(account.WithFavorite(true))).IsSuccess);
        Assert.Equal((SyncStatus.Stale, SyncStatus.Cancelled), await ExchangeAsync(desktop, phone));
        Assert.Empty((await phone.Vault.GetAllAsync()).Value);
        Assert.True(Assert.Single((await desktop.Vault.GetAllAsync()).Value).IsFavorite);
    }

    [Fact]
    public void Merge_GroupAndAccountConflictsHaveIndependentChoicesAndConverge()
    {
        var id = Guid.NewGuid();
        var group = new AccountGroup(id, "Baseline", "#4C956C");
        var before = new Account(id, "Example", "AAAA", group: group);
        var left = before.WithGroup(new AccountGroup(id, "New name", "#4C956C"));
        var right = before.WithGroup(null).WithFavorite(true);
        var pair = VaultSyncHistory.Enroll(Guid.NewGuid(), new string('A', 64), true, [before]);
        var records = new[] { new SyncRecord(id, new(1, 1), false) };
        pair = pair with { Records = records, GroupRecords = records };
        var a = pair.ApplyLocalChanges([before], [left]);
        var b = (pair with { IsDesktop = false }).ApplyLocalChanges([before], [right]);
        var plan = DeviceSyncMerge.Preview(pair,
            new([left], a.Records) { GroupRecords = a.GroupRecords },
            new([right], b.Records) { GroupRecords = b.GroupRecords }).Value;
        Assert.Equal(2, plan.Conflicts.Count);
        var choices = new Dictionary<SyncKey, SyncSide> { [new(id)] = SyncSide.Desktop, [new(id, true)] = SyncSide.Android };
        var merged = plan.Resolve(pair, choices).Value;
        Assert.Empty(Assert.Single(merged.Accounts).Groups);
        Assert.True(Assert.Single(merged.GroupRecords).Deleted);
        Assert.False(Assert.Single(merged.Records).Deleted);
        Assert.True((pair with { Records = merged.Records, GroupRecords = merged.GroupRecords })
            .CanReplace(a, [left], merged.Accounts));
        Assert.False(DeviceSyncMerge.Preview(pair, merged, merged).Value.HasChanges);
    }

    [Fact]
    public void Merge_RejectsPeerCountersThatWouldExhaustLocalEdits()
    {
        var account = new Account(Guid.NewGuid(), "Example", "AAAA");
        var pair = VaultSyncHistory.Enroll(Guid.NewGuid(), new string('A', 64), true, [account]);
        var local = new SyncBatch([account], pair.Records);
        var remote = new SyncBatch([account], [new(account.ID, new(1, ulong.MaxValue), false)]);
        Assert.True(DeviceSyncMerge.Preview(pair, local, remote).IsFailed);
        Assert.False((pair with { Records = remote.Records }).CanReplace(pair, [account], [account]));
    }

    [Fact]
    public void RePair_PreservesTombstonesAndRequiresExplicitChoiceAgainstRecoveredAccount()
    {
        var account = new Account(Guid.NewGuid(), "Deleted", "AAAA");
        var retired = VaultSyncHistory.Enroll(Guid.NewGuid(), new string('A', 64), true, [account])
            .ApplyLocalChanges([account], []) with { Revoked = true };
        var pair = VaultSyncHistory.Enroll(Guid.NewGuid(), new string('B', 64), true, [], retired);
        var recovered = VaultSyncHistory.Enroll(pair.PairId, new string('C', 64), false, [account]);
        var plan = DeviceSyncMerge.Preview(pair, new([], pair.Records), new([account], recovered.Records)).Value;
        Assert.Single(plan.Conflicts);
        Assert.True(plan.Resolve(pair, new Dictionary<SyncKey, SyncSide>()).IsFailed);
        var merged = plan.Resolve(pair, new Dictionary<SyncKey, SyncSide> { [new(account.ID)] = SyncSide.Desktop }).Value;
        Assert.Empty(merged.Accounts);
        Assert.True(Assert.Single(merged.Records).Deleted);
    }

    [Fact]
    public async Task WrongPeer_CannotReceiveAccounts()
    {
        using var desktop = new Device(true);
        using var phone = new Device(false);
        var offer = new SyncOffer(1, Guid.NewGuid(), "192.168.1.1:1234",
            SyncCertificate.Pin(desktop.Certificate), RandomNumberGenerator.GetHexString(64));
        await ExchangeAsync(desktop, phone, offer);
        using var stranger = new Device(false);
        var state = (await phone.Vault.ReadSnapshotAsync()).Value;
        var empty = (await stranger.Vault.ReadSnapshotAsync()).Value;
        Assert.True((await stranger.Vault.CommitSyncAsync(empty, [], state.History!, TestContext.Current.CancellationToken)).Value);
        var failure = await Record.ExceptionAsync(() => ExchangeAsync(desktop, stranger));
        Assert.True(failure is AuthenticationException or IOException);
        Assert.Null(stranger.Code);
        Assert.Empty((await stranger.Vault.GetAllAsync()).Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OneCommit_RetryPreservesReviewedChoiceAndNewerLocalEdit(bool desktopFirst)
    {
        using var desktop = new Device(true);
        using var phone = new Device(false);
        var account = new Account(Guid.NewGuid(), "Baseline", "AAAA");
        var pairId = Guid.NewGuid();
        foreach (var device in new[] { desktop, phone })
        {
            Assert.True((await device.Vault.AddNewAsync(account)).IsSuccess);
            var initial = (await device.Vault.ReadSnapshotAsync()).Value;
            var history = VaultSyncHistory.Enroll(pairId, new string('A', 64), device == desktop, initial.Accounts);
            Assert.True((await device.Vault.CommitSyncAsync(initial, initial.Accounts, history, TestContext.Current.CancellationToken)).Value);
        }
        var a = (await desktop.Vault.ReadSnapshotAsync()).Value;
        var b = (await phone.Vault.ReadSnapshotAsync()).Value;
        var plan = DeviceSyncMerge.Preview(a.History!, new(a.Accounts, a.History!.Records), new(b.Accounts, b.History!.Records)).Value;
        var baseline = plan.Resolve(a.History!, new Dictionary<SyncKey, SyncSide>()).Value;
        foreach (var device in new[] { desktop, phone })
        {
            var current = (await device.Vault.ReadSnapshotAsync()).Value;
            Assert.True((await device.Vault.CommitSyncAsync(current, baseline.Accounts,
                current.History! with { Records = baseline.Records }, TestContext.Current.CancellationToken)).Value);
        }
        Assert.True((await desktop.Vault.UpdateAsync(new Account(account.ID, "Edited", "AAAA"))).IsSuccess);
        Assert.True((await phone.Vault.DeleteAsync(account)).IsSuccess);
        a = (await desktop.Vault.ReadSnapshotAsync()).Value;
        b = (await phone.Vault.ReadSnapshotAsync()).Value;
        plan = DeviceSyncMerge.Preview(a.History!, new(a.Accounts, a.History!.Records), new(b.Accounts, b.History!.Records)).Value;
        Assert.Single(plan.Conflicts);
        Assert.True(plan.Resolve(a.History!, new Dictionary<SyncKey, SyncSide>()).IsFailed);
        var merged = plan.Resolve(a.History!, new Dictionary<SyncKey, SyncSide> { [new(account.ID)] = SyncSide.Android }).Value;
        var first = desktopFirst ? desktop : phone;
        var snapshot = desktopFirst ? a : b;
        Assert.True((await first.Vault.CommitSyncAsync(snapshot, merged.Accounts,
            snapshot.History! with { Records = merged.Records }, TestContext.Current.CancellationToken)).Value);
        var added = new Account(Guid.NewGuid(), "New", "BBBB");
        Assert.True((await first.Vault.AddNewAsync(added)).IsSuccess);
        a = (await desktop.Vault.ReadSnapshotAsync()).Value;
        b = (await phone.Vault.ReadSnapshotAsync()).Value;
        plan = DeviceSyncMerge.Preview(a.History!, new(a.Accounts, a.History!.Records), new(b.Accounts, b.History!.Records)).Value;
        Assert.Empty(plan.Conflicts);
        var retry = plan.Resolve(a.History!, new Dictionary<SyncKey, SyncSide>()).Value;
        Assert.Equal(added.ID, Assert.Single(retry.Accounts).ID);
        Assert.True(retry.Records.Single(record => record.Id == account.ID).Deleted);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public async Task Wire_RejectsInvalidLengthsBeforeReadingPayload(int length)
    {
        using var stream = new MemoryStream(BitConverter.GetBytes(IPAddress.HostToNetworkOrder(length)));
        var wire = new SyncWire(stream, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidDataException>(() => wire.ReadAsync(SyncJson.Default.SyncBatch));
    }

    private static async Task<(SyncStatus, SyncStatus)> ExchangeAsync(Device desktop, Device phone, SyncOffer? offer = null,
        bool desktopPassive = false, bool phonePassive = false, AccountVaultSnapshot? waitingSnapshot = null,
        CancellationTokenSource? phoneStop = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        var connect = client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
        using var server = await listener.AcceptTcpClientAsync(timeout.Token);
        await connect;
        var a = (await desktop.Vault.ReadSnapshotAsync()).Value;
        var b = (await phone.Vault.ReadSnapshotAsync()).Value;
        var left = desktop.Service.ExchangeAsync(server, desktop.Certificate, a.History?.PeerPin, offer,
            desktopPassive ? waitingSnapshot ?? a : a, desktop, timeout.Token, passive: desktopPassive);
        using var phoneLifetime = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, phoneStop?.Token ?? default);
        var right = phone.Service.ExchangeAsync(client, phone.Certificate, b.History?.PeerPin ?? offer!.Pin, offer,
            phonePassive ? waitingSnapshot ?? b : b, phone, phoneLifetime.Token, passive: phonePassive);
        var results = await Task.WhenAll(left, right);
        return (results[0], results[1]);
    }

    private sealed class Device : IDisposable, ISyncInteraction
    {
        private readonly string _directory = Directory.CreateTempSubdirectory("otph-sync-").FullName;
        private readonly SecurityContext _security = new();
        private readonly Guid _keyId = Guid.NewGuid();
        private readonly WindowsSyncIdentity _identity = new();
        private readonly ECDsa _key;
        public X509Certificate2 Certificate { get; }
        public AuthorizationState Authorization { get; } = new();
        public AccountDAL Vault { get; }
        public DeviceSyncService Service { get; }
        public bool Approve { get; set; } = true;
        public string Password { get; set; } = "synthetic password";
        public List<SyncProgress> Progress { get; } = [];
        public List<bool> PasswordPrompts { get; } = [];
        public Mock<IAuthorizationService> Authentication { get; } = new();
        public bool RefuseReview { get; set; }
        public bool Incoming { get; private set; }
        public bool AllowIncoming { get; set; } = true;
        public SyncPreview? LastPreview { get; private set; }
        public Func<Task>? OnReview { get; set; }
        public Func<CancellationToken, Task>? OnReviewWithCancellation { get; set; }
        public string? Code { get; private set; }
        public SyncSide Choice { get; set; }
        public IReadOnlyDictionary<SyncKey, SyncSide>? Choices { get; set; }

        public RecordingSyncLogger Log { get; } = new();

        public Device(bool desktop, ISyncIdentity? syncIdentity = null, ISyncDiscovery? discovery = null)
        {
            _key = _identity.OpenAsync(_keyId, true, CancellationToken.None).GetAwaiter().GetResult();
            Certificate = SyncCertificate.Create(_key);
            var dek = RandomNumberGenerator.GetBytes(32);
            _security.SetDek(dek);
            Authorization.SetConfiguration(true, PreferredUnlockMethod.Password);
            Authorization.Unlock();
            var path = Path.Combine(_directory, "vault");
            var vault = new VaultService(_security);
            var files = NoOpPlatformFileSecurity.Instance;
            Vault = new AccountDAL(NullLogger<AccountDAL>.Instance, vault, path, files);
            var auth = Authentication;
            auth.SetupGet(service => service.State).Returns(Authorization);
            auth.Setup(service => service.TryUnlockWithPasswordAsync("synthetic password", It.IsAny<CancellationToken>()))
                .ReturnsAsync(AuthorizationResult.Success);
            var passwords = new MasterPasswordService(NullLogger<MasterPasswordService>.Instance);
            var wrapper = passwords.WrapKeyV2Async(dek, "synthetic password").GetAwaiter().GetResult();
            CryptographicOperations.ZeroMemory(dek);
            var store = new Mock<IAuthorizationEnvelopeStore>();
            store.Setup(value => value.LoadAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Ok<AuthorizationEnvelopeV2?>(new AuthorizationEnvelopeV2 { PasswordWrapper = wrapper }));
            var snapshots = new AutomaticBackupSnapshotService(path, store.Object, passwords, vault, files,
                TimeProvider.System, NullLogger<AutomaticBackupSnapshotService>.Instance);
            var recovery = new SyncRecovery(path, snapshots, vault, files, NullLogger<SyncRecovery>.Instance);
            Service = new DeviceSyncService(desktop, Vault, auth.Object, syncIdentity ?? Mock.Of<ISyncIdentity>(),
                discovery ?? Mock.Of<ISyncDiscovery>(), Mock.Of<IAutomaticBackupCoordinator>(), recovery, Log);
        }

        public void ShowStatus(SyncStatus status, string? detail = null) { }
        public void ReportProgress(SyncProgress progress) => Progress.Add(progress);

        public Task<bool> BeginIncomingAsync(CancellationToken token)
        {
            Incoming = true;
            return Task.FromResult(AllowIncoming);
        }

        public Task<string?> RequestPasswordAsync(bool enrollment, CancellationToken token)
        {
            PasswordPrompts.Add(enrollment);
            return Task.FromResult<string?>(Password);
        }

        public Task<bool> ConfirmCodeAsync(string code, CancellationToken token)
        {
            Code = code;
            return Task.FromResult(Approve);
        }

        public async Task<IReadOnlyDictionary<SyncKey, SyncSide>?> ReviewAsync(SyncPreview preview, CancellationToken token)
        {
            LastPreview = preview;
            if (OnReview is not null) await OnReview();
            if (OnReviewWithCancellation is not null) await OnReviewWithCancellation(token);
            return RefuseReview ? null : Choices ?? preview.Conflicts.ToDictionary(conflict => conflict.Key, _ => Choice);
        }

        public void Dispose()
        {
            Vault.Dispose();
            _security.Dispose();
            Certificate.Dispose();
            _key.Dispose();
            _identity.DeleteAsync(_keyId, CancellationToken.None).GetAwaiter().GetResult();
            Directory.Delete(_directory, true);
        }
    }

    private sealed class RecordingSyncLogger : ILogger<DeviceSyncService>
    {
        public List<(LogLevel Level, EventId EventId, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, eventId, formatter(state, exception), exception));
    }
}
