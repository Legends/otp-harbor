namespace TOTP.Avalonia.Android;

internal interface IQrScannerCapturePolicy
{
    bool IsScreenCaptureProtectionRequired { get; }
}
