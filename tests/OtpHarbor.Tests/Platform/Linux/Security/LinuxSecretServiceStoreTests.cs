using System.Text;
using Microsoft.Extensions.Logging;
using Moq;
using TOTP.Core.Security.Models;
using TOTP.Platform.Linux.Security;

namespace TOTP.Tests.Platform.Linux.Security;

public sealed class LinuxSecretServiceStoreTests
{
    [Theory]
    [InlineData(false, false, PlatformSecretStoreAvailability.NotConfigured, 0)]
    [InlineData(true, false, PlatformSecretStoreAvailability.NotConfigured, 1)]
    [InlineData(true, true, PlatformSecretStoreAvailability.Available, 1)]
    public async Task GetAvailabilityAsync_RequiresReachableStoreWithoutReadingEntries(
        bool hasSessionBus, bool reachable, PlatformSecretStoreAvailability expected, int expectedProbes)
    {
        var runtime = new FakeRuntime { HasSessionBus = hasSessionBus, StoreIsReachable = reachable };

        var availability = await CreateSut(runtime).GetAvailabilityAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, availability);
        Assert.Equal(expectedProbes, runtime.AvailabilityProbeCount);
        Assert.Equal(0, runtime.CallCount);
    }

    [Fact]
    public async Task StoreAsync_PreservesLegacyKeyringBytesAndWipesTemporaryEncoding()
    {
        var runtime = new FakeRuntime();
        var sut = CreateSut(runtime);
        var secret = new byte[] { 0, 1, 2, 255 };

        var result = await sut.StoreAsync("opaque-reference", secret, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal("opaque-reference", runtime.LastReference);
        Assert.Equal("AAEC/w==\n", Encoding.ASCII.GetString(runtime.LastInputCopy!));
        Assert.Equal(new byte[runtime.LastInput.Length], runtime.LastInput.ToArray());
    }

    [Fact]
    public async Task RetrieveAsync_DecodesLegacyBytesIntoCallerOwnedBufferAndClearsInput()
    {
        var storedValue = Encoding.ASCII.GetBytes("AQIDBA==\n");
        var runtime = new FakeRuntime
        {
            StoredValue = storedValue
        };
        var sut = CreateSut(runtime);

        var result = await sut.RetrieveAsync("opaque-reference", TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        using var secret = Assert.IsType<SensitiveBuffer>(result.Value);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, secret.Memory.ToArray());
        Assert.All(storedValue, value => Assert.Equal(0, value));
    }

    [Fact]
    public async Task RetrieveAsync_WhenLookupHasNoMatch_ReturnsSuccessfulNull()
    {
        var result = await CreateSut(new FakeRuntime()).RetrieveAsync(
            "missing",
            TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task RetrieveAsync_WhenOutputIsNotBase64_FailsWithoutReturningData()
    {
        var runtime = new FakeRuntime
        {
            StoredValue = Encoding.ASCII.GetBytes("not-base64\n")
        };

        var result = await CreateSut(runtime).RetrieveAsync(
            "reference",
            TestContext.Current.CancellationToken);

        var error = Assert.IsType<PlatformSecretStoreError>(Assert.Single(result.Errors));
        Assert.Equal(PlatformSecretStoreErrorCode.InvalidSecret, error.Code);
    }

    [Fact]
    public async Task Operations_WhenSessionBusIsMissing_FailClosedBeforeCallingLibsecret()
    {
        var runtime = new FakeRuntime { HasSessionBus = false };

        var result = await CreateSut(runtime).StoreAsync(
            "reference",
            new byte[] { 1 },
            TestContext.Current.CancellationToken);

        var error = Assert.IsType<PlatformSecretStoreError>(Assert.Single(result.Errors));
        Assert.Equal(PlatformSecretStoreErrorCode.Unavailable, error.Code);
        Assert.Equal(0, runtime.CallCount);
    }

    [Fact]
    public async Task DeleteAsync_TreatsAbsentItemAsSuccess()
    {
        var result = await CreateSut(new FakeRuntime()).DeleteAsync(
            "missing",
            TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task RetrieveAsync_WhenBackendFails_DistinguishesFailureFromMissingItem()
    {
        var runtime = new FakeRuntime { OperationError = new InvalidOperationException() };

        var result = await CreateSut(runtime).RetrieveAsync("reference", TestContext.Current.CancellationToken);

        var error = Assert.IsType<PlatformSecretStoreError>(Assert.Single(result.Errors));
        Assert.Equal(PlatformSecretStoreErrorCode.RetrieveFailed, error.Code);
    }

    [Fact]
    public async Task StoreAsync_WhenCancelled_ClearsTemporaryEncodingBeforeReturning()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var runtime = new FakeRuntime { CancelOnStore = cancellation };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateSut(runtime).StoreAsync("reference", new byte[] { 1 }, cancellation.Token));

        Assert.Equal(new byte[runtime.LastInput.Length], runtime.LastInput.ToArray());
    }

    private static LinuxSecretServiceStore CreateSut(ILinuxSecretServiceRuntime runtime) =>
        new(runtime, Mock.Of<ILogger<LinuxSecretServiceStore>>());

    private sealed class FakeRuntime : ILinuxSecretServiceRuntime
    {
        public bool IsPlatformSupported { get; init; } = true;
        public bool HasSessionBus { get; set; } = true;
        public bool StoreIsReachable { get; init; }
        public int AvailabilityProbeCount { get; private set; }
        public byte[]? StoredValue { get; init; }
        public Exception? OperationError { get; init; }
        public CancellationTokenSource? CancelOnStore { get; init; }
        public int CallCount { get; private set; }
        public string? LastReference { get; private set; }
        public ReadOnlyMemory<byte> LastInput { get; private set; }
        public byte[]? LastInputCopy { get; private set; }

        public Task<bool> IsSecretStoreReachableAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AvailabilityProbeCount++;
            return Task.FromResult(StoreIsReachable);
        }

        public Task<bool> StoreAsync(string reference, ReadOnlyMemory<byte> encodedSecret, CancellationToken cancellationToken)
        {
            CallCount++;
            LastReference = reference;
            LastInput = encodedSecret;
            LastInputCopy = encodedSecret.ToArray();
            CancelOnStore?.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(true);
        }

        public Task<byte[]?> RetrieveAsync(string reference, int maximumLength, CancellationToken cancellationToken)
        {
            CallCount++;
            return OperationError is null ? Task.FromResult(StoredValue) : Task.FromException<byte[]?>(OperationError);
        }

        public Task DeleteAsync(string reference, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.CompletedTask;
        }
    }
}
