using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TOTP.Infrastructure.Logging;
using TOTP.Infrastructure.Sync;
using AndroidLog = Android.Util.Log;

namespace TOTP.Avalonia.Android;

internal sealed class AndroidDeviceSyncLogProvider : ILoggerProvider, ILogger
{
    private const string Tag = "OtpHarborSync";

    public ILogger CreateLogger(string categoryName) =>
        categoryName == typeof(DeviceSyncService).FullName || categoryName == typeof(AndroidSyncIdentity).FullName
            ? this
            : NullLogger.Instance;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Information and < LogLevel.None;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel) || (eventId != DeviceSyncLogEvents.Progress && eventId != DeviceSyncLogEvents.Outcome
            && eventId != DeviceSyncLogEvents.AndroidTransport && eventId != DeviceSyncLogEvents.AndroidQrScan))
            return;

        var message = SensitiveTextRedactor.Sanitize(formatter(state, null));
        if (logLevel >= LogLevel.Warning) AndroidLog.Warn(Tag, message);
        else AndroidLog.Info(Tag, message);
    }

    public void Dispose() { }
}
