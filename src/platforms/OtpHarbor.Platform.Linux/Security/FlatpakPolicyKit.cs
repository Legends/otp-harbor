using Tmds.DBus.Protocol;
using TOTP.Core.Security.Models;

namespace TOTP.Platform.Linux.Security;

internal static class FlatpakPolicyKit
{
    private const string SystemBusSocket = "/run/dbus/system_bus_socket";
    private const string Authority = "org.freedesktop.PolicyKit1";
    private const string AuthorityInterface = Authority + ".Authority";
    private const string AuthorityPath = "/org/freedesktop/PolicyKit1/Authority";
    private const string Action = "io.github.legends.otp-harbor.flatpak.unlock";
    private const uint AllowUserInteraction = 1;

    internal static bool IsConfigured => File.Exists(SystemBusSocket);

    internal static Task<LinuxPamAuthenticationStatus> AuthenticateAsync(CancellationToken token) =>
        WithAuthorityAsync(connection => LinuxSystemAuthentication.RequireChallengeAsync(
            interactive => CheckAsync(connection, interactive, token)), token);

    internal static async Task<PlatformQuickUnlockAvailability> GetAvailabilityAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var permissionDeclared = HasAuthorityPermission(File.ReadLines("/.flatpak-info"));
        if (!IsConfigured)
            return permissionDeclared
                ? PlatformQuickUnlockAvailability.TemporarilyUnavailable
                : PlatformQuickUnlockAvailability.SandboxPermissionMissing;

        try
        {
            return await WithAuthorityAsync(async connection =>
            {
                if (!await HasHostActionAsync(connection).WaitAsync(TimeSpan.FromSeconds(3), token))
                    return PlatformQuickUnlockAvailability.HostAuthenticationPolicyMissing;

                return await CheckAsync(connection, false, token) == 2
                    ? PlatformQuickUnlockAvailability.Available
                    : PlatformQuickUnlockAvailability.TemporarilyUnavailable;
            }, token);
        }
        catch (DBusErrorReplyException error) when (!permissionDeclared && error.ErrorName is
            "org.freedesktop.DBus.Error.AccessDenied" or "org.freedesktop.DBus.Error.ServiceUnknown" or
            "org.freedesktop.DBus.Error.NameHasNoOwner")
        {
            // A filtered system bus can exist for another service while hiding PolicyKit.
            return PlatformQuickUnlockAvailability.SandboxPermissionMissing;
        }
    }

    internal static bool HasAuthorityPermission(IEnumerable<string> metadata)
    {
        var inSystemBusPolicy = false;
        foreach (var rawLine in metadata)
        {
            var line = rawLine.Trim();
            if (line.StartsWith('['))
                inSystemBusPolicy = line == "[System Bus Policy]";
            else if (inSystemBusPolicy && line is Authority + "=talk" or Authority + "=own")
                return true;
        }

        return false;
    }

    private static Task<bool> HasHostActionAsync(DBusConnection connection)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(destination: Authority, path: AuthorityPath, @interface: AuthorityInterface,
            member: "EnumerateActions", signature: "s");
        writer.WriteString("C");
        return connection.CallMethodAsync(writer.CreateMessage(), static (message, _) =>
        {
            var reader = message.GetBodyReader();
            var actions = reader.ReadArrayStart(DBusType.Struct);
            while (reader.HasNext(actions))
            {
                if (reader.ReadString() == Action)
                    return true;

                // Skip the other ActionDescription fields to reach the next action ID.
                for (var field = 0; field < 5; field++)
                    reader.ReadString();
                reader.ReadUInt32();
                reader.ReadUInt32();
                reader.ReadUInt32();
                reader.SkipTo(reader.ReadDictionaryStart());
            }

            return false;
        });
    }

    private static async Task<T> WithAuthorityAsync<T>(Func<DBusConnection, Task<T>> check, CancellationToken token)
    {
        // Flatpak exposes a filtered host connection at this path. Ignore environment overrides.
        using var connection = new DBusConnection("unix:path=" + SystemBusSocket);
        await connection.ConnectAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3), token);
        return await check(connection);
    }

    private static async Task<int> CheckAsync(DBusConnection connection, bool interactive, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var cancellationId = interactive ? Guid.NewGuid().ToString("N") : string.Empty;
        try
        {
            return await SendCheckAsync(connection, interactive, cancellationId)
                .WaitAsync(TimeSpan.FromSeconds(interactive ? 90 : 3), token);
        }
        catch (DBusErrorReplyException error) when (error.ErrorName == Authority + ".Error.Cancelled")
        {
            return 3;
        }
        catch (Exception error) when (interactive && error is OperationCanceledException or TimeoutException)
        {
            await CancelCheckAsync(connection, cancellationId);
            throw;
        }
    }

    private static Task<int> SendCheckAsync(DBusConnection connection, bool interactive, string cancellationId)
    {
        var caller = connection.UniqueName ?? throw new InvalidOperationException("PolicyKit requires a system bus identity.");
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(destination: Authority, path: AuthorityPath, @interface: AuthorityInterface,
            member: "CheckAuthorization", signature: "(sa{sv})sa{ss}us");
        writer.WriteStructureStart();
        writer.WriteString("system-bus-name");
        writer.WriteDictionary([new KeyValuePair<string, VariantValue>("name", VariantValue.String(caller))]);
        writer.WriteString(Action);
        var details = writer.WriteDictionaryStart();
        writer.WriteDictionaryEnd(details);
        writer.WriteUInt32(interactive ? AllowUserInteraction : 0);
        writer.WriteString(cancellationId);
        return connection.CallMethodAsync(writer.CreateMessage(), static (message, _) =>
        {
            var reader = message.GetBodyReader();
            reader.AlignStruct();
            var authorized = reader.ReadBool();
            var challenge = reader.ReadBool();
            var dismissed = false;
            var temporary = false;
            var details = reader.ReadDictionaryStart();
            while (reader.HasNext(details))
            {
                var name = reader.ReadString();
                var value = reader.ReadString();
                dismissed |= name == "polkit.dismissed" && value == "true";
                temporary |= name == "polkit.temporary_authorization_id";
            }
            return GetCheckResult(authorized, challenge, dismissed, temporary);
        });
    }

    internal static int GetCheckResult(bool authorized, bool challenge, bool dismissed, bool temporary)
    {
        if (dismissed) return 3;
        if (temporary || (authorized && challenge)) return 1;
        if (authorized) return 0;
        return challenge ? 2 : 1;
    }

    private static async Task CancelCheckAsync(DBusConnection connection, string cancellationId)
    {
        try
        {
            MessageBuffer request;
            using (var writer = connection.GetMessageWriter())
            {
                writer.WriteMethodCallHeader(destination: Authority, path: AuthorityPath, @interface: AuthorityInterface,
                    member: "CancelCheckAuthorization", signature: "s");
                writer.WriteString(cancellationId);
                request = writer.CreateMessage();
            }
            await connection.CallMethodAsync(request).WaitAsync(TimeSpan.FromSeconds(1));
        }
        catch (Exception error) when (error is DBusExceptionBase or TimeoutException)
        {
            // The request may already have ended. The connection is disposed next.
        }
    }
}
