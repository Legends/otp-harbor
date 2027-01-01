using Android.App;
using Android.Content;
using Android.Text;
using Android.Views;
using Android.Widget;
using Avalonia.Styling;
using TOTP.Avalonia.Shared.Sync;

namespace TOTP.Avalonia.Android;

internal static class AndroidSyncPasswordDialog
{
    public static async Task<string?> ShowAsync(MainActivity? owner, SyncPasswordPrompt prompt, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (owner is null) return null;

        var dark = global::Avalonia.Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        using var builder = new AlertDialog.Builder(owner, dark
            ? global::Android.Resource.Style.ThemeMaterialDialogAlert
            : global::Android.Resource.Style.ThemeMaterialLightDialogAlert);
        using var field = new EditText(builder.Context)
        {
            Hint = prompt.Label,
            SaveEnabled = false,
            ImportantForAutofill = ImportantForAutofill.No
        };
        field.SetSingleLine();
        field.InputType = InputTypes.ClassText | InputTypes.TextVariationPassword | InputTypes.TextFlagNoSuggestions;
        using var content = new LinearLayout(builder.Context) { Orientation = Orientation.Vertical };
        var padding = (int)Math.Round(24 * owner.Resources!.DisplayMetrics!.Density);
        content.SetPadding(padding, 0, padding, 0);
        content.AddView(field);

        var response = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        builder.SetTitle(prompt.Title);
        builder.SetMessage(prompt.Message);
        builder.SetView(content);
        builder.SetNegativeButton(prompt.Cancel, (_, _) => response.TrySetResult(null));
        builder.SetPositiveButton(prompt.Confirm, (_, _) => response.TrySetResult(field.Text));
        using var dialog = builder.Create() ?? throw new InvalidOperationException("Android did not create the sync password dialog.");
        dialog.SetCanceledOnTouchOutside(false);
        dialog.DismissEvent += (_, _) => response.TrySetResult(null);
        dialog.Window?.AddFlags(WindowManagerFlags.Secure);
        dialog.Window?.SetSoftInputMode(SoftInput.AdjustResize | SoftInput.StateVisible);
        dialog.Show();
        var confirm = dialog.GetButton((int)DialogButtonType.Positive);
        if (confirm is not null)
        {
            confirm.Enabled = false;
            field.TextChanged += (_, _) => confirm.Enabled = !string.IsNullOrWhiteSpace(field.Text);
        }
        field.RequestFocus();
        try
        {
            return await response.Task.WaitAsync(token);
        }
        finally
        {
            field.Text = string.Empty;
            dialog.Dismiss();
        }
    }
}
