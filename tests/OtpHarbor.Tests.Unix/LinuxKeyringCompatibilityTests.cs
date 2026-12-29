using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TOTP.Platform.Linux.Security;

namespace TOTP.Tests.Unix;

public sealed class LinuxKeyringCompatibilityTests
{
    private const string CurrentApplicationId = "io.github.legends.otp-harbor";
    private const string LegacyApplicationId = "io.github.legends.totpmanager";

    public static bool NativeKeyringTestEnabled => OperatingSystem.IsLinux() &&
        Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_SECRET_SERVICE") == "1";

    [Fact(Skip = "Requires an unlocked Linux test keyring and secret-tool.", SkipUnless = nameof(NativeKeyringTestEnabled))]
    public async Task RetrieveAndDelete_HandlesBothLinuxKeyringNames()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var reference = "OTP_HARBOR_TEST_" + Guid.NewGuid().ToString("N");
        var alternateKey = new byte[] { 1, 2, 3 };
        var originalKey = new byte[] { 4, 5, 6 };
        var store = new LinuxSecretServiceStore(new LinuxSecretServiceRuntime(), NullLogger<LinuxSecretServiceStore>.Instance);

        try
        {
            Assert.Equal(0, await RunSecretToolAsync("store", LegacyApplicationId, reference, alternateKey, cancellationToken));
            var alternate = await store.RetrieveAsync(reference, cancellationToken);
            Assert.True(alternate.IsSuccess);
            using var alternateValue = alternate.Value;
            Assert.NotNull(alternateValue);
            Assert.Equal(alternateKey, alternateValue.Memory.ToArray());

            Assert.True((await store.StoreAsync(reference, originalKey, cancellationToken)).IsSuccess);
            var original = await store.RetrieveAsync(reference, cancellationToken);
            Assert.True(original.IsSuccess);
            using var originalValue = original.Value;
            Assert.NotNull(originalValue);
            Assert.Equal(originalKey, originalValue.Memory.ToArray());
            Assert.Equal(0, await RunSecretToolAsync("clear", CurrentApplicationId, reference, null, cancellationToken));
            var fallback = await store.RetrieveAsync(reference, cancellationToken);
            Assert.True(fallback.IsSuccess);
            using var fallbackValue = fallback.Value;
            Assert.NotNull(fallbackValue);
            Assert.Equal(alternateKey, fallbackValue.Memory.ToArray());

            Assert.True((await store.DeleteAsync(reference, cancellationToken)).IsSuccess);
            var deleted = await store.RetrieveAsync(reference, cancellationToken);
            Assert.True(deleted.IsSuccess);
            Assert.Null(deleted.Value);
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await RunSecretToolAsync("clear", CurrentApplicationId, reference, null, cleanup.Token);
            await RunSecretToolAsync("clear", LegacyApplicationId, reference, null, cleanup.Token);
        }
    }

    private static async Task<int> RunSecretToolAsync(string action, string applicationId, string reference,
        byte[]? value, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo("secret-tool") { RedirectStandardInput = true, UseShellExecute = false };
        startInfo.ArgumentList.Add(action);
        if (value is not null)
            startInfo.ArgumentList.Add("--label=OTP Harbor synthetic keyring compatibility test");
        foreach (var argument in new[] { "application", applicationId, "reference", reference })
            startInfo.ArgumentList.Add(argument);
        using var process = Process.Start(startInfo)!;
        if (value is not null)
            await process.StandardInput.WriteLineAsync(Convert.ToBase64String(value).AsMemory(), cancellationToken);
        process.StandardInput.Close();
        await process.WaitForExitAsync(cancellationToken);
        return process.ExitCode;
    }
}
