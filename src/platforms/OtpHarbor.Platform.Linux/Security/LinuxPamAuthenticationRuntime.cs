using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace TOTP.Platform.Linux.Security;

public enum LinuxPamAuthenticationStatus
{
    Succeeded,
    NotConfigured,
    Unavailable,
    Cancelled,
    Failed
}

public interface ILinuxPamAuthenticationRuntime
{
    bool IsPlatformSupported { get; }
    bool IsConfigured { get; }

    Task<LinuxPamAuthenticationStatus> AuthenticateAsync(
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Invokes an application-specific PAM service without accepting password
/// prompts. The configured PAM stack may use pam_u2f, pam_fprintd, a smart
/// card module, or another administrator-approved user-presence mechanism.
/// </summary>
public sealed class LinuxPamAuthenticationRuntime(
    ILogger<LinuxPamAuthenticationRuntime> logger) : ILinuxPamAuthenticationRuntime
{
    public const string ServiceName = "otp-harbor";
    public const string ServiceProfilePath = "/etc/pam.d/otp-harbor";

    private const int PamSuccess = 0;
    private const int PamConversationError = 19;

    public bool IsPlatformSupported => OperatingSystem.IsLinux();

    public bool IsConfigured => IsPlatformSupported
        && File.Exists(ServiceProfilePath)
        && NativeLibrary.TryLoad("libpam.so.0", out var handle)
        && Release(handle);

    public async Task<LinuxPamAuthenticationStatus> AuthenticateAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsPlatformSupported) return LinuxPamAuthenticationStatus.Unavailable;
        if (!File.Exists(ServiceProfilePath)) return LinuxPamAuthenticationStatus.NotConfigured;

        try
        {
            // PAM is a synchronous C API. Keep the conversation and native
            // buffers off the Avalonia UI thread. Cancellation is checked both
            // before and after the call; pam_end must always run to release
            // the PAM handle even when a module fails.
            // Do not detach a native PAM call when the UI operation is
            // cancelled. PAM has no portable cancellation primitive; waiting
            // for the call to return keeps the conversation and pam_end
            // lifetime bounded to this authorization attempt.
            var result = await Task.Run(AuthenticateCore, CancellationToken.None);
            cancellationToken.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return LinuxPamAuthenticationStatus.Cancelled;
        }
        catch (DllNotFoundException)
        {
            return LinuxPamAuthenticationStatus.Unavailable;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Linux PAM authentication failed safely. failure_type={FailureType}",
                exception.GetType().Name);
            return LinuxPamAuthenticationStatus.Failed;
        }
    }

    private static bool Release(IntPtr handle)
    {
        NativeLibrary.Free(handle);
        return true;
    }

    private LinuxPamAuthenticationStatus AuthenticateCore()
    {
        PamConversationDelegate conversation = Conversation;
        var pamConversation = new PamConversation
        {
            Conversation = conversation,
            ApplicationData = IntPtr.Zero
        };

        var status = pam_start(
            ServiceName,
            Environment.UserName,
            ref pamConversation,
            out var handle);
        if (status != PamSuccess)
            return MapStatus(status);

        try
        {
            status = pam_authenticate(handle, 0);
            if (status == PamSuccess)
                status = pam_acct_mgmt(handle, 0);
            return MapStatus(status);
        }
        finally
        {
            _ = pam_end(handle, status);
            GC.KeepAlive(conversation);
        }
    }

    private static LinuxPamAuthenticationStatus MapStatus(int status) => status switch
    {
        PamSuccess => LinuxPamAuthenticationStatus.Succeeded,
        3 or 4 or 5 => LinuxPamAuthenticationStatus.NotConfigured,
        6 or 9 or 10 or 11 or 19 => LinuxPamAuthenticationStatus.Failed,
        _ => LinuxPamAuthenticationStatus.Failed
    };

    internal static int Conversation(
        int messageCount,
        IntPtr messages,
        IntPtr responses,
        IntPtr applicationData)
    {
        if (messageCount <= 0 || messageCount > 64 || messages == IntPtr.Zero || responses == IntPtr.Zero)
            return PamConversationError;

        Marshal.WriteIntPtr(responses, IntPtr.Zero);
        for (var index = 0; index < messageCount; index++)
        {
            var message = Marshal.ReadIntPtr(messages, index * IntPtr.Size);
            // Only PAM_ERROR_MSG and PAM_TEXT_INFO may be acknowledged.
            if (message == IntPtr.Zero || Marshal.ReadInt32(message) is not (3 or 4))
                return PamConversationError;
        }
        // Linux-PAM owns the contiguous response array and frees it with libc free().
        var array = calloc((nuint)messageCount, (nuint)Marshal.SizeOf<PamResponse>());
        if (array == IntPtr.Zero) return PamConversationError;
        Marshal.WriteIntPtr(responses, array);
        return PamSuccess;
    }

    [DllImport("libc", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr calloc(nuint count, nuint size);

    [DllImport("libpam.so.0", CallingConvention = CallingConvention.Cdecl)]
    private static extern int pam_start(
        string service,
        string? user,
        ref PamConversation conversation,
        out IntPtr handle);

    [DllImport("libpam.so.0", CallingConvention = CallingConvention.Cdecl)]
    private static extern int pam_authenticate(IntPtr handle, int flags);

    [DllImport("libpam.so.0", CallingConvention = CallingConvention.Cdecl)]
    private static extern int pam_acct_mgmt(IntPtr handle, int flags);

    [DllImport("libpam.so.0", CallingConvention = CallingConvention.Cdecl)]
    private static extern int pam_end(IntPtr handle, int status);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int PamConversationDelegate(
        int messageCount,
        IntPtr messages,
        IntPtr responses,
        IntPtr applicationData);

    [StructLayout(LayoutKind.Sequential)]
    private struct PamConversation
    {
        public PamConversationDelegate Conversation;
        public IntPtr ApplicationData;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PamResponse
    {
        public IntPtr Response;
        public int ResponseRetCode;
    }
}
