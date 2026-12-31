using System.Net.Http;
using System.Text.Json;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using TOTP.Avalonia.Android;

namespace OtpHarbor.SyncPoc;

[Activity(Label = "OTP Harbor Sync POC", MainLauncher = true, Exported = true, Theme = "@style/OtpHarborTheme")]
public sealed class PairingActivity : Activity
{
    private const int ScanRequest = 0x6450;
    private PairingOffer? _offer;
    private PinnedSyncClient? _client;
    private PairingReceipt? _receipt;
    private CancellationTokenSource? _operation;
    private TextView _status = null!;
    private Button _scan = null!;
    private Button _image = null!;
    private Button _pair = null!;
    private Button _exchange = null!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Window?.SetFlags(WindowManagerFlags.Secure, WindowManagerFlags.Secure);

        var dp = Resources?.DisplayMetrics?.Density ?? 1;
        var content = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var padding = (int)(18 * dp);
        content.SetPadding(padding, padding, padding, padding);
        content.AddView(new TextView(this) { Text = "OTP Harbor Sync POC", TextSize = 24 });
        _status = new TextView(this) { Text = "Scan the desktop test pairing QR code.", TextSize = 16 };
        _status.SetPadding(0, padding, 0, padding);
        content.AddView(_status);
        _scan = AddButton("Scan pairing QR code", () => OpenScanner(false));
        _image = AddButton("Open pairing QR image", () => OpenScanner(true));
        _pair = AddButton("Request pairing", async () => await PairAsync());
        _exchange = AddButton("Exchange synthetic records", async () => await ExchangeAsync());
        UpdateActions();
        var scroll = new ScrollView(this);
        scroll.AddView(content);
        SetContentView(scroll);

        Button AddButton(string label, Action click)
        {
            var button = new Button(this) { Text = label };
            button.Click += (_, _) => click();
            content.AddView(button);
            return button;
        }
    }

    private void OpenScanner(bool imageOnly)
    {
        try
        {
            _offer = null;
            _receipt = null;
            _client?.Dispose();
            _client = null;
            UpdateActions();
            using var intent = new Intent(this, typeof(LiveQrScannerActivity));
            intent.PutExtra(LiveQrScannerActivity.ImageOnlyExtra, imageOnly);
            intent.PutExtra(LiveQrScannerActivity.InstructionExtra, "Scan the desktop test pairing QR code.");
            intent.PutExtra(LiveQrScannerActivity.CancelExtra, "Cancel");
            intent.PutExtra(LiveQrScannerActivity.UploadImageExtra, "Open QR image");
            intent.PutExtra(LiveQrScannerActivity.ImageScanFailedExtra, "No QR code found in the selected image.");
            StartActivityForResult(intent, ScanRequest);
        }
        catch (Exception)
        {
            _status.Text = "Could not open the QR scanner.";
        }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != ScanRequest) return;
        if (resultCode != Result.Ok ||
            !PairingOffer.TryParse(data?.GetStringExtra(LiveQrScannerActivity.PayloadExtra), out var offer))
        {
            _status.Text = "No valid test pairing QR code was received.";
            return;
        }

        _offer = offer!;
        _status.Text = $"QR code scanned. Tap Request pairing to continue.\n{_offer.Endpoint}";
        UpdateActions();
    }

    private Task PairAsync() => RunAsync(async cancellationToken =>
    {
        _client?.Dispose();
        _client = new PinnedSyncClient(_offer!);
        _receipt = await _client.PairAsync(cancellationToken);
        _status.Text = _receipt is { } receipt
            ? $"Compare the code on both devices: {receipt.ConfirmationCode}. Approve on desktop before exchanging records."
            : "Pairing rejected. Start a fresh pairing on desktop.";
    });

    private Task ExchangeAsync() => RunAsync(async cancellationToken =>
    {
        _status.Text = await _client!.ExchangeAsync(_receipt!, cancellationToken)
            ? $"Received {SyntheticAccounts.Desktop}. Sent {SyntheticAccounts.Android}."
            : "Exchange denied. Check desktop approval or start a fresh pairing.";
    });

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (_operation is not null) return;
        using var cancellation = new CancellationTokenSource();
        _operation = cancellation;
        UpdateActions();
        try
        {
            await action(cancellation.Token);
        }
        catch (System.OperationCanceledException)
        {
            if (!IsDestroyed) _status.Text = "The test exchange was interrupted.";
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or ArgumentException)
        {
            if (!IsDestroyed) _status.Text = "Could not verify or contact the desktop listener.";
        }
        finally
        {
            _operation = null;
            if (!IsDestroyed) UpdateActions();
        }
    }

    private void UpdateActions()
    {
        var ready = _operation is null;
        _scan.Enabled = _image.Enabled = ready;
        _pair.Enabled = ready && _offer is not null && _receipt is null;
        _exchange.Enabled = ready && _receipt is not null;
    }

    protected override void OnStop()
    {
        _operation?.Cancel();
        base.OnStop();
    }

    protected override void OnDestroy()
    {
        _client?.Dispose();
        base.OnDestroy();
    }
}
