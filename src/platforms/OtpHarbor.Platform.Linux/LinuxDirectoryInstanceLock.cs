using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using TOTP.Core.Platform;

namespace TOTP.Platform.Linux;

public sealed class LinuxDirectoryInstanceLock(string directory) : IInstanceLock
{
    private const int CloseOnExec = 0x80000;
    private const int NonBlockingOpen = 0x800;
    private const int ExclusiveNonBlockingLock = 2 | 4;
    private const int WouldBlock = 11;

    private SafeFileHandle? _handle;
    private bool _attempted;
    private bool _disposed;

    public static string NativeInstanceDirectory
    {
        get
        {
            // A terminal or transient user service can supply different runtime and temp variables.
            var userId = GetEffectiveUserId().ToString(System.Globalization.CultureInfo.InvariantCulture);
            var runtime = Path.Combine("/run/user", userId);
            return Directory.Exists(runtime)
                ? Path.Combine(runtime, "otp-harbor-instance")
                : Path.Combine("/tmp", $"otp-harbor-instance-{userId}");
        }
    }

    public InstanceLockAcquireResult Acquire()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_attempted) throw new InvalidOperationException("The instance lock can only be acquired once.");
        _attempted = true;

        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("The instance lock directory is unavailable.");
        var descriptor = Open(directory, CloseOnExec | NonBlockingOpen);
        if (descriptor < 0)
            throw new IOException($"Could not open the instance lock directory (errno {Marshal.GetLastPInvokeError()}).");

        // The shared directory's inode is the lock. Closing the descriptor releases it, including after a crash.
        var handle = new SafeFileHandle((nint)descriptor, ownsHandle: true);
        if (Flock(handle, ExclusiveNonBlockingLock) == 0)
        {
            _handle = handle;
            return InstanceLockAcquireResult.Acquired;
        }

        var error = Marshal.GetLastPInvokeError();
        handle.Dispose();
        if (error == WouldBlock) return InstanceLockAcquireResult.AlreadyRunning;
        throw new IOException($"Could not obtain the instance lock (errno {error}).");
    }

    public void Dispose()
    {
        _disposed = true;
        Interlocked.Exchange(ref _handle, null)?.Dispose();
    }

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc", EntryPoint = "flock", SetLastError = true)]
    private static extern int Flock(SafeFileHandle fd, int operation);
}
