using System.Text;
using Serilog.Sinks.File;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Infrastructure.Logging;

internal sealed class SessionLogFile : FileLifecycleHooks, ISessionLogReader, IDisposable
{
    internal const int PreviewByteLimit = 64 * 1024;
    private readonly object _gate = new();
    private FileStream? _reader;
    private string? _fileName;
    private long _sessionStart;

    public override Stream OnFileOpened(string path, Stream underlyingStream, Encoding encoding)
    {
        lock (_gate)
        {
            _reader?.Dispose();
            _reader = null;
            _fileName = Path.GetFileName(path);
            try
            {
                _sessionStart = underlyingStream.Position;
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
                    _reader = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Preview access is optional and must never prevent the file sink from writing.
            }
        }

        return underlyingStream;
    }

    public Task<SessionLogSnapshot> ReadLatestAsync() => Task.Run(ReadLatest);

    private SessionLogSnapshot ReadLatest()
    {
        lock (_gate)
        {
            if (_reader is null)
                return new(_fileName, ReadFailed: _fileName is not null);

            try
            {
                var end = _reader.Length;
                if (end < _sessionStart)
                    return new(_fileName, ReadFailed: true);

                var start = Math.Max(_sessionStart, end - PreviewByteLimit);
                var truncated = start > _sessionStart;
                var buffer = new byte[(int)(end - start)];
                _reader.Position = start;
                _reader.ReadExactly(buffer);

                // A concurrent write may end mid-line. Start on a line boundary
                // when the preview begins partway through the session.
                var first = truncated ? Array.IndexOf(buffer, (byte)'\n') + 1 : 0;
                var last = Array.LastIndexOf(buffer, (byte)'\n');
                var text = last >= first
                    ? SensitiveTextRedactor.Sanitize(Encoding.UTF8.GetString(buffer, first, last + 1 - first)).TrimEnd('\r', '\n')
                    : string.Empty;
                return new(_fileName, text, truncated);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return new(_fileName, ReadFailed: true);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _reader?.Dispose();
            _reader = null;
            _fileName = null;
        }
    }
}
