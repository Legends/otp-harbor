using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Avalonia.Android;
using System.ComponentModel;
using TOTP.Avalonia.Mobile.Presentation;
using AndroidXSplashScreen = AndroidX.Core.SplashScreen.SplashScreen;

namespace TOTP.Avalonia.Android;
//~OTP-Harbor\scripts> .\Android_Emulator_Move-to-screen-center.ps1

[Activity(
#if OTP_HARBOR_RELEASE_TEST
    Label = "OTP Harbor Release Test",
#else
    Label = "OTP Harbor",
#endif
    Theme = "@style/OtpHarborTheme",
    Icon = "@drawable/app_icon",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTop,
    WindowSoftInputMode = SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation
        | ConfigChanges.ScreenSize
        | ConfigChanges.UiMode
        | ConfigChanges.KeyboardHidden)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault],
    DataScheme = "content", DataMimeType = IconPackMimeType)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault],
    DataScheme = "content", DataHost = "*", DataPathPattern = @".*\\.otphicons",
    DataMimeTypes = ["application/octet-stream", "application/zip", "application/x-zip-compressed"])]
[IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeType = IconPackMimeType)]
public partial class MainActivity : AvaloniaMainActivity
{
    private MobileShellViewModel? _screenCapturePolicy;
    private StartupSplashExitListener? _startupSplashExitListener;
    private AndroidX.Core.SplashScreen.SplashScreenViewProvider? _startupSplash;
    private bool _startupSurfaceReady;

    internal event Action<int, Result, Intent?>? ActivityResultReceived;
    internal event Action? WindowFocusGained;
    internal bool IsInternalQrScannerActive { get; set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        _startupSplashExitListener = new StartupSplashExitListener(this);
        var splashScreen = AndroidXSplashScreen.InstallSplashScreen(this);
        splashScreen.SetOnExitAnimationListener(_startupSplashExitListener);
        base.OnCreate(savedInstanceState);
        ApplyScreenCapturePolicy();
        if (Application is OtpHarborApplication host) host.AttachActivity(this);
        if (savedInstanceState is null) ReceiveIconPack(Intent);
    }

    protected override void OnStart()
    {
        base.OnStart();
        if (Application is OtpHarborApplication host)
            host.NotifyReturnedToForeground();
    }

    protected override void OnStop()
    {
        if (!IsChangingConfigurations &&
            !IsInternalQrScannerActive &&
            Application is OtpHarborApplication host)
            host.NotifyEnteredBackground(IsDeviceUnavailable());
        base.OnStop();
    }

    protected override void OnDestroy()
    {
        if (Application is OtpHarborApplication host) host.DetachActivity(this);
        _startupSplash?.Remove();
        _startupSplash = null;
        _startupSplashExitListener?.Dispose();
        _startupSplashExitListener = null;
        base.OnDestroy();
    }

    internal void ReleaseStartupSplash()
    {
        _startupSurfaceReady = true;
        if (_startupSplash is { } provider)
            RemoveStartupSplash(provider);
    }

    private void RemoveStartupSplash(AndroidX.Core.SplashScreen.SplashScreenViewProvider provider)
    {
        provider.Remove();
        _startupSplash = null;
        // Let the removal reach a rendering opportunity before showing system UI.
        Window?.DecorView?.PostOnAnimation(new Java.Lang.Runnable(() =>
        {
            if (Application is OtpHarborApplication host)
                host.NotifyStartupSplashRemoved(this);
        }));
    }

    internal void AttachScreenCapturePolicy(MobileShellViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        if (ReferenceEquals(_screenCapturePolicy, viewModel))
        {
            ApplyScreenCapturePolicy();
            return;
        }

        DetachScreenCapturePolicy();
        _screenCapturePolicy = viewModel;
        _screenCapturePolicy.PropertyChanged += ScreenCapturePolicyChanged;
        ApplyScreenCapturePolicy();
        ScheduleIconPackReview();
    }

    internal void DetachScreenCapturePolicy()
    {
        if (_screenCapturePolicy is not null)
            _screenCapturePolicy.PropertyChanged -= ScreenCapturePolicyChanged;
        _screenCapturePolicy = null;
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        ActivityResultReceived?.Invoke(requestCode, resultCode, data);
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus) WindowFocusGained?.Invoke();
    }

    private bool IsDeviceUnavailable()
    {
        var keyguard = GetSystemService(Context.KeyguardService) as KeyguardManager;
        var power = GetSystemService(Context.PowerService) as PowerManager;
        return keyguard?.IsDeviceLocked == true || power?.IsInteractive == false;
    }

    private void ScreenCapturePolicyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MobileShellViewModel.IsScreenCaptureProtectionRequired))
            ApplyScreenCapturePolicy();
        ScheduleIconPackReview();
    }

    private void ApplyScreenCapturePolicy()
    {
#if OTP_HARBOR_MARKETING_CAPTURE
        const bool protectionRequired = false;
#else
        var protectionRequired = _screenCapturePolicy?.IsScreenCaptureProtectionRequired != false;
#endif
        RunOnUiThread(() =>
        {
            var window = Window;
            if (window is null) return;
            var flags = protectionRequired
                ? WindowManagerFlags.Secure
                : (WindowManagerFlags)0;
            window.SetFlags(flags, WindowManagerFlags.Secure);
        });
    }

    private sealed class StartupSplashExitListener(MainActivity activity) : Java.Lang.Object,
        AndroidXSplashScreen.IOnExitAnimationListener
    {
        public void OnSplashScreenExit(AndroidX.Core.SplashScreen.SplashScreenViewProvider provider)
        {
            if (activity._startupSurfaceReady)
                activity.RemoveStartupSplash(provider);
            else
                activity._startupSplash = provider;
        }
    }
}
