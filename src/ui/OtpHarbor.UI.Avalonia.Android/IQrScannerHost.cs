namespace TOTP.Avalonia.Android;

internal interface IQrScannerHost
{
    bool IsScreenCaptureProtectionRequired { get; }
    void NotifyEnteredBackground();
}
