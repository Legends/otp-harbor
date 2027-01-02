using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using QRCoder;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.Versioning;
using static OtpHarbor.SyncPoc.SyncText;
using static TOTP.Localization.CommonStringKeys;

namespace OtpHarbor.SyncPoc;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        using var instance = OperatingSystem.IsWindows() ? new Mutex(false, @"Local\OtpHarbor.SyncPoc.Desktop.v1") : null;
        if (instance is not null)
        {
            try { if (!instance.WaitOne(0)) return; }
            catch (AbandonedMutexException) { }
        }

        try { AppBuilder.Configure<PocApplication>().UsePlatformDetect().StartWithClassicDesktopLifetime(args); }
        finally { instance?.ReleaseMutex(); }
    }
}

internal sealed class PocApplication : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new PairingWindow();

        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class PairingWindow : Window
{
    private readonly TextBox _address = new() { Text = FindLanAddress() };
    private readonly CheckBox _emulator = new() { Content = Text(SyncPocEmulator) };
    private readonly Button _start = new();
    private readonly Button _approve = new() { Content = Text(SyncPocApprove), IsEnabled = false };
    private readonly Button _stop = new() { Content = Text(SyncPocStop), IsEnabled = false };
    private readonly Button _forget = new() { Content = Text(SyncPocForget), IsVisible = false };
    private readonly Image _qr = new() { Width = 260, Height = 260, Stretch = Avalonia.Media.Stretch.Uniform, IsVisible = false };
    private readonly TextBlock _status = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _transfer = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private DesktopSyncHost? _host;
    private readonly WindowsPairingStore? _store = OperatingSystem.IsWindows()
        ? new WindowsPairingStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OTP Harbor Sync POC"),
            "OtpHarbor.SyncPoc.Desktop.Identity.v1")
        : null;
    private Task<WindowsSyncAdvertisement>? _advertisement;
    private Bitmap? _bitmap;
    private bool _closing;
    private bool _approvalFailed;

    public PairingWindow()
    {
        Title = Text(SyncPocTitle);
        Width = 465;
        Height = 590;
        MinWidth = 390;
        MinHeight = 440;
        AutomationProperties.SetName(_address, Text(SyncPocAddress));
        AutomationProperties.SetName(_qr, Text(SyncPocPairingQr));
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(22),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = Text(SyncPocAddress), TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    _address, _emulator,
                    new WrapPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children = { _start, _stop, _forget }
                    },
                    _qr, _status, _transfer, _approve
                }
            }
        };
        _start.Click += async (_, _) => await StartAsync();
        _stop.Click += async (_, _) => await StopAsync();
        _approve.Click += (_, _) => Approve();
        _forget.Click += (_, _) => Forget();
        foreach (var button in new[] { _start, _stop, _forget }) button.Margin = new Thickness(0, 0, 8, 8);
        _emulator.IsCheckedChanged += (_, _) =>
        {
            if (_emulator.IsChecked == true) _address.Text = IPAddress.Loopback.ToString();
            else _address.Text = FindLanAddress();
        };
        _timer.Tick += async (_, _) =>
        {
            if (_host?.Completion.IsCompleted == true)
                await StopAsync();
            else
                RefreshStatus();
        };
        Closing += ClosePairingWindow;
        ShowIdleActions();
        _status.Text = Text(_store?.HasPeer == true ? SyncPocDesktopSaved : SyncPocDesktopInitial);
    }

    private async Task StartAsync()
    {
        if (!IPAddress.TryParse(_address.Text, out var address) || !PairingOffer.IsLocalAddress(address))
        {
            _status.Text = Text(SyncPocInvalidListenAddress);
            return;
        }

        _start.IsEnabled = false;
        _approvalFailed = false;
        _transfer.IsVisible = false;
        _address.IsEnabled = _emulator.IsEnabled = false;
        _forget.IsEnabled = false;
        try
        {
            var advertised = _emulator.IsChecked == true ? IPAddress.Parse("10.0.2.2") : address;
            _host = OperatingSystem.IsWindows() && _store is not null
                ? await DesktopSyncHost.StartWindowsAsync(address, advertised, _store)
                : await DesktopSyncHost.StartAsync(address, advertised);
            if (!_host.Reconnecting)
            {
                using var generator = new QRCodeGenerator();
                using var qrData = generator.CreateQrCode(_host.Offer.Encode(), QRCodeGenerator.ECCLevel.M);
                using var encoder = new PngByteQRCode(qrData);
                using var png = new MemoryStream(encoder.GetGraphic(5));
                _qr.Source = _bitmap = new Bitmap(png);
            }
            else if (OperatingSystem.IsWindows() && !IPAddress.IsLoopback(address))
            {
                _advertisement = WindowsSyncAdvertisement.StartAsync(address, new Uri(_host.Offer.Endpoint).Port,
                    _host.Offer.CertificatePin);
            }
            _stop.IsEnabled = true;
            _timer.Start();
            RefreshStatus();
        }
        catch (Exception exception)
        {
            await StopAsync();
            Debug.WriteLine($"Sync listener start failed ({exception.GetType().Name}).");
            _status.Text = Text(exception is InvalidDataException ? SyncPocStorageFailed : SyncPocListenerFailed);
        }
    }

    private void Approve()
    {
        try
        {
            _approvalFailed = false;
            _host?.Approve();
            RefreshStatus();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _approvalFailed = true;
            _status.Text = Text(SyncPocStorageFailed);
        }
    }

    private void Forget()
    {
        try
        {
            _store?.Forget();
            ShowIdleActions();
            _status.Text = Text(SyncPocForgotten);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _status.Text = Text(SyncPocStorageFailed);
        }
    }

    private void ShowIdleActions()
    {
        var saved = _store?.HasPeer == true;
        _start.Content = Text(saved ? SyncPocStartSync : SyncPocStartPairing);
        _forget.IsVisible = saved;
        _forget.IsEnabled = saved && !_closing;
    }

    private void RefreshStatus()
    {
        if (_host is not { } host) return;
        var state = host.Status;
        _approve.IsEnabled = state.ConfirmationCode is not null && !state.IsApproved;
        _qr.IsVisible = !host.Reconnecting && state.ConfirmationCode is null && !state.IsExpired;
        ShowTransfer(state);
        _status.Text = state switch
        {
            { IsExpired: true } => Text(SyncPocExpired),
            _ when _approvalFailed => Text(SyncPocStorageFailed),
            _ when host.Reconnecting => Format(SyncPocReconnectReady, host.Offer.Endpoint),
            { IsApproved: true } => Text(SyncPocApprovalDone),
            { ConfirmationCode: { } code } => Format(SyncPocCompareDesktop, code),
            _ => Format(SyncPocShowOffer, host.Offer.Endpoint)
        };
    }

    private void ShowTransfer(PairingStatus state)
    {
        if (!state.ReceivedAndroidRecord || _transfer.IsVisible) return;
        _transfer.Text = Format(SyncPocTransfer, SyntheticAccounts.Android, SyntheticAccounts.Desktop);
        _transfer.IsVisible = true;
    }

    private async Task StopAsync()
    {
        _timer.Stop();
        _stop.IsEnabled = _approve.IsEnabled = false;
        _qr.IsVisible = false;
        _qr.Source = null;
        _bitmap?.Dispose();
        _bitmap = null;
        var host = _host;
        _host = null;
        var advertisement = _advertisement;
        _advertisement = null;
        try
        {
            if (host is null)
            {
                _status.Text = Text(SyncPocStopped);
                return;
            }

            await host.DisposeAsync();
            var state = host.Status;
            ShowTransfer(state);
            _status.Text = Text(state.IsExpired ? SyncPocExpired : SyncPocStopped);
        }
        catch (Exception)
        {
            _status.Text = Text(SyncPocStopFailed);
        }
        finally
        {
            if (OperatingSystem.IsWindows() && advertisement is not null)
            {
                var cleanup = RemoveAdvertisementAsync(advertisement);
                try { await cleanup.WaitAsync(TimeSpan.FromSeconds(2)); }
                catch (TimeoutException) { /* Native cleanup continues when Windows finishes registration. */ }
            }
            _start.IsEnabled = _address.IsEnabled = _emulator.IsEnabled = !_closing;
            ShowIdleActions();
        }
    }

    [SupportedOSPlatform("windows")]
    private static async Task RemoveAdvertisementAsync(Task<WindowsSyncAdvertisement> advertisement)
    {
        try { await (await advertisement.ConfigureAwait(false)).DisposeAsync().ConfigureAwait(false); }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            Debug.WriteLine($"Sync DNS-SD cleanup failed ({exception.GetType().Name}).");
        }
    }

    private static string FindLanAddress() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up &&
            adapter.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
        .OrderByDescending(adapter => adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
        .Select(adapter => adapter.GetIPProperties())
        .Where(properties => properties.GatewayAddresses.Any(gateway => PairingOffer.IsLocalAddress(gateway.Address)))
        .SelectMany(properties => properties.UnicastAddresses)
        .Select(entry => entry.Address)
        .FirstOrDefault(address => PairingOffer.IsLocalAddress(address) && !IPAddress.IsLoopback(address))?.ToString()
        ?? IPAddress.Loopback.ToString();

    private async void ClosePairingWindow(object? sender, WindowClosingEventArgs e)
    {
        if (_closing || _host is null) return;
        e.Cancel = true;
        _closing = true;
        await StopAsync();
        Close();
    }
}
