using FluentResults;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;
using TOTP.Platform.Linux.Security;

namespace TOTP.Tests.Platform.Linux.Security;

public sealed class LinuxPamQuickUnlockTests
{
    [Fact]
    public async Task RegisterAndUnlock_RequiresPamPresenceAndRoundTripsVaultKey()
    {
        var authentication = new FakeAuthentication();
        var store = new FakeSecretStore();
        var sut = CreateSut(authentication, store);
        var vaultKey = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();

        var registered = await sut.RegisterAsync(vaultKey, TestContext.Current.CancellationToken);

        Assert.True(registered.IsSuccess);
        Assert.Equal(1, authentication.CallCount);
        Assert.Single(store.Secrets);

        var unlocked = await sut.TryUnlockAsync(registered.Value, TestContext.Current.CancellationToken);

        Assert.True(unlocked.IsSuccess);
        Assert.Equal(2, authentication.CallCount);
        using var attempt = unlocked.Value;
        Assert.Equal(vaultKey, attempt.VaultKey!.Memory.ToArray());
    }

    [Theory]
    [InlineData(LinuxPamAuthenticationStatus.Failed, PlatformQuickUnlockStatus.VerificationFailed)]
    [InlineData(LinuxPamAuthenticationStatus.Cancelled, PlatformQuickUnlockStatus.Cancelled)]
    [InlineData(LinuxPamAuthenticationStatus.NotConfigured, PlatformQuickUnlockStatus.NotConfigured)]
    [InlineData(LinuxPamAuthenticationStatus.Unavailable, PlatformQuickUnlockStatus.NotAvailable)]
    public async Task TryUnlock_WhenPresenceDoesNotSucceed_DoesNotReadSecretStore(
        LinuxPamAuthenticationStatus status, PlatformQuickUnlockStatus expected)
    {
        var authentication = new FakeAuthentication
        {
            Status = status
        };
        var store = new FakeSecretStore();
        var sut = CreateSut(authentication, store);
        var wrapper = CreateWrapper();

        var result = await sut.TryUnlockAsync(wrapper, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        using var attempt = result.Value;
        Assert.Equal(expected, attempt.Status);
        Assert.Equal(0, store.RetrieveCallCount);
    }

    [Fact]
    public async Task TryUnlock_WithTamperedWrapper_FailsBeforePamPrompt()
    {
        var authentication = new FakeAuthentication();
        var store = new FakeSecretStore();
        var sut = CreateSut(authentication, store);
        var wrapper = CreateWrapper() with
        {
            KeyReference = "OTP_HARBOR_UNATTENDED_0123456789abcdef0123456789abcdef"
        };

        var result = await sut.TryUnlockAsync(wrapper, TestContext.Current.CancellationToken);

        Assert.True(result.IsFailed);
        Assert.Equal(PlatformQuickUnlockErrorCode.InvalidMetadata,
            Assert.IsType<PlatformQuickUnlockError>(Assert.Single(result.Errors)).Code);
        Assert.Equal(0, authentication.CallCount);
    }

    [Fact]
    public async Task TryUnlock_WhenCancelled_PropagatesCancellationBeforeReadingSecretStore()
    {
        var authentication = new FakeAuthentication();
        var store = new FakeSecretStore();
        var sut = CreateSut(authentication, store);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.TryUnlockAsync(CreateWrapper(), cancellation.Token));

        Assert.Equal(0, authentication.CallCount);
        Assert.Equal(0, store.RetrieveCallCount);
    }

    [Fact]
    public async Task Availability_WhenPamProfileIsMissing_ReturnsNotConfigured()
    {
        var authentication = new FakeAuthentication { IsConfigured = false };
        var sut = CreateSut(authentication, new FakeSecretStore());

        var availability = await sut.GetAvailabilityAsync(TestContext.Current.CancellationToken);

        Assert.Equal(PlatformQuickUnlockAvailability.NotConfigured, availability);
    }

    private static LinuxPamQuickUnlock CreateSut(
        ILinuxPamAuthenticationRuntime authentication,
        IPlatformSecretStore store) =>
        new(authentication, store, NullLogger<LinuxPamQuickUnlock>.Instance);

    private static PlatformQuickUnlockWrapperV2 CreateWrapper() => new()
    {
        Provider = PlatformQuickUnlockContract.LinuxPamProvider,
        ProviderVersion = PlatformQuickUnlockContract.LinuxPamProviderVersion,
        AuthenticationPolicy = PlatformQuickUnlockContract.UserVerificationRequired,
        KeyReference = PlatformQuickUnlockContract.LinuxPamReferencePrefix
            + "0123456789abcdef0123456789abcdef",
        WrappedKey = new PlatformWrappedKeyV2
        {
            Algorithm = AesGcmWrappedKeyV2.AlgorithmIdentifier,
            Nonce = new byte[12],
            Ciphertext = new byte[48]
        }
    };

    private sealed class FakeAuthentication : ILinuxPamAuthenticationRuntime
    {
        public bool IsPlatformSupported { get; init; } = true;
        public bool IsConfigured { get; init; } = true;
        public LinuxPamAuthenticationStatus Status { get; init; } = LinuxPamAuthenticationStatus.Succeeded;
        public int CallCount { get; private set; }

        public Task<LinuxPamAuthenticationStatus> AuthenticateAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            return Task.FromResult(Status);
        }
    }

    private sealed class FakeSecretStore : IPlatformSecretStore
    {
        public string ProviderId => "fake-secret-store";
        public Dictionary<string, byte[]> Secrets { get; } = [];
        public int RetrieveCallCount { get; private set; }

        public Task<PlatformSecretStoreAvailability> GetAvailabilityAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(PlatformSecretStoreAvailability.Available);

        public Task<Result> StoreAsync(
            string secretReference,
            ReadOnlyMemory<byte> secret,
            CancellationToken cancellationToken = default)
        {
            Secrets[secretReference] = secret.ToArray();
            return Task.FromResult(Result.Ok());
        }

        public Task<Result<SensitiveBuffer?>> RetrieveAsync(
            string secretReference,
            CancellationToken cancellationToken = default)
        {
            RetrieveCallCount++;
            return Task.FromResult(Result.Ok<SensitiveBuffer?>(
                Secrets.TryGetValue(secretReference, out var value)
                    ? SensitiveBuffer.CopyFrom(value)
                    : null));
        }

        public Task<Result> DeleteAsync(
            string secretReference,
            CancellationToken cancellationToken = default)
        {
            Secrets.Remove(secretReference);
            return Task.FromResult(Result.Ok());
        }
    }
}
