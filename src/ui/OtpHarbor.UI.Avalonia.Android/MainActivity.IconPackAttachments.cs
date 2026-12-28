using Android.Content;
using Android.Content.PM;
using Android.Provider;
using Avalonia.Threading;
using TOTP.Avalonia.Mobile.Platform;
using AndroidUri = Android.Net.Uri;

namespace TOTP.Avalonia.Android;

public partial class MainActivity
{
    internal const string IconPackMimeType = "application/vnd.otpharbor.icon-pack";

    private AndroidUri? _pendingIconPack;
    private bool _canReviewAttachments;
    private bool _iconPackReviewScheduled;

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        ReceiveIconPack(intent);
    }

    protected override void OnResume()
    {
        base.OnResume();
        _canReviewAttachments = true;
        ScheduleIconPackReview();
    }

    protected override void OnPause()
    {
        _canReviewAttachments = false;
        base.OnPause();
    }

    private void ReceiveIconPack(Intent? intent)
    {
        if (intent?.Type is not (IconPackMimeType or "application/octet-stream"
            or "application/zip" or "application/x-zip-compressed")) return;

        var uri = intent.Action switch
        {
            Intent.ActionView => intent.Data,
            Intent.ActionSend => GetSharedUri(intent),
            _ => null
        };
        if (uri?.Scheme != ContentResolver.SchemeContent || string.IsNullOrEmpty(uri.Authority)
            || uri.Authority == PackageName + ".fileprovider") return;

        // Require an explicit URI grant even when the process has other access to the provider.
        if (CheckUriPermission(uri, global::Android.OS.Process.MyPid(), global::Android.OS.Process.MyUid(),
                ActivityFlags.GrantReadUriPermission) != Permission.Granted) return;

        _pendingIconPack = uri;
        ScheduleIconPackReview();
    }

    private static AndroidUri? GetSharedUri(Intent intent)
    {
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(33))
                return intent.GetParcelableExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(AndroidUri))) as AndroidUri;
#pragma warning disable CS0618 // The typed overload requires API 33.
            return intent.GetParcelableExtra(Intent.ExtraStream) as AndroidUri;
#pragma warning restore CS0618
        }
        catch (global::Android.OS.BadParcelableException)
        {
            return null;
        }
    }

    private void ScheduleIconPackReview()
    {
        if (_iconPackReviewScheduled || !_canReviewAttachments || _pendingIconPack is null
            || _screenCapturePolicy?.CanReviewBrandIconAttachment != true) return;

        _iconPackReviewScheduled = true;
        Dispatcher.UIThread.Post(async () =>
        {
            _iconPackReviewScheduled = false;
            if (!_canReviewAttachments || _pendingIconPack is not { } uri
                || _screenCapturePolicy is not { CanReviewBrandIconAttachment: true } viewModel) return;

            _pendingIconPack = null;
            await viewModel.ReviewBrandIconAttachmentAsync(token => Task.Run(() => OpenIconPack(uri), token));
        });
    }

    private MobileReadableDocument? OpenIconPack(AndroidUri uri)
    {
        var resolver = ContentResolver;
        if (resolver is null) return null;
        using var cursor = resolver.Query(uri, [IOpenableColumns.DisplayName], null, null, null);
        var name = cursor?.MoveToFirst() == true ? cursor.GetString(0) : null;
        if (string.IsNullOrWhiteSpace(name)
            || !string.Equals(Path.GetExtension(name), ".otphicons", StringComparison.OrdinalIgnoreCase)) return null;

        var stream = resolver.OpenInputStream(uri);
        return stream is null ? null : new MobileReadableDocument(stream, name);
    }
}
