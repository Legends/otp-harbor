using System.Net;
using System.Globalization;
using System.Security.Cryptography;
using TOTP.Localization;
using Xunit;

namespace OtpHarbor.SyncPoc;

public sealed class RememberedPairingTests
{
    public static bool IsWindows => OperatingSystem.IsWindows();

    [Fact]
    public void FailedApprovalDoesNotActivateTheReconnectCredential()
    {
        var persistFailed = true;
        var credential = RandomNumberGenerator.GetHexString(64);
        var session = new PairingSession(TimeProvider.System, saveVerifier: _ =>
        {
            if (persistFailed) throw new IOException("Synthetic verifier write failure.");
        });
        var receipt = session.Pair(session.PairingToken, credential);
        Assert.NotNull(receipt);

        Assert.Throws<IOException>(() => session.Approve());
        Assert.False(session.CanExchange(receipt.SessionToken));
        Assert.False(session.CanExchange(credential));

        persistFailed = false;
        Assert.True(session.Approve());
        Assert.True(session.CanExchange(receipt.SessionToken));
        Assert.True(session.CanExchange(credential));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("zh-Hans")]
    public void PairingStringsArePresentInEverySupportedCulture(string language)
    {
        var keys = CommonStringKeys.All.Where(key => key.StartsWith("SyncPoc", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(keys);
        var culture = CultureInfo.GetCultureInfo(language);
        var catalog = new LocalizationCatalog();
        Assert.Empty(catalog.GetMissingKeys(keys, culture));
        var transfer = string.Format(culture, catalog.Get(CommonStringKeys.SyncPocTransfer, culture), SyntheticAccounts.Desktop, SyntheticAccounts.Android);
        Assert.Contains(SyntheticAccounts.Desktop, transfer);
        Assert.Contains(SyntheticAccounts.Android, transfer);
    }

    [Fact(Skip = "Requires Windows CNG.", SkipUnless = nameof(IsWindows))]
    public async Task ApprovedPeerReconnectsAfterRestartAndAddressChangeUntilForgotten()
    {
        if (!OperatingSystem.IsWindows()) return;

        var directory = Directory.CreateTempSubdirectory("otpharbor-sync-tests-");
        var keyName = $"OtpHarbor.SyncPoc.Test.{Guid.NewGuid():N}";
        var store = new WindowsPairingStore(directory.FullName, keyName);
        var credential = RandomNumberGenerator.GetHexString(64);
        var otherCredential = RandomNumberGenerator.GetHexString(64);
        var cancellation = TestContext.Current.CancellationToken;
        try
        {
            string pin;
            await using (var first = await DesktopSyncHost.StartWindowsAsync(IPAddress.Loopback, IPAddress.Loopback, store, cancellation))
            {
                pin = first.Offer.CertificatePin;
                Assert.True(first.Offer.CanRemember);
                using var phone = new PinnedSyncClient(first.Offer);
                Assert.Null(await phone.PairAsync(cancellation));
                var receipt = await phone.PairAsync(cancellation, credential);
                Assert.NotNull(receipt);
                Assert.False(store.HasPeer);
                Assert.False(await phone.ExchangeAsync(receipt, cancellation));
                Assert.False(await phone.ExchangeAsync(credential, cancellation));

                Assert.True(first.Approve());
                Assert.True(store.HasPeer);
                Assert.DoesNotContain(credential, File.ReadAllText(Path.Combine(directory.FullName, "peer.verifier")));
                Assert.True(await phone.ExchangeAsync(receipt, cancellation));
            }

            var reboundAddress = IPAddress.Parse("127.0.0.2");
            await using (var restarted = await DesktopSyncHost.StartWindowsAsync(reboundAddress, reboundAddress, store, cancellation))
            {
                Assert.True(restarted.Reconnecting);
                Assert.False(restarted.Offer.CanRemember);
                Assert.Equal(pin, restarted.Offer.CertificatePin);

                using var phone = new PinnedSyncClient(restarted.Offer.Endpoint, pin);
                Assert.False(await phone.ExchangeAsync(otherCredential, cancellation));
                Assert.True(await phone.ExchangeAsync(credential, cancellation));
                using var wrongPin = new PinnedSyncClient(restarted.Offer.Endpoint, new string('0', 64));
                await Assert.ThrowsAsync<HttpRequestException>(() => wrongPin.ExchangeAsync(credential, cancellation));

                using var unsolicited = new PinnedSyncClient(restarted.Offer);
                Assert.Null(await unsolicited.PairAsync(cancellation));
            }

            store.Forget();
            await using var revoked = await DesktopSyncHost.StartWindowsAsync(IPAddress.Loopback, IPAddress.Loopback, store, cancellation);
            Assert.False(revoked.Reconnecting);
            using var oldPhone = new PinnedSyncClient(revoked.Offer.Endpoint, pin);
            Assert.False(await oldPhone.ExchangeAsync(credential, cancellation));
        }
        finally
        {
            if (CngKey.Exists(keyName))
            {
                using var key = CngKey.Open(keyName);
                key.Delete();
            }
            directory.Delete(recursive: true);
        }
    }
}
