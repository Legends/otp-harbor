#if TOTP_PLATFORM_LINUX
using Microsoft.Extensions.Logging.Abstractions;
using TOTP.Core.Security.Models;
using TOTP.Platform.Linux.Security;

namespace TOTP.Avalonia.Desktop.Startup;

internal static class LinuxKeyringProbe
{
    public static async Task<bool> RunAsync(bool expectUnavailable)
    {
        var store = new LinuxSecretServiceStore(new LinuxSecretServiceRuntime(),
            NullLogger<LinuxSecretServiceStore>.Instance);
        using var operation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            var available = await store.GetAvailabilityAsync(operation.Token) == PlatformSecretStoreAvailability.Available;
            if (expectUnavailable) return !available;
            if (!available) return false;

            var reference = $"otp-harbor-keyring-probe-{Guid.NewGuid():N}";
            var marker = "otp-harbor-keyring-probe"u8.ToArray();
            var matched = false;
            var removed = false;
            try
            {
                if ((await store.StoreAsync(reference, marker, operation.Token)).IsSuccess)
                {
                    var read = await store.RetrieveAsync(reference, operation.Token);
                    using var value = read.IsSuccess ? read.Value : null;
                    matched = value is not null && value.Memory.Span.SequenceEqual(marker);
                }
            }
            finally
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                removed = (await store.DeleteAsync(reference, cleanup.Token)).IsSuccess;
            }

            if (!matched || !removed) return false;
            var missing = await store.RetrieveAsync(reference, operation.Token);
            using var unexpectedValue = missing.IsSuccess ? missing.Value : null;
            return missing.IsSuccess && unexpectedValue is null;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
#endif
