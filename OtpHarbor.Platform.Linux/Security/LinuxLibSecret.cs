using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TOTP.Platform.Linux.Security;

internal static partial class LinuxLibSecret
{
    private const string Secret = "libsecret-1.so.0";
    private const string GLib = "libglib-2.0.so.0";
    private const string GObject = "libgobject-2.0.so.0";
    private const string Gio = "libgio-2.0.so.0";
    // Keep writing the original attribute so older installed versions can read new entries.
    private const string ApplicationId = "io.github.legends.totpmanager";
    private const string DesktopApplicationId = "io.github.legends.otp-harbor";
    private const string Label = "OTP Harbor device secret";

    private static readonly Lazy<bool> LibraryAvailable = new(CheckLibrary);
    private static readonly Lazy<(nint Hash, nint Equal, nint Free)> StringFunctions = new(LoadStringFunctions);

    internal static bool IsAvailable => OperatingSystem.IsLinux() && LibraryAvailable.Value;

    internal static Task<bool> StoreAsync(string reference, ReadOnlyMemory<byte> encodedSecret, CancellationToken token) =>
        RunAsync(ApplicationId, reference, (attributes, cancellable) =>
        {
            using var value = CreateValue(encodedSecret.Span);
            var stored = secret_password_storev_binary_sync(0, attributes, 0, Label, value, cancellable, out var error);
            CheckError(error, token);
            return stored != 0;
        }, token);

    internal static async Task<byte[]?> RetrieveAsync(string reference, int maximumLength, CancellationToken token) =>
        await LookupAsync(ApplicationId, reference, maximumLength, token) ??
        await LookupAsync(DesktopApplicationId, reference, maximumLength, token);

    private static Task<byte[]?> LookupAsync(string applicationId, string reference, int maximumLength,
        CancellationToken token) =>
        RunAsync(applicationId, reference, (attributes, cancellable) =>
        {
            using var value = secret_password_lookupv_binary_sync(0, attributes, cancellable, out var error);
            CheckError(error, token);
            if (value.IsInvalid) return null;

            token.ThrowIfCancellationRequested();
            var data = secret_value_get(value, out var length);
            if (length > (nuint)maximumLength || data == 0)
                throw new InvalidDataException("Invalid Secret Service value size.");

            var encoded = new byte[(int)length];
            Marshal.Copy(data, encoded, 0, encoded.Length);
            return encoded;
        }, token);

    internal static async Task DeleteAsync(string reference, CancellationToken token)
    {
        await ClearAsync(ApplicationId, reference, token);
        await ClearAsync(DesktopApplicationId, reference, token);
    }

    private static Task<bool> ClearAsync(string applicationId, string reference, CancellationToken token) =>
        RunAsync(applicationId, reference, (attributes, cancellable) =>
        {
            secret_password_clearv_sync(0, attributes, cancellable, out var error);
            CheckError(error, token);
            // Clear only deletes unlocked items. Search without requesting an unlock or loading secret values.
            if (HasMatchingItem(attributes, cancellable, token))
                throw new InvalidOperationException("The native Secret Service item could not be removed.");

            return true;
        }, token);

    private static unsafe bool HasMatchingItem(AttributesHandle attributes, CancellableHandle cancellable,
        CancellationToken token)
    {
        var matches = secret_password_searchv_sync(0, attributes, 0, cancellable, out var error);
        try
        {
            CheckError(error, token);
            return matches != 0;
        }
        finally
        {
            if (matches != 0) g_list_free_full(matches, &UnrefSearchResult);
        }
    }

    [UnmanagedCallersOnly]
    private static void UnrefSearchResult(nint item) => g_object_unref(item);

    private static Task<T> RunAsync<T>(string applicationId, string reference,
        Func<AttributesHandle, CancellableHandle, T> operation, CancellationToken token) => Task.Run(() =>
    {
        using var cancellable = g_cancellable_new();
        using var registration = token.UnsafeRegister(static (state, _) => g_cancellable_cancel((CancellableHandle)state!),
            cancellable);
        token.ThrowIfCancellationRequested();

        var (hash, equal, free) = StringFunctions.Value;
        using var attributes = g_hash_table_new_full(hash, equal, free, free);
        g_hash_table_insert(attributes, g_strdup("application"), g_strdup(applicationId));
        g_hash_table_insert(attributes, g_strdup("reference"), g_strdup(reference));
        return operation(attributes, cancellable);
    }, token);

    private static unsafe SecretValueHandle CreateValue(ReadOnlySpan<byte> encodedSecret)
    {
        fixed (byte* bytes = encodedSecret)
            return secret_value_new(bytes, encodedSecret.Length, "text/plain");
    }

    private static void CheckError(nint error, CancellationToken token)
    {
        if (error == 0) return;
        g_error_free(error);
        token.ThrowIfCancellationRequested();
        throw new InvalidOperationException("The native Secret Service operation failed.");
    }

    private static bool CheckLibrary()
    {
        if (!NativeLibrary.TryLoad(Secret, out var library)) return false;
        try
        {
            return NativeLibrary.TryGetExport(library, nameof(secret_password_storev_binary_sync), out _)
                && NativeLibrary.TryGetExport(library, nameof(secret_password_lookupv_binary_sync), out _)
                && NativeLibrary.TryGetExport(library, nameof(secret_password_clearv_sync), out _)
                && NativeLibrary.TryGetExport(library, nameof(secret_password_searchv_sync), out _);
        }
        finally { NativeLibrary.Free(library); }
    }

    private static (nint Hash, nint Equal, nint Free) LoadStringFunctions()
    {
        // Keep GLib loaded for the native callbacks held by the attribute tables.
        var library = NativeLibrary.Load(GLib);
        try
        {
            return (NativeLibrary.GetExport(library, "g_str_hash"), NativeLibrary.GetExport(library, "g_str_equal"),
                NativeLibrary.GetExport(library, "g_free"));
        }
        catch
        {
            NativeLibrary.Free(library);
            throw;
        }
    }

    [LibraryImport(Secret, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int secret_password_storev_binary_sync(nint schema, AttributesHandle attributes,
        nint collection, string label, SecretValueHandle value,
        CancellableHandle cancellable, out nint error);

    [LibraryImport(Secret)]
    private static partial SecretValueHandle secret_password_lookupv_binary_sync(nint schema,
        AttributesHandle attributes, CancellableHandle cancellable, out nint error);

    [LibraryImport(Secret)]
    private static partial int secret_password_clearv_sync(nint schema, AttributesHandle attributes,
        CancellableHandle cancellable, out nint error);

    [LibraryImport(Secret)]
    private static partial nint secret_password_searchv_sync(nint schema, AttributesHandle attributes, int flags,
        CancellableHandle cancellable, out nint error);

    [LibraryImport(Secret, StringMarshalling = StringMarshalling.Utf8)]
    private static unsafe partial SecretValueHandle secret_value_new(byte* secret, nint length, string contentType);

    [LibraryImport(Secret)]
    private static partial nint secret_value_get(SecretValueHandle value, out nuint length);

    [LibraryImport(Secret)]
    private static partial void secret_value_unref(nint value);

    [LibraryImport(GLib)]
    private static partial AttributesHandle g_hash_table_new_full(nint hash, nint equal, nint freeKey, nint freeValue);

    [LibraryImport(GLib)]
    private static partial int g_hash_table_insert(AttributesHandle attributes, nint key, nint value);

    [LibraryImport(GLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint g_strdup(string value);

    [LibraryImport(GLib)]
    private static partial void g_hash_table_unref(nint attributes);

    [LibraryImport(GLib)]
    private static partial void g_error_free(nint error);

    [LibraryImport(GLib)]
    private static unsafe partial void g_list_free_full(nint list, delegate* unmanaged<nint, void> freeItem);

    [LibraryImport(Gio)]
    private static partial CancellableHandle g_cancellable_new();

    [LibraryImport(Gio)]
    private static partial void g_cancellable_cancel(CancellableHandle cancellable);

    [LibraryImport(GObject)]
    private static partial void g_object_unref(nint instance);

    private sealed class AttributesHandle() : SafeHandleZeroOrMinusOneIsInvalid(true)
    {
        protected override bool ReleaseHandle() { g_hash_table_unref(handle); return true; }
    }

    private sealed class SecretValueHandle() : SafeHandleZeroOrMinusOneIsInvalid(true)
    {
        protected override bool ReleaseHandle() { secret_value_unref(handle); return true; }
    }

    private sealed class CancellableHandle() : SafeHandleZeroOrMinusOneIsInvalid(true)
    {
        protected override bool ReleaseHandle() { g_object_unref(handle); return true; }
    }
}
