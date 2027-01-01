using Android.Content;
using Microsoft.Extensions.Logging;
using TOTP.Avalonia.Mobile.Localization;
using TOTP.Avalonia.Mobile.Platform;
using K = TOTP.Localization.CommonStringKeys;
using AndroidResult = Android.App.Result;

namespace TOTP.Avalonia.Android;

internal sealed class AndroidQrScanner(
    AndroidActivityProvider activityProvider,
    MobileStringCatalog strings,
    ILogger<AndroidQrScanner> logger) : IMobileQrScanner
{
    private const int ScanRequestCode = 0x4f54;

    public Task<MobileQrScanResult> ScanAsync(CancellationToken cancellationToken = default) =>
        ScanCoreAsync(imageOnly: false, pairing: false, cancellationToken);

    public Task<MobileQrScanResult> PickImageAsync(CancellationToken cancellationToken = default) =>
        ScanCoreAsync(imageOnly: true, pairing: false, cancellationToken);

    public Task<MobileQrScanResult> ScanPairingAsync(CancellationToken cancellationToken) =>
        ScanCoreAsync(imageOnly: false, pairing: true, cancellationToken);

    private async Task<MobileQrScanResult> ScanCoreAsync(bool imageOnly, bool pairing, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogDebug("Android QR scan requested.");
        var activity = activityProvider.GetCurrent();
        if (activity is null) return MobileQrScanResult.Unavailable;

        var completion = new TaskCompletionSource<(AndroidResult Code, Intent? Data)>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        void OnActivityResult(int requestCode, AndroidResult resultCode, Intent? data)
        {
            if (requestCode == ScanRequestCode)
                completion.TrySetResult((resultCode, data));
        }

        activity.ActivityResultReceived += OnActivityResult;
        using var cancellation = cancellationToken.Register(() =>
            completion.TrySetCanceled(cancellationToken));
        try
        {
            using var intent = new Intent(activity, typeof(LiveQrScannerActivity));
            intent.PutExtra(LiveQrScannerActivity.ImageOnlyExtra, imageOnly);
            if (pairing)
            {
                intent.PutExtra(LiveQrScannerActivity.PairingCopyExtra, new[]
                {
                    strings.Get(K.AppTitle), strings.Get(K.SyncTitle), strings.Get(K.SyncScanPairingTitle),
                    strings.Get(K.SyncScanPairingQr), strings.Get(K.SyncOpenDesktop), strings.Get(K.SyncPairingNetwork),
                    strings.Get(K.SyncPairingUnlock), strings.Get(K.SyncLocalOnly)
                });
            }
            intent.PutExtra(
                LiveQrScannerActivity.InstructionExtra,
                strings.Get(MobileStringKeys.ScanQr));
            intent.PutExtra(
                LiveQrScannerActivity.CancelExtra,
                strings.Get(MobileStringKeys.Cancel));
            intent.PutExtra(
                LiveQrScannerActivity.UploadImageExtra,
                strings.Get(MobileStringKeys.UploadQrImage));
            intent.PutExtra(
                LiveQrScannerActivity.ImageScanFailedExtra,
                strings.Get(MobileStringKeys.QrScanFailed));

            activity.IsInternalQrScannerActive = true;
            activity.StartActivityForResult(intent, ScanRequestCode);
            var scan = await completion.Task;
            logger.LogDebug("Android QR scanner returned. Successful result: {Success}.", scan.Code == AndroidResult.Ok);
            if (scan.Code != AndroidResult.Ok)
            {
                return scan.Data?.GetStringExtra(LiveQrScannerActivity.StatusExtra) switch
                {
                    LiveQrScannerActivity.UnavailableStatus => MobileQrScanResult.Unavailable,
                    LiveQrScannerActivity.FailedStatus => MobileQrScanResult.Failed,
                    _ => MobileQrScanResult.Cancelled
                };
            }

            var payload = scan.Data?.GetStringExtra(LiveQrScannerActivity.PayloadExtra);
            return string.IsNullOrWhiteSpace(payload)
                ? MobileQrScanResult.Failed
                : MobileQrScanResult.Successful(payload);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (pairing) activity.FinishActivity(ScanRequestCode);
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Android QR scanner failed with {ExceptionType}.",
                exception.GetType().Name);
            return MobileQrScanResult.Failed;
        }
        finally
        {
            activity.IsInternalQrScannerActive = false;
            activity.ActivityResultReceived -= OnActivityResult;
        }
    }
}
