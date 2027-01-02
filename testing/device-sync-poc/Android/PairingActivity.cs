using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using TOTP.Avalonia.Android;
using static OtpHarbor.SyncPoc.SyncText;
using static TOTP.Localization.CommonStringKeys;

namespace OtpHarbor.SyncPoc;

[Activity(Label = "OTP Harbor Sync POC", MainLauncher = true, Exported = true, Theme = "@style/OtpHarborTheme")]
public sealed class PairingActivity : Activity
{
    private const int ScanRequest = 0x6450;
    private PairingOffer? _offer;
    private PinnedSyncClient? _client;
    private PairingReceipt? _receipt;
    private RememberedDesktop? _saved;
    private CancellationTokenSource? _operation;
    private EditText _manualAddress = null!;
    private TextView _status = null!;
    private Button _scan = null!;
    private Button _image = null!;
    private Button _pair = null!;
    private Button _exchange = null!;
    private Button _forget = null!;
    private AndroidRememberedDesktop _store = null!;
    private bool _canForget;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Window?.SetFlags(WindowManagerFlags.Secure, WindowManagerFlags.Secure);

        var dp = Resources?.DisplayMetrics?.Density ?? 1;
        var content = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var padding = (int)(18 * dp);
        content.SetPadding(padding, padding, padding, padding);
        content.AddView(new TextView(this) { Text = Text(SyncPocTitle), TextSize = 24 });
        _status = new TextView(this) { Text = Text(SyncPocScanPrompt), TextSize = 16 };
        _status.SetPadding(0, padding, 0, padding);
        content.AddView(_status);
        _scan = AddButton(Text(SyncPocScan), () => OpenScanner(false));
        _image = AddButton(Text(SyncPocOpenImage), () => OpenScanner(true));
        _pair = AddButton(Text(SyncPocRequestPairing), async () => await PairAsync());
        _exchange = AddButton(Text(SyncPocExchange), async () => await ExchangeAsync());
        _manualAddress = new EditText(this)
        {
            Hint = Text(SyncPocManualAddress),
            InputType = Android.Text.InputTypes.ClassText | Android.Text.InputTypes.TextVariationUri,
            ImeOptions = Android.Views.InputMethods.ImeAction.Done
        };
        _manualAddress.SetSingleLine(true);
        content.AddView(_manualAddress);
        _forget = AddButton(Text(SyncPocForget), async () => await ForgetAsync());
        var scroll = new ScrollView(this);
        scroll.AddView(content);
        SetContentView(scroll);
        _store = new AndroidRememberedDesktop(ApplicationContext ?? this);
        _ = RestoreAsync();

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
            intent.PutExtra(LiveQrScannerActivity.InstructionExtra, Text(SyncPocScanPrompt));
            intent.PutExtra(LiveQrScannerActivity.CancelExtra, Text(Cancel));
            intent.PutExtra(LiveQrScannerActivity.UploadImageExtra, Text(SyncPocOpenImage));
            intent.PutExtra(LiveQrScannerActivity.ImageScanFailedExtra, Text(SyncPocScanFailed));
            StartActivityForResult(intent, ScanRequest);
        }
        catch (Exception)
        {
            _status.Text = Text(SyncPocScannerFailed);
        }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != ScanRequest) return;
        if (resultCode != Result.Ok ||
            !PairingOffer.TryParse(data?.GetStringExtra(LiveQrScannerActivity.PayloadExtra), out var offer))
        {
            _status.Text = Text(SyncPocScanFailed);
            return;
        }

        _offer = offer!;
        _status.Text = Text(SyncPocOfferScanned);
        UpdateActions();
    }

    private Task PairAsync() => RunAsync(async cancellationToken =>
    {
        _client?.Dispose();
        var offer = _offer!;
        _client = new PinnedSyncClient(offer);
        var reconnectCredential = offer.CanRemember ? RandomNumberGenerator.GetHexString(64) : null;
        var receipt = await _client.PairAsync(cancellationToken, reconnectCredential);
        if (receipt is null)
        {
            _status.Text = Text(SyncPocPairRejected);
            return;
        }

        if (reconnectCredential is not null)
        {
            var peer = new RememberedDesktop
            {
                CertificatePin = offer.CertificatePin,
                Credential = reconnectCredential
            };
            await Task.Run(() => _store.Save(peer), cancellationToken);
            _saved = peer;
            _canForget = true;
        }
        _receipt = receipt;
        if (!IsDestroyed) _status.Text = Format(SyncPocComparePhone, receipt.ConfirmationCode);
    });

    private Task ExchangeAsync() => RunAsync(async cancellationToken =>
    {
        if (_receipt is { } receipt)
        {
            var exchanged = await _client!.ExchangeAsync(receipt, cancellationToken);
            ReportExchange(exchanged);
            if (exchanged && _saved is not null) ResetOffer();
            return;
        }

        var peer = _saved!;
        var manual = _manualAddress.Text?.Trim();
        string? endpoint;
        if (string.IsNullOrEmpty(manual))
        {
            _status.Text = Text(SyncPocSearching);
            endpoint = await AndroidSyncDiscovery.FindAsync(this, peer.CertificatePin, cancellationToken);
            if (endpoint is null)
            {
                _status.Text = Text(SyncPocUseManual);
                return;
            }
        }
        else if (PairingOffer.TryGetEndpoint(manual.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? manual : $"https://{manual}",
                     out var address) && address!.Port != 443)
        {
            endpoint = address.AbsoluteUri;
        }
        else
        {
            _status.Text = Text(SyncPocInvalidManualAddress);
            return;
        }

        using var client = new PinnedSyncClient(endpoint, peer.CertificatePin);
        ReportExchange(await client.ExchangeAsync(peer.Credential, cancellationToken));
    });

    private Task RestoreAsync() => RunAsync(async cancellationToken =>
    {
        _canForget = true;
        _saved = await Task.Run(_store.Read, cancellationToken);
        _canForget = _saved is not null;
        if (_saved is not null && !IsDestroyed) _status.Text = Text(SyncPocPhoneSaved);
    });

    private Task ForgetAsync() => RunAsync(async cancellationToken =>
    {
        await Task.Run(_store.Forget, cancellationToken);
        _saved = null;
        _canForget = false;
        ResetOffer();
        if (!IsDestroyed)
        {
            _manualAddress.Text = string.Empty;
            _status.Text = Text(SyncPocForgotten);
        }
    });

    private void ReportExchange(bool exchanged)
    {
        if (!IsDestroyed) _status.Text = exchanged
            ? Format(SyncPocTransfer, SyntheticAccounts.Desktop, SyntheticAccounts.Android)
            : Text(SyncPocExchangeDenied);
    }

    private void ResetOffer()
    {
        _offer = null;
        _receipt = null;
        _client?.Dispose();
        _client = null;
    }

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
            if (!IsDestroyed) _status.Text = Text(SyncPocInterrupted);
        }
        catch (Exception exception) when (exception is HttpRequestException or ArgumentException or Java.Lang.SecurityException)
        {
            Log.Warn("OtpHarborSync", $"Peer connection failed ({exception.GetType().Name}).");
            if (!IsDestroyed) _status.Text = Text(SyncPocContactFailed);
        }
        catch (Exception exception) when (exception is IOException or CryptographicException or JsonException or FormatException or Java.Security.GeneralSecurityException)
        {
            Log.Warn("OtpHarborSync", $"Pairing state operation failed ({exception.GetType().Name}).");
            if (!IsDestroyed) _status.Text = Text(SyncPocStorageFailed);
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
        var saved = _saved is not null;
        var reconnect = saved && _receipt is null;
        _scan.Visibility = _image.Visibility = _pair.Visibility = saved ? ViewStates.Gone : ViewStates.Visible;
        _scan.Enabled = _image.Enabled = ready;
        _pair.Enabled = ready && _offer is not null && _receipt is null;
        _exchange.Text = Text(reconnect ? SyncPocSyncNow : SyncPocExchange);
        _exchange.Enabled = ready && (_receipt is not null || saved);
        _manualAddress.Visibility = reconnect ? ViewStates.Visible : ViewStates.Gone;
        _manualAddress.Enabled = ready;
        _forget.Visibility = _canForget ? ViewStates.Visible : ViewStates.Gone;
        _forget.Enabled = ready;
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
