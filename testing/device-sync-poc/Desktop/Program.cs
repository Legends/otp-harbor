using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using QRCoder;
using System.Net;

namespace OtpHarbor.SyncPoc;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<PocApplication>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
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
    private readonly TextBox _address = new() { Text = "127.0.0.1" };
    private readonly CheckBox _emulator = new() { Content = "Advertise the Android emulator host address" };
    private readonly Button _start = new() { Content = "Start pairing" };
    private readonly Button _approve = new() { Content = "Approve matching code", IsEnabled = false };
    private readonly Button _stop = new() { Content = "Stop", IsEnabled = false };
    private readonly Image _qr = new() { Width = 260, Height = 260, Stretch = Avalonia.Media.Stretch.Uniform, IsVisible = false };
    private readonly TextBlock _status = new() { Text = "Pair a test device to exchange synthetic records.", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _transfer = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private DesktopSyncHost? _host;
    private Bitmap? _bitmap;
    private bool _closing;

    public PairingWindow()
    {
        Title = "OTP Harbor Sync POC";
        Width = 465;
        Height = 590;
        MinWidth = 390;
        MinHeight = 440;
        AutomationProperties.SetName(_address, "Desktop listener IPv4 address");
        AutomationProperties.SetName(_qr, "Pairing QR code");
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(22),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "Desktop listener IPv4 address" },
                    _address, _emulator,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 8,
                        Children = { _start, _stop }
                    },
                    _qr, _status, _transfer, _approve
                }
            }
        };
        _start.Click += async (_, _) => await StartAsync();
        _stop.Click += async (_, _) => await StopAsync();
        _approve.Click += (_, _) => { _host?.Approve(); RefreshStatus(); };
        _timer.Tick += async (_, _) =>
        {
            if (_host?.Completion.IsCompleted == true)
                await StopAsync();
            else
                RefreshStatus();
        };
        Closing += ClosePairingWindow;
    }

    private async Task StartAsync()
    {
        if (!IPAddress.TryParse(_address.Text, out var address) || !PairingOffer.IsLocalAddress(address))
        {
            _status.Text = "Enter a loopback or private IPv4 address on this computer.";
            return;
        }

        _start.IsEnabled = false;
        _transfer.IsVisible = false;
        _address.IsEnabled = _emulator.IsEnabled = false;
        try
        {
            var advertised = _emulator.IsChecked == true ? IPAddress.Parse("10.0.2.2") : address;
            _host = await DesktopSyncHost.StartAsync(address, advertised);
            using var generator = new QRCodeGenerator();
            using var qrData = generator.CreateQrCode(_host.Offer.Encode(), QRCodeGenerator.ECCLevel.M);
            using var encoder = new PngByteQRCode(qrData);
            using var png = new MemoryStream(encoder.GetGraphic(5));
            _qr.Source = _bitmap = new Bitmap(png);
            _stop.IsEnabled = true;
            _timer.Start();
            RefreshStatus();
        }
        catch (Exception)
        {
            await StopAsync();
            _status.Text = "Could not start the test listener. Check the selected address.";
        }
    }

    private void RefreshStatus()
    {
        if (_host is not { } host) return;
        var state = host.Status;
        _approve.IsEnabled = state.ConfirmationCode is not null && !state.IsApproved;
        _qr.IsVisible = state.ConfirmationCode is null && !state.IsExpired;
        ShowTransfer(state);
        _status.Text = state switch
        {
            { IsExpired: true } => "Pairing expired. Closing the listener…",
            { ReceivedAndroidRecord: true } => "Device approved. Listener active.",
            { IsApproved: true } => "Device approved. Select Exchange on Android.",
            { ConfirmationCode: { } code } => $"Compare this code on both devices: {code}",
            _ => $"Scan the QR code with the Android test app. Expires in two minutes.\n{host.Offer.Endpoint}"
        };
    }

    private void ShowTransfer(PairingStatus state)
    {
        if (!state.ReceivedAndroidRecord || _transfer.IsVisible) return;
        _transfer.Text = $"Received {SyntheticAccounts.Android}. Sent {SyntheticAccounts.Desktop}.";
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
        try
        {
            if (host is null)
            {
                _status.Text = "Test listener stopped.";
                return;
            }

            await host.DisposeAsync();
            var state = host.Status;
            ShowTransfer(state);
            _status.Text = state.IsExpired ? "Pairing expired. Listener stopped." : "Test listener stopped.";
        }
        catch (Exception)
        {
            _status.Text = "Could not confirm graceful listener shutdown.";
        }
        finally
        {
            _start.IsEnabled = _address.IsEnabled = _emulator.IsEnabled = !_closing;
        }
    }

    private async void ClosePairingWindow(object? sender, WindowClosingEventArgs e)
    {
        if (_closing || _host is null) return;
        e.Cancel = true;
        _closing = true;
        await StopAsync();
        Close();
    }
}
