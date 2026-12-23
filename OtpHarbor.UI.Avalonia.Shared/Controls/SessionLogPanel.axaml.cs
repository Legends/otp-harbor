using Avalonia;
using Avalonia.Controls;
using TOTP.Avalonia.Shared.Diagnostics;

namespace TOTP.Avalonia.Shared.Controls;

public partial class SessionLogPanel : UserControl
{
    public SessionLogPanel() => InitializeComponent();

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is SessionLogViewModel model)
            model.IsExpanded = false;

        base.OnDetachedFromVisualTree(e);
    }
}
