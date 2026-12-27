using System.ComponentModel;
using Android.App;
using Android.Content;
using ColorStateList = Android.Content.Res.ColorStateList;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using Android.Widget;
using Avalonia.Styling;
using TOTP.Avalonia.Shared.Branding;
using TOTP.Avalonia.Mobile.Presentation;
using TOTP.Avalonia.Shared.Styles;
using TOTP.Core.Services.Models;

namespace TOTP.Avalonia.Android;

internal sealed class NativeDeleteConfirmationDialog : IDisposable
{
    private readonly View _owner;
    private readonly MobileShellViewModel _viewModel;
    private readonly NativeBrandIconCache _brandIcons;
    private readonly ActionClickListener _confirmClick;
    private readonly ActionClickListener _cancelClick;
    private readonly DialogCancelListener _dialogCancel;
    private AlertDialog? _dialog;
    private TextView? _title;
    private TextView? _warningMessage;
    private TextView? _closeButton;
    private BrandLogoView? _accountLogo;
    private Button? _confirmButton;
    private Button? _cancelButton;
    private bool _disposed;

    public NativeDeleteConfirmationDialog(
        View owner,
        MobileShellViewModel viewModel,
        NativeBrandIconCache brandIcons)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _brandIcons = brandIcons ?? throw new ArgumentNullException(nameof(brandIcons));
        _confirmClick = new ActionClickListener(() => _ = ConfirmAsync());
        _cancelClick = new ActionClickListener(Cancel);
        _dialogCancel = new DialogCancelListener(Cancel);
        _viewModel.PropertyChanged += ViewModelPropertyChanged;
        Update();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _viewModel.PropertyChanged -= ViewModelPropertyChanged;
        Dismiss();
        _confirmClick.Dispose();
        _cancelClick.Dispose();
        _dialogCancel.Dispose();
    }

    private void ViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(MobileShellViewModel.IsDeleteConfirmationVisible)
            or nameof(MobileShellViewModel.DeleteConfirmTitle)
            or nameof(MobileShellViewModel.DeletePrompt)
            or nameof(MobileShellViewModel.DeleteWarningText)
            or nameof(MobileShellViewModel.DeleteConfirmationActionText)
            or nameof(MobileShellViewModel.CancelText))
        {
            _owner.Post(Update);
        }
    }

    private void Update()
    {
        if (_disposed) return;
        if (!_viewModel.IsDeleteConfirmationVisible)
        {
            Dismiss();
            return;
        }

        if (_dialog is null)
            Show();
        else
            UpdateContent();
    }

    private void Show()
    {
        using var builder = new AlertDialog.Builder(_owner.Context);
        builder.SetView(CreateContent());

        var dialog = builder.Create()
            ?? throw new InvalidOperationException(
                "Android did not create the account deletion dialog.");
        dialog.SetCancelable(true);
        dialog.SetCanceledOnTouchOutside(false);
        dialog.SetOnCancelListener(_dialogCancel);
        dialog.Show();
        ConfigureWindow(dialog);

        _dialog = dialog;
        UpdateContent();
    }

    private View CreateContent()
    {
        var context = _owner.Context
            ?? throw new InvalidOperationException("The Android delete dialog owner has no context.");
        var palette = DeleteDialogPalette.Current;
        var content = new LinearLayout(context)
        {
            Orientation = Orientation.Vertical,
            Background = CreateRoundedBackground(
                palette.Surface,
                palette.Border,
                12,
                1),
            Elevation = Dp(12)
        };
        content.SetPadding(Dp(22), Dp(22), Dp(22), Dp(22));

        var header = new LinearLayout(context)
        {
            Orientation = Orientation.Horizontal
        };
        header.SetGravity(GravityFlags.CenterVertical);
        var deleteIcon = new ImageView(context)
        {
            Background = CreateRoundedBackground(palette.DangerIconSurface, palette.DangerIconSurface, 12, 0)
        };
        deleteIcon.SetScaleType(ImageView.ScaleType.Center);
        deleteIcon.SetImageResource(global::Android.Resource.Drawable.IcMenuDelete);
        deleteIcon.ImageTintList = ColorStateList.ValueOf(palette.Danger);
        deleteIcon.SetPadding(Dp(14), Dp(14), Dp(14), Dp(14));
        header.AddView(deleteIcon, new LinearLayout.LayoutParams(Dp(52), Dp(52)));

        _title = new TextView(context)
        {
            Text = _viewModel.DeleteConfirmTitle,
            Gravity = GravityFlags.CenterVertical
        };
        _title.SetTextColor(palette.Primary);
        _title.SetTextSize(ComplexUnitType.Sp, 20);
        _title.SetTypeface(
            Typeface.Create("sans-serif-medium", TypefaceStyle.Normal)
                ?? Typeface.DefaultBold,
            TypefaceStyle.Normal);
        var titleLayout = new LinearLayout.LayoutParams(0, Dp(52), 1);
        titleLayout.SetMargins(Dp(14), 0, Dp(8), 0);
        header.AddView(_title, titleLayout);

        _closeButton = new TextView(context)
        {
            Text = "×",
            Gravity = GravityFlags.Center,
            Clickable = true,
            Focusable = true,
            ContentDescription = _viewModel.CancelText
        };
        _closeButton.SetTextColor(palette.Primary);
        _closeButton.SetTextSize(ComplexUnitType.Sp, 32);
        _closeButton.SetOnClickListener(_cancelClick);
        header.AddView(_closeButton, new LinearLayout.LayoutParams(Dp(48), Dp(52)));
        content.AddView(header, WithBottomMargin(16));

        var account = _viewModel.SelectedAccount;
        var brand = account is null
            ? BrandInfo.Generic(string.Empty)
            : _viewModel.MaterializeBrand(account.Brand);
        var accountCard = new LinearLayout(context)
        {
            Orientation = Orientation.Horizontal,
            Background = CreateRoundedBackground(palette.AccountSurface, palette.Border, 14, 1)
        };
        accountCard.SetGravity(GravityFlags.CenterVertical);
        accountCard.SetPadding(Dp(12), Dp(10), Dp(12), Dp(10));
        _accountLogo = new BrandLogoView(context, brand, _brandIcons);
        accountCard.AddView(_accountLogo, new LinearLayout.LayoutParams(Dp(56), Dp(56)));

        var identity = new LinearLayout(context)
        {
            Orientation = Orientation.Vertical
        };
        identity.SetGravity(GravityFlags.CenterVertical);
        var issuer = new TextView(context)
        {
            Text = account?.Issuer ?? string.Empty,
            Gravity = GravityFlags.Start
        };
        issuer.SetTextColor(palette.Primary);
        issuer.SetTextSize(ComplexUnitType.Sp, 17);
        issuer.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
        identity.AddView(issuer);
        if (account?.HasAccountName == true)
        {
            var accountName = new TextView(context)
            {
                Text = account.AccountName,
                Gravity = GravityFlags.Start
            };
            accountName.SetTextColor(palette.Secondary);
            accountName.SetTextSize(ComplexUnitType.Sp, 15);
            identity.AddView(accountName);
        }
        var identityLayout = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1);
        identityLayout.SetMargins(Dp(14), 0, 0, 0);
        accountCard.AddView(identity, identityLayout);
        content.AddView(accountCard, WithBottomMargin(14));

        var warning = new LinearLayout(context)
        {
            Orientation = Orientation.Horizontal,
            Background = CreateRoundedBackground(palette.WarningSurface, palette.WarningBorder, 14, 1)
        };
        warning.SetGravity(GravityFlags.CenterVertical);
        var warningIcon = new ImageView(context);
        warningIcon.SetScaleType(ImageView.ScaleType.CenterInside);
        warningIcon.SetPadding(Dp(7), Dp(7), Dp(7), Dp(7));
        warningIcon.SetImageResource(global::Android.Resource.Drawable.IcDialogInfo);
        warningIcon.ImageTintList = ColorStateList.ValueOf(palette.Secondary);
        warning.AddView(warningIcon, new LinearLayout.LayoutParams(Dp(30), Dp(36)));
        var warningLine = new View(context)
        {
            Background = new ColorDrawable(palette.WarningBorder)
        };
        warning.AddView(warningLine, new LinearLayout.LayoutParams(Dp(1), Dp(36)));
        _warningMessage = new TextView(context)
        {
            Text = _viewModel.DeleteWarningText,
            Gravity = GravityFlags.CenterVertical
        };
        _warningMessage.SetTextColor(palette.Secondary);
        _warningMessage.SetTextSize(ComplexUnitType.Sp, 13);
        _warningMessage.SetLineSpacing(0, 1.04f);
        var warningTextLayout = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1);
        warningTextLayout.SetMargins(Dp(10), Dp(7), Dp(10), Dp(7));
        warning.AddView(_warningMessage, warningTextLayout);
        content.AddView(warning, WithBottomMargin(16));

        var actions = new LinearLayout(context)
        {
            Orientation = Orientation.Horizontal,
            WeightSum = 2
        };
        _cancelButton = CreateButton(
            _viewModel.CancelText,
            palette.Primary,
            palette.Surface,
            palette.SurfacePressed,
            palette.Border,
            _cancelClick);
        _confirmButton = CreateButton(
            _viewModel.DeleteConfirmationActionText,
            palette.OnDanger,
            palette.Danger,
            palette.DangerPressed,
            palette.Danger,
            _confirmClick);

        var cancelLayout = new LinearLayout.LayoutParams(0, Dp(52), 1);
        cancelLayout.SetMargins(0, 0, Dp(5), 0);
        actions.AddView(_cancelButton, cancelLayout);
        var confirmLayout = new LinearLayout.LayoutParams(0, Dp(52), 1);
        confirmLayout.SetMargins(Dp(5), 0, 0, 0);
        actions.AddView(_confirmButton, confirmLayout);
        content.AddView(actions, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent));
        return content;
    }

    private Button CreateButton(
        string text,
        Color foreground,
        Color background,
        Color pressedBackground,
        Color border,
        View.IOnClickListener listener)
    {
        var button = new Button(_owner.Context)
        {
            Text = text,
            Gravity = GravityFlags.Center,
            Background = CreateButtonBackground(background, pressedBackground, border)
        };
        button.SetAllCaps(false);
        button.SetPadding(Dp(10), 0, Dp(10), 0);
        button.SetTextColor(foreground);
        button.SetTextSize(ComplexUnitType.Sp, 16);
        button.SetSingleLine(false);
        button.SetMaxLines(2);
        button.SetOnClickListener(listener);
        button.ContentDescription = text;
        return button;
    }

    private void ConfigureWindow(AlertDialog dialog)
    {
        var window = dialog.Window;
        if (window is null) return;

        window.SetBackgroundDrawable(new ColorDrawable(Color.Transparent));
        window.AddFlags(WindowManagerFlags.DimBehind);
        var attributes = window.Attributes;
        if (attributes is not null)
        {
            attributes.DimAmount = 0.6f;
            window.Attributes = attributes;
        }

        var screenWidth = _owner.Resources?.DisplayMetrics?.WidthPixels ?? Dp(468);
        var width = Math.Min(Dp(420), Math.Max(1, screenWidth - Dp(48)));
        window.SetLayout(width, ViewGroup.LayoutParams.WrapContent);
    }

    private LinearLayout.LayoutParams WithBottomMargin(int marginDp)
    {
        var layout = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent);
        layout.SetMargins(0, 0, 0, Dp(marginDp));
        return layout;
    }

    private StateListDrawable CreateButtonBackground(
        Color normal,
        Color pressed,
        Color border)
    {
        var states = new StateListDrawable();
        states.AddState(
            [global::Android.Resource.Attribute.StatePressed],
            CreateRoundedBackground(pressed, border, 6, 1));
        states.AddState([], CreateRoundedBackground(normal, border, 6, 1));
        return states;
    }

    private GradientDrawable CreateRoundedBackground(
        Color fill,
        Color border,
        int radiusDp,
        int borderDp)
    {
        var background = new GradientDrawable();
        background.SetColor(fill);
        background.SetCornerRadius(Dp(radiusDp));
        background.SetStroke(Dp(borderDp), border);
        return background;
    }

    private int Dp(int value) => (int)Math.Round(
        value * (_owner.Resources?.DisplayMetrics?.Density ?? 1));

    private void UpdateContent()
    {
        if (_dialog is null) return;
        if (_title is not null)
            _title.Text = _viewModel.DeleteConfirmTitle;
        if (_warningMessage is not null)
            _warningMessage.Text = _viewModel.DeleteWarningText;
        if (_closeButton is not null)
            _closeButton.ContentDescription = _viewModel.CancelText;
        if (_cancelButton is not null)
        {
            _cancelButton.Text = _viewModel.CancelText;
            _cancelButton.ContentDescription = _viewModel.CancelText;
        }
        if (_confirmButton is not null)
        {
            _confirmButton.Text = _viewModel.DeleteConfirmationActionText;
            _confirmButton.ContentDescription = _viewModel.DeleteConfirmationActionText;
        }
    }

    private async Task ConfirmAsync()
    {
        if (_disposed || _confirmButton?.Enabled == false) return;
        if (_confirmButton is not null) _confirmButton.Enabled = false;
        if (_cancelButton is not null) _cancelButton.Enabled = false;
        try
        {
            await _viewModel.ConfirmDeleteAsync();
        }
        finally
        {
            if (_viewModel.IsDeleteConfirmationVisible)
            {
                UpdateContent();
                if (_confirmButton is not null) _confirmButton.Enabled = true;
                if (_cancelButton is not null) _cancelButton.Enabled = true;
            }
            else
            {
                Dismiss();
            }
        }
    }

    private void Cancel()
    {
        if (_disposed) return;
        _ = _viewModel.CancelDeleteAsync();
        Dismiss();
    }

    private void Dismiss()
    {
        _title = null;
        _warningMessage = null;
        _closeButton = null;
        _accountLogo?.Dispose();
        _accountLogo = null;
        _confirmButton = null;
        _cancelButton = null;
        if (_dialog is null) return;
        _dialog.SetOnCancelListener(null);
        _dialog.Dismiss();
        _dialog.Dispose();
        _dialog = null;
    }

    private sealed class ActionClickListener(Action action) : Java.Lang.Object, View.IOnClickListener
    {
        public void OnClick(View? view) => action();
    }

    private sealed class DialogCancelListener(Action action)
        : Java.Lang.Object, IDialogInterfaceOnCancelListener
    {
        public void OnCancel(IDialogInterface? dialog) => action();
    }

    private sealed class BrandLogoView : View
    {
        private readonly BrandInfo _brand;
        private readonly NativeBrandIconCache _cache;
        private readonly Paint _fill = new(PaintFlags.AntiAlias | PaintFlags.FilterBitmap);
        private readonly Paint _text = new(PaintFlags.AntiAlias);
        private readonly bool _drawBrandBackground;
        private readonly Color _brandColor;
        private NativeBrandIcon? _icon;

        public BrandLogoView(
            Context context,
            BrandInfo brand,
            NativeBrandIconCache cache)
            : base(context)
        {
            _brand = brand;
            _cache = cache;
            var appearance = brand.RuntimeAppearanceFor(
                global::Avalonia.Application.Current?.ActualThemeVariant);
            _drawBrandBackground = appearance?.BackgroundMode != BrandIconBackgroundMode.Embedded;
            _brandColor = appearance is { BackgroundMode: BrandIconBackgroundMode.Solid,
                                          BackgroundColor: { } color }
                ? ParseColor(color, NativeAccountPalette.Current.GenericBrand)
                : ParseColor(brand.BackgroundColor, NativeAccountPalette.Current.GenericBrand);
        }

        protected override void OnSizeChanged(int width, int height, int oldWidth, int oldHeight)
        {
            base.OnSizeChanged(width, height, oldWidth, oldHeight);
            _icon?.Dispose();
            _icon = null;
            if (width <= 0 || height <= 0 || !_brand.HasIcon) return;

            var appearance = _brand.RuntimeAppearanceFor(
                global::Avalonia.Application.Current?.ActualThemeVariant);
            var inset = appearance is null ? Dp(9) : 0;
            using var target = new RectF(inset, inset, width - inset, height - inset);
            _icon = _cache.TryCreate(_brand, target, Color.White, allowTemplateCreation: true);
        }

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            _fill.Color = _drawBrandBackground
                ? _brandColor
                : NativeAccountPalette.Current.GenericBrand;
            if (_drawBrandBackground || _icon is null)
                canvas.DrawRoundRect(new RectF(0, 0, Width, Height), Dp(11), Dp(11), _fill);
            if (_icon is not null)
            {
                _icon.Draw(canvas, _fill, _fill);
                return;
            }

            _text.Color = Color.White;
            _text.TextAlign = Paint.Align.Center;
            _text.SetTypeface(Typeface.DefaultBold);
            _text.TextSize = Dp(18);
            var baseline = Height / 2f - (_text.Ascent() + _text.Descent()) / 2f;
            canvas.DrawText(_brand.Initials, Width / 2f, baseline, _text);
            _text.TextAlign = Paint.Align.Left;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _icon?.Dispose();
                _icon = null;
                _fill.Dispose();
                _text.Dispose();
            }
            base.Dispose(disposing);
        }

        private int Dp(int value) => (int)Math.Round(
            value * (Resources?.DisplayMetrics?.Density ?? 1));

        private static Color ParseColor(string value, Color fallback)
        {
            try
            {
                return Color.ParseColor(value);
            }
            catch (ArgumentException)
            {
                return fallback;
            }
        }
    }

    private sealed record DeleteDialogPalette(
        Color Surface,
        Color SurfacePressed,
        Color Border,
        Color Primary,
        Color Secondary,
        Color AccountSurface,
        Color WarningSurface,
        Color WarningBorder,
        Color DangerIconSurface,
        Color Danger,
        Color DangerPressed,
        Color OnDanger)
    {
        private static readonly DeleteDialogPalette Light = new(
            Color.ParseColor("#FFFFFF"),
            Color.ParseColor("#CFDFEC"),
            Color.ParseColor("#D7E1EB"),
            Color.ParseColor("#172033"),
            Color.ParseColor("#526078"),
            Color.ParseColor("#F4F5FA"),
            Color.ParseColor("#F5F7FB"),
            Color.ParseColor("#D9E2EE"),
            Color.ParseColor("#EEF3F8"),
            Color.ParseColor("#B42318"),
            Color.ParseColor("#8F1C13"),
            Color.White);

        private static readonly DeleteDialogPalette Dark = new(
            Color.ParseColor("#10213F"),
            Color.ParseColor("#152744"),
            Color.ParseColor("#1D3366"),
            Color.White,
            Color.ParseColor("#B8C7E2"),
            Color.ParseColor("#162A49"),
            Color.ParseColor("#1D2D47"),
            Color.ParseColor("#344C6B"),
            Color.ParseColor("#263A58"),
            Color.ParseColor("#EF5350"),
            Color.ParseColor("#D84340"),
            Color.White);

        private static readonly DeleteDialogPalette HighContrast = new(
            Color.Black,
            Color.Black,
            Color.White,
            Color.White,
            Color.White,
            Color.Black,
            Color.Black,
            Color.White,
            Color.Black,
            Color.ParseColor("#FF8080"),
            Color.ParseColor("#FF8080"),
            Color.Black);

        public static DeleteDialogPalette Current
        {
            get
            {
                var theme = global::Avalonia.Application.Current?.ActualThemeVariant;
                if (theme == AvaloniaThemeVariants.HighContrast) return HighContrast;
                return theme == ThemeVariant.Dark ? Dark : Light;
            }
        }
    }
}
