using System.Text.Json;
using TOTP.Core.Enums;
using TOTP.Core.Security.Models;
using TOTP.Core.Serialization;

namespace TOTP.Core.Security;

/// <summary>Device-local encoding of an encrypted PIN enrollment held outside the authorization envelope.</summary>
public static class RetainedPinWrapperCodec
{
    public static byte[] Serialize(PlatformQuickUnlockWrapperV2 wrapper)
    {
        if (PlatformQuickUnlockContract.GetUnlockMethod(wrapper) != PreferredUnlockMethod.AppPin)
            throw new ArgumentException("Expected a supported PIN wrapper.", nameof(wrapper));

        return JsonSerializer.SerializeToUtf8Bytes(wrapper, CoreJsonContext.Default.PlatformQuickUnlockWrapperV2);
    }

    public static PlatformQuickUnlockWrapperV2? Deserialize(ReadOnlySpan<byte> payload)
    {
        try
        {
            var wrapper = JsonSerializer.Deserialize(payload, CoreJsonContext.Default.PlatformQuickUnlockWrapperV2);
            return PlatformQuickUnlockContract.GetUnlockMethod(wrapper) == PreferredUnlockMethod.AppPin ? wrapper : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
