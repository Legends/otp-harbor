using System.Buffers.Binary;
using System.Diagnostics;
using OpenCvSharp;

namespace TOTP.Camera.OpenCv;

public sealed class FlatpakCameraSessionFactory : ICameraSessionFactory
{
    private const string HelperPath = "/app/libexec/otp-harbor-camera";

    public CameraSessionOpenResult OpenDefault() => OpenDefault(CancellationToken.None);

    public CameraSessionOpenResult OpenDefault(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(HelperPath))
            return CameraSessionOpenResult.Failed(CameraOpenFailure.NativeRuntimeUnavailable);

        Process? process = null;
        try
        {
            process = Process.Start(new ProcessStartInfo(HelperPath)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true
            });
            if (process is null)
                return CameraSessionOpenResult.Failed(CameraOpenFailure.Unexpected);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(80));
            using var interrupted = timeout.Token.Register(() => Terminate(process));
            var output = process.StandardOutput.BaseStream;
            var status = new byte[1];
            output.ReadExactlyAsync(status, timeout.Token).AsTask().GetAwaiter().GetResult();
            timeout.Token.ThrowIfCancellationRequested();
            if (status[0] != 0)
                return CameraSessionOpenResult.Failed(status[0] switch
                {
                    1 => CameraOpenFailure.PermissionDenied,
                    2 => CameraOpenFailure.NoCamera,
                    3 => CameraOpenFailure.NativeRuntimeUnavailable,
                    _ => CameraOpenFailure.Unexpected
                });

            var session = new PortalSession(process, output, cancellationToken);
            process = null;
            return CameraSessionOpenResult.Success(session);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return CameraSessionOpenResult.Failed(CameraOpenFailure.Unexpected);
        }
        catch (IOException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
            or System.ComponentModel.Win32Exception or DllNotFoundException or BadImageFormatException
            or TypeInitializationException)
        {
            return CameraSessionOpenResult.Failed(CameraOpenFailure.NativeRuntimeUnavailable);
        }
        finally
        {
            if (process is not null)
            {
                Terminate(process);
                process.Dispose();
            }
        }
    }

    private static void Terminate(Process? process)
    {
        try
        {
            if (process is { HasExited: false })
                process.Kill();
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // The helper may have exited before Kill reached it.
        }
    }

    private sealed class PortalSession(Process process, Stream output, CancellationToken cancellationToken) : ICameraSession
    {
        private readonly QRCodeDetector _detector = new();
        private readonly byte[] _header = new byte[4];
        private bool _ended;

        public bool TryRead(bool decodeQr, out CameraFrame frame)
        {
            frame = default;
            if (_ended)
                return false;

            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(2));
                using var interrupted = timeout.Token.Register(() => Terminate(process));
                output.ReadExactlyAsync(_header, timeout.Token).AsTask().GetAwaiter().GetResult();
                var length = BinaryPrimitives.ReadUInt32LittleEndian(_header);
                if (length is 0 or > 4 * 1024 * 1024)
                {
                    _ended = true;
                    return false;
                }

                var bytes = new byte[length];
                output.ReadExactlyAsync(bytes, timeout.Token).AsTask().GetAwaiter().GetResult();
                timeout.Token.ThrowIfCancellationRequested();
                using var image = decodeQr ? Cv2.ImDecode(bytes, ImreadModes.Color) : null;
                frame = OpenCvCameraSession.CreateFrame(bytes, image, decodeQr ? _detector : null);
                return true;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _ended = true;
                return false;
            }
            catch (IOException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _ended = true;
                return false;
            }
        }

        public void Dispose()
        {
            _detector.Dispose();
            Terminate(process);
            process.Dispose();
        }
    }
}
