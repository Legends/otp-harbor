using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.Activity;
using AndroidX.Camera.Core;
using AndroidX.Camera.Lifecycle;
using AndroidX.Camera.View;
using AndroidX.Core.Content;
using AndroidX.Core.View;
using Java.Util.Concurrent;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;
using AndroidResult = Android.App.Result;

namespace TOTP.Avalonia.Android;

[Activity(
    Label = "OTP Harbor",
    Theme = "@style/OtpHarborTheme",
    Exported = false,
    ScreenOrientation = ScreenOrientation.Portrait)]
public sealed class LiveQrScannerActivity : ComponentActivity
{
    internal const string PayloadExtra = "otp-harbor.qr.payload";
    internal const string StatusExtra = "otp-harbor.qr.status";
    internal const string InstructionExtra = "otp-harbor.qr.instruction";
    internal const string CancelExtra = "otp-harbor.qr.cancel";
    internal const string UploadImageExtra = "otp-harbor.qr.upload-image";
    internal const string ImageScanFailedExtra = "otp-harbor.qr.image-scan-failed";
    internal const string ImageOnlyExtra = "otp-harbor.qr.image-only";
    internal const string PairingCopyExtra = "otp-harbor.qr.pairing-copy";
    internal const string PairingPaletteExtra = "otp-harbor.qr.pairing-palette";
    internal const string PairingLightBarsExtra = "otp-harbor.qr.pairing-light-bars";
    internal const string UnavailableStatus = "unavailable";
    internal const string FailedStatus = "failed";

    private const int CameraPermissionRequestCode = 0x4351;
    private const int ImagePickerRequestCode = 0x4352;
    private const string PickingImageState = "otp-harbor.qr.picking-image";
    private const int MaximumEncodedImageBytes = 16 * 1024 * 1024;
    private const int MaximumDecodedImageDimension = 2048;
    private PreviewView? _preview;
    private ProcessCameraProvider? _cameraProvider;
    private IExecutorService? _analysisExecutor;
    private QrAnalyzer? _analyzer;
    private int _completed;
    private int _imageDecodeInProgress;
    private bool _pairing;
    private bool _pickingImage;
    private bool IsImageOnly => Intent?.GetBooleanExtra(ImageOnlyExtra, false) == true;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        _pickingImage = savedInstanceState?.GetBoolean(PickingImageState) == true;
        ApplyScreenCapturePolicy();
        if (IsImageOnly)
        {
            if (savedInstanceState is null) OpenImagePicker();
            return;
        }
        if (Intent?.GetStringArrayExtra(PairingCopyExtra) is
            [var appTitle, var syncTitle, var title, var instruction, var openSync, var sameNetwork, var keepUnlocked, var localOnly]
            && Intent?.GetIntArrayExtra(PairingPaletteExtra) is [var surface, var tint, var primary, var secondary, var accent])
        {
            _pairing = true;
            BuildPairingContent(appTitle, syncTitle, title, instruction, [openSync, sameNetwork, keepUnlocked], localOnly,
                new(surface), new(tint), new(primary), new(secondary), new(accent));
        }
        else
            BuildContent();

        if (ContextCompat.CheckSelfPermission(this, Manifest.Permission.Camera) == Permission.Granted)
            StartCamera();
        else
            RequestPermissions([Manifest.Permission.Camera], CameraPermissionRequestCode);
    }

    private void ApplyScreenCapturePolicy()
    {
        var protectionRequired = Application is not IQrScannerHost host
            || host.IsScreenCaptureProtectionRequired;
        var flags = protectionRequired
            ? WindowManagerFlags.Secure
            : (WindowManagerFlags)0;
        Window?.SetFlags(flags, WindowManagerFlags.Secure);
    }

    public override void OnRequestPermissionsResult(
        int requestCode,
        string[] permissions,
        Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode != CameraPermissionRequestCode) return;

        if (grantResults.Length > 0 && grantResults[0] == Permission.Granted)
            StartCamera();
        else
            Complete(null, UnavailableStatus);
    }

    public override void OnBackPressed() => Complete(null, null);

    protected override void OnSaveInstanceState(Bundle outState)
    {
        base.OnSaveInstanceState(outState);
        outState.PutBoolean(PickingImageState, _pickingImage);
    }

    protected override void OnActivityResult(int requestCode, AndroidResult resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != ImagePickerRequestCode) return;
        _pickingImage = false;
        if (resultCode != AndroidResult.Ok || data?.Data is not { } imageUri)
        {
            if (IsImageOnly) Complete(null, resultCode == AndroidResult.Ok ? FailedStatus : null);
            return;
        }

        if (Interlocked.CompareExchange(ref _imageDecodeInProgress, 1, 0) == 0)
            _ = DecodeSelectedImageAsync(imageUri);
    }

    protected override void OnStop()
    {
        if (_pairing && !_pickingImage && !IsChangingConfigurations && Volatile.Read(ref _completed) == 0)
        {
            if (Application is IQrScannerHost host) host.NotifyEnteredBackground();
            Complete(null, null);
        }
        base.OnStop();
    }

    protected override void OnDestroy()
    {
        StopCamera();
        base.OnDestroy();
    }

    private void BuildContent()
    {
        var root = new FrameLayout(this)
        {
            LayoutParameters = new ViewGroup.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.MatchParent)
        };

        AddLivePreview(root, embedded: false);

        var instruction = new TextView(this)
        {
            Text = Intent?.GetStringExtra(InstructionExtra) ?? string.Empty,
            TextSize = 17,
            Gravity = GravityFlags.Center
        };
        instruction.SetTextColor(Color.White);
        instruction.SetPadding(Dp(20), Dp(12), Dp(20), Dp(12));
        instruction.Background = CreateRoundedBackground(Color.Argb(190, 7, 24, 49), 16);
        var instructionLayout = new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent,
            GravityFlags.Top | GravityFlags.CenterHorizontal)
        {
            LeftMargin = Dp(24),
            RightMargin = Dp(24),
            TopMargin = Dp(40)
        };
        root.AddView(instruction, instructionLayout);

        var uploadImage = new TextView(this)
        {
            Text = Intent?.GetStringExtra(UploadImageExtra) ?? string.Empty,
            TextSize = 16,
            Gravity = GravityFlags.Center,
            ContentDescription = Intent?.GetStringExtra(UploadImageExtra) ?? string.Empty
        };
        uploadImage.SetTextColor(Color.White);
        uploadImage.SetPadding(Dp(18), Dp(14), Dp(18), Dp(14));
        uploadImage.Background = CreateRoundedBackground(Color.Argb(220, 7, 24, 49), 16);
        uploadImage.Click += (_, _) => OpenImagePicker();
        var uploadLayout = new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent,
            GravityFlags.Bottom | GravityFlags.CenterHorizontal)
        {
            LeftMargin = Dp(24),
            RightMargin = Dp(24),
            BottomMargin = Dp(108)
        };
        root.AddView(uploadImage, uploadLayout);

        var close = new TextView(this)
        {
            Text = "×",
            TextSize = 34,
            Gravity = GravityFlags.Center,
            ContentDescription = Intent?.GetStringExtra(CancelExtra) ?? string.Empty
        };
        close.SetTextColor(Color.White);
        close.Background = CreateRoundedBackground(Color.Argb(190, 7, 24, 49), 28);
        close.Click += (_, _) => Complete(null, null);
        var closeLayout = new FrameLayout.LayoutParams(Dp(56), Dp(56), GravityFlags.Bottom | GravityFlags.CenterHorizontal)
        {
            BottomMargin = Dp(36)
        };
        root.AddView(close, closeLayout);

        SetContentView(root);
    }

    private void BuildPairingContent(string appTitle, string syncTitle, string title, string instruction, string[] steps,
        string localOnly, Color surface, Color tint, Color foreground, Color secondary, Color accent)
    {
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.SetBackgroundColor(surface);

        var header = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        header.SetGravity(GravityFlags.CenterVertical);
        header.SetPadding(Dp(16), Dp(8), Dp(16), Dp(8));
        header.SetBackgroundColor(tint);
        var icon = new ImageView(this) { ImportantForAccessibility = ImportantForAccessibility.No };
        if (ApplicationInfo is { Icon: > 0 } applicationInfo)
        {
            icon.SetImageResource(applicationInfo.Icon);
            header.AddView(icon, new LinearLayout.LayoutParams(Dp(34), Dp(34)) { RightMargin = Dp(10) });
        }
        header.AddView(PairingText(appTitle, 20, foreground, bold: true));
        root.AddView(header);

        var scroll = new ScrollView(this) { FillViewport = true };
        root.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
        var body = new LinearLayout(this) { Orientation = Orientation.Vertical };
        body.SetPadding(Dp(16), 0, Dp(16), Dp(12));
        scroll.AddView(body);
        AddRow(body, PairingText(syncTitle, 20, foreground, bold: true), 10);
        var badge = new PairingDevicesView(this, accent)
        {
            ImportantForAccessibility = ImportantForAccessibility.No,
            Background = CreateRoundedBackground(tint, 24)
        };
        body.AddView(badge, new LinearLayout.LayoutParams(Dp(132), Dp(51))
        {
            Gravity = GravityFlags.CenterHorizontal,
            TopMargin = Dp(10)
        });
        AddRow(body, PairingText(title, 23, foreground, bold: true, center: true), 8);
        AddRow(body, PairingText(instruction, 15, secondary, center: true), 4);

        var frame = new FrameLayout(this)
        {
            Background = CreateRoundedBackground(Color.Black, 14),
            ClipToOutline = true
        };
        AddLivePreview(frame, embedded: true);
        var height = Resources?.Configuration?.ScreenHeightDp ?? 640;
        AddRow(body, frame, 12, Dp(Math.Clamp(height / 3, 170, 300)));

        var guide = new LinearLayout(this) { Orientation = Orientation.Vertical, Background = CreateRoundedBackground(tint, 12) };
        guide.SetPadding(Dp(10), Dp(6), Dp(10), Dp(8));
        for (var index = 0; index < steps.Length; index++)
        {
            var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            row.SetGravity(GravityFlags.CenterVertical);
            var number = PairingText((index + 1).ToString(System.Globalization.CultureInfo.CurrentCulture), 14, accent,
                bold: true, center: true);
            number.ImportantForAccessibility = ImportantForAccessibility.No;
            number.Background = CreateRoundedBackground(surface, 12);
            row.AddView(number, new LinearLayout.LayoutParams(Dp(24), Dp(24)) { RightMargin = Dp(8) });
            row.AddView(PairingText(steps[index], 14, foreground), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
            AddRow(guide, row, 5);
        }
        AddRow(body, guide, 10);
        AddRow(body, PairingText(localOnly, 13, secondary, center: true), 10);
        AddRow(body, PairingButton(UploadImageExtra, OpenImagePicker), 10);

        var cancelLayout = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            LeftMargin = Dp(16),
            RightMargin = Dp(16),
            BottomMargin = Dp(12)
        };
        root.AddView(PairingButton(CancelExtra, () => Complete(null, null)), cancelLayout);
        ViewCompat.SetOnApplyWindowInsetsListener(root, new PairingInsetsListener());
        SetContentView(root);
        ViewCompat.RequestApplyInsets(root);
        if (Window is { } window && WindowCompat.GetInsetsController(window, root) is { } systemBars)
        {
            var darkSystemIcons = Intent?.GetBooleanExtra(PairingLightBarsExtra, true) ?? true;
            systemBars.AppearanceLightStatusBars = darkSystemIcons;
            systemBars.AppearanceLightNavigationBars = darkSystemIcons;
        }

        Button PairingButton(string textExtra, Action action)
        {
            var button = new Button(this)
            {
                Text = Intent?.GetStringExtra(textExtra),
                Gravity = GravityFlags.Center,
                TextSize = 16
            };
            button.SetAllCaps(false);
            button.SetMinHeight(Dp(48));
            button.SetTextColor(accent);
            var outline = CreateRoundedBackground(surface, 12);
            outline.SetStroke(Dp(1), accent);
            button.Background = new RippleDrawable(global::Android.Content.Res.ColorStateList.ValueOf(tint), outline, null);
            button.Click += (_, _) => action();
            return button;
        }
    }

    private void AddLivePreview(FrameLayout frame, bool embedded)
    {
        _preview = new PreviewView(this);
        _preview.SetImplementationMode(embedded ? PreviewView.ImplementationMode.Compatible : PreviewView.ImplementationMode.Performance);
        _preview.SetScaleType(PreviewView.ScaleType.FillCenter);
        frame.AddView(_preview, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        frame.AddView(new ScannerOverlayView(this, embedded ? Color.White : Color.Rgb(126, 117, 240)));
    }

    private void AddRow(LinearLayout layout, View view, int topMargin, int height = ViewGroup.LayoutParams.WrapContent) =>
        layout.AddView(view, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, height) { TopMargin = Dp(topMargin) });

    private TextView PairingText(string text, int size, Color color, bool bold = false, bool center = false)
    {
        var view = new TextView(this) { Text = text, TextSize = size };
        view.SetTextColor(color);
        if (bold) view.Typeface = Typeface.DefaultBold;
        if (center) view.Gravity = GravityFlags.Center;
        return view;
    }

    private sealed class PairingInsetsListener : Java.Lang.Object, IOnApplyWindowInsetsListener
    {
        public WindowInsetsCompat? OnApplyWindowInsets(View? view, WindowInsetsCompat? insets)
        {
            if (view is not null &&
                insets?.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout()) is { } safeArea)
                view.SetPadding(safeArea.Left, safeArea.Top, safeArea.Right, safeArea.Bottom);
            return insets;
        }
    }

    private sealed class PairingDevicesView(Context context, Color color) : View(context)
    {
        private readonly Paint _paint = new(PaintFlags.AntiAlias)
        {
            Color = color, StrokeWidth = 2.4f, StrokeCap = Paint.Cap.Round
        };

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            canvas.Save();
            canvas.Scale(Width / 132f, Height / 51f);
            _paint.SetStyle(Paint.Style.Stroke);
            canvas.DrawRoundRect(16, 13, 61, 38, 2, 2, _paint);
            canvas.DrawLine(12, 39, 65, 39, _paint);
            canvas.DrawRoundRect(95, 8, 118, 43, 4, 4, _paint);
            canvas.DrawLine(103, 13, 110, 13, _paint);
            canvas.DrawLine(69, 21, 86, 21, _paint);
            canvas.DrawLine(82, 17, 86, 21, _paint);
            canvas.DrawLine(86, 21, 82, 25, _paint);
            canvas.DrawLine(86, 30, 69, 30, _paint);
            canvas.DrawLine(73, 26, 69, 30, _paint);
            canvas.DrawLine(69, 30, 73, 34, _paint);
            canvas.Restore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _paint.Dispose();
            base.Dispose(disposing);
        }
    }

    private void OpenImagePicker()
    {
        try
        {
            using var intent = new Intent(Intent.ActionOpenDocument);
            intent.AddCategory(Intent.CategoryOpenable);
            intent.SetType("image/*");
            _pickingImage = true;
            StartActivityForResult(intent, ImagePickerRequestCode);
        }
        catch
        {
            _pickingImage = false;
            ShowImageScanFailure();
        }
    }

    private async Task DecodeSelectedImageAsync(global::Android.Net.Uri imageUri)
    {
        try
        {
            var payload = await Task.Run(() => DecodeSelectedImage(imageUri)).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(payload))
            {
                RunOnUiThread(() => Complete(payload, null));
                return;
            }

            RunOnUiThread(ShowImageScanFailure);
        }
        catch
        {
            RunOnUiThread(ShowImageScanFailure);
        }
        finally
        {
            Interlocked.Exchange(ref _imageDecodeInProgress, 0);
        }
    }

    private string? DecodeSelectedImage(global::Android.Net.Uri imageUri)
    {
        var encoded = ReadSelectedImage(imageUri);
        if (encoded is null) return null;

        int[] pixels = [];
        byte[] luminance = [];
        try
        {
            using var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
            BitmapFactory.DecodeByteArray(encoded, 0, encoded.Length, bounds);
            if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0) return null;

            var sampleSize = 1;
            while (bounds.OutWidth / sampleSize > MaximumDecodedImageDimension
                   || bounds.OutHeight / sampleSize > MaximumDecodedImageDimension)
            {
                sampleSize *= 2;
            }

            using var options = new BitmapFactory.Options
            {
                InPreferredConfig = Bitmap.Config.Argb8888,
                InSampleSize = sampleSize
            };
            using var bitmap = BitmapFactory.DecodeByteArray(encoded, 0, encoded.Length, options);
            if (bitmap is null || bitmap.Width <= 0 || bitmap.Height <= 0) return null;

            pixels = new int[checked(bitmap.Width * bitmap.Height)];
            luminance = new byte[pixels.Length];
            bitmap.GetPixels(pixels, 0, bitmap.Width, 0, 0, bitmap.Width, bitmap.Height);
            for (var index = 0; index < pixels.Length; index++)
            {
                var pixel = pixels[index];
                var red = (pixel >> 16) & 0xff;
                var green = (pixel >> 8) & 0xff;
                var blue = pixel & 0xff;
                luminance[index] = (byte)((306 * red + 601 * green + 117 * blue) >> 10);
            }

            var source = new RGBLuminanceSource(
                luminance,
                bitmap.Width,
                bitmap.Height,
                RGBLuminanceSource.BitmapFormat.Gray8);
            return DecodeQr(source) ?? DecodeQr(source.invert());
        }
        finally
        {
            Array.Clear(encoded);
            Array.Clear(pixels);
            Array.Clear(luminance);
        }
    }

    private byte[]? ReadSelectedImage(global::Android.Net.Uri imageUri)
    {
        using var source = ContentResolver?.OpenInputStream(imageUri);
        if (source is null) return null;

        using var destination = new MemoryStream();
        var buffer = new byte[81920];
        try
        {
            while (true)
            {
                var read = source.Read(buffer, 0, buffer.Length);
                if (read == 0) break;
                if (destination.Length + read > MaximumEncodedImageBytes) return null;
                destination.Write(buffer, 0, read);
            }

            return destination.Length == 0 ? null : destination.ToArray();
        }
        finally
        {
            Array.Clear(buffer);
        }
    }

    private void ShowImageScanFailure()
    {
        if (IsFinishing) return;
        if (IsImageOnly)
        {
            Complete(null, FailedStatus);
            return;
        }
        Toast.MakeText(
            this,
            Intent?.GetStringExtra(ImageScanFailedExtra) ?? string.Empty,
            ToastLength.Long)?.Show();
    }

    private static string? DecodeQr(LuminanceSource source)
    {
        var reader = new QRCodeReader();
        try
        {
            return reader.decode(
                new BinaryBitmap(new HybridBinarizer(source)),
                new Dictionary<DecodeHintType, object>
                {
                    [DecodeHintType.POSSIBLE_FORMATS] = new[] { BarcodeFormat.QR_CODE },
                    [DecodeHintType.CHARACTER_SET] = "UTF-8",
                    [DecodeHintType.TRY_HARDER] = true
                })?.Text;
        }
        catch (ReaderException)
        {
            return null;
        }
        finally
        {
            reader.reset();
        }
    }

    private void StartCamera()
    {
        if (_preview is null || IsFinishing) return;

        var providerFuture = ProcessCameraProvider.GetInstance(this);
        providerFuture.AddListener(
            new ActionRunnable(() =>
            {
                try
                {
                    _cameraProvider = (ProcessCameraProvider?)providerFuture.Get();
                    BindCamera();
                }
                catch
                {
                    Complete(null, FailedStatus);
                }
            }),
            ContextCompat.GetMainExecutor(this));
    }

    private void BindCamera()
    {
        if (_cameraProvider is null || _preview is null || IsFinishing) return;

        var previewUseCase = new Preview.Builder().Build();
        previewUseCase!.SetSurfaceProvider(
            ContextCompat.GetMainExecutor(this),
            _preview.SurfaceProvider);

        var analysisBuilder = new ImageAnalysis.Builder();
        analysisBuilder.SetBackpressureStrategy(ImageAnalysis.StrategyKeepOnlyLatest);
        var analysis = analysisBuilder.Build()!;
        _analysisExecutor = Executors.NewSingleThreadExecutor();
        _analyzer = new QrAnalyzer(payload => RunOnUiThread(() => Complete(payload, null)));
        analysis!.SetAnalyzer(_analysisExecutor, _analyzer);

        _cameraProvider.UnbindAll();
        _cameraProvider.BindToLifecycle(
            this,
            CameraSelector.DefaultBackCamera!,
            previewUseCase,
            analysis);
    }

    private void Complete(string? payload, string? status)
    {
        if (Interlocked.Exchange(ref _completed, 1) != 0) return;

        StopCamera();
        using var result = new Intent();
        if (!string.IsNullOrWhiteSpace(payload))
        {
            result.PutExtra(PayloadExtra, payload);
            SetResult(AndroidResult.Ok, result);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(status)) result.PutExtra(StatusExtra, status);
            SetResult(AndroidResult.Canceled, result);
        }

        Finish();
    }

    private void StopCamera()
    {
        _analyzer?.Stop();
        _cameraProvider?.UnbindAll();
        _analysisExecutor?.ShutdownNow();
        _analyzer?.Dispose();
        _analyzer = null;
        _analysisExecutor?.Dispose();
        _analysisExecutor = null;
        _cameraProvider?.Dispose();
        _cameraProvider = null;
    }

    private GradientDrawable CreateRoundedBackground(Color color, int radiusDp)
    {
        var background = new GradientDrawable();
        background.SetColor(color);
        background.SetCornerRadius(Dp(radiusDp));
        return background;
    }

    private int Dp(int value) => (int)Math.Round(value * Resources!.DisplayMetrics!.Density);

    private sealed class ActionRunnable(Action action) : Java.Lang.Object, Java.Lang.IRunnable
    {
        public void Run() => action();
    }

    private sealed class QrAnalyzer(Action<string> decoded) : Java.Lang.Object, ImageAnalysis.IAnalyzer
    {
        private static readonly IDictionary<DecodeHintType, object> Hints =
            new Dictionary<DecodeHintType, object>
            {
                [DecodeHintType.POSSIBLE_FORMATS] = new[] { BarcodeFormat.QR_CODE },
                [DecodeHintType.CHARACTER_SET] = "UTF-8"
            };

        private int _stopped;
        private long _nextAnalysisAt;
        private byte[] _raw = [];
        private byte[] _luminance = [];

        public global::Android.Util.Size? DefaultTargetResolution => null;
        public int TargetCoordinateSystem => 0;

        public void Analyze(IImageProxy? image)
        {
            if (image is null) return;
            try
            {
                if (Volatile.Read(ref _stopped) != 0) return;
                var now = System.Environment.TickCount64;
                if (now < _nextAnalysisAt) return;
                _nextAnalysisAt = now + 100;

                var text = Decode(image);
                if (!string.IsNullOrWhiteSpace(text) &&
                    Interlocked.Exchange(ref _stopped, 1) == 0)
                    decoded(text);
            }
            catch
            {
                // A malformed or transient camera frame must not stop live scanning.
            }
            finally
            {
                image.Close();
            }
        }

        public void UpdateTransform(Matrix? matrix)
        {
        }

        public void Stop() => Interlocked.Exchange(ref _stopped, 1);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Array.Clear(_raw);
                Array.Clear(_luminance);
            }

            base.Dispose(disposing);
        }

        private string? Decode(IImageProxy image)
        {
            var planes = image.GetPlanes();
            if (planes is null || planes.Length == 0) return null;

            var width = image.Width;
            var height = image.Height;
            if (width <= 0 || height <= 0) return null;

            var plane = planes[0];
            var buffer = plane.Buffer;
            if (buffer is null) return null;
            buffer.Rewind();
            var rawLength = buffer.Remaining();
            if (_raw.Length < rawLength) _raw = new byte[rawLength];
            buffer.Get(_raw, 0, rawLength);

            var luminanceLength = checked(width * height);
            if (_luminance.Length < luminanceLength)
                _luminance = new byte[luminanceLength];
            CompactLuminance(
                _raw,
                _luminance,
                width,
                height,
                plane.RowStride,
                plane.PixelStride);
            var source = new PlanarYUVLuminanceSource(
                _luminance,
                width,
                height,
                0,
                0,
                width,
                height,
                false);
            return TryDecode(source) ?? TryDecode(source.invert());
        }

        private static void CompactLuminance(
            byte[] source,
            byte[] destination,
            int width,
            int height,
            int rowStride,
            int pixelStride)
        {
            if (rowStride == width && pixelStride == 1)
            {
                System.Buffer.BlockCopy(source, 0, destination, 0, checked(width * height));
                return;
            }

            for (var row = 0; row < height; row++)
            {
                var rowStart = row * rowStride;
                var targetStart = row * width;
                for (var column = 0; column < width; column++)
                    destination[targetStart + column] = source[rowStart + (column * pixelStride)];
            }
        }

        private static string? TryDecode(LuminanceSource source)
        {
            var reader = new QRCodeReader();
            try
            {
                return reader.decode(
                    new BinaryBitmap(new HybridBinarizer(source)),
                    Hints)?.Text;
            }
            catch (ReaderException)
            {
                return null;
            }
            finally
            {
                reader.reset();
            }
        }
    }

    private sealed class ScannerOverlayView : View
    {
        private readonly Paint _shade = new() { Color = Color.Argb(105, 0, 0, 0) };
        private readonly Paint _frame = new()
        {
            StrokeWidth = 7,
            StrokeCap = Paint.Cap.Round,
            AntiAlias = true
        };

        public ScannerOverlayView(Context context, Color color) : base(context)
        {
            _frame.Color = color;
            ImportantForAccessibility = ImportantForAccessibility.No;
            SetLayerType(LayerType.Software, null);
        }

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            var size = Math.Min(Width, Height) * 0.7f;
            var left = (Width - size) / 2f;
            var top = (Height - size) / 2f;
            var right = left + size;
            var bottom = top + size;

            canvas.DrawRect(0, 0, Width, top, _shade);
            canvas.DrawRect(0, bottom, Width, Height, _shade);
            canvas.DrawRect(0, top, left, bottom, _shade);
            canvas.DrawRect(right, top, Width, bottom, _shade);

            var corner = size * 0.16f;
            canvas.DrawLine(left, top, left + corner, top, _frame);
            canvas.DrawLine(left, top, left, top + corner, _frame);
            canvas.DrawLine(right, top, right - corner, top, _frame);
            canvas.DrawLine(right, top, right, top + corner, _frame);
            canvas.DrawLine(left, bottom, left + corner, bottom, _frame);
            canvas.DrawLine(left, bottom, left, bottom - corner, _frame);
            canvas.DrawLine(right, bottom, right - corner, bottom, _frame);
            canvas.DrawLine(right, bottom, right, bottom - corner, _frame);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _shade.Dispose();
                _frame.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
