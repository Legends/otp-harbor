using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace TOTP.Avalonia.Shared.Controls;

public partial class ImportResultPanel : UserControl
{
    public static readonly StyledProperty<ICommand?> CloseCommandProperty =
        AvaloniaProperty.Register<ImportResultPanel, ICommand?>(nameof(CloseCommand));

    public ImportResultPanel() => InitializeComponent();

    public ICommand? CloseCommand
    {
        get => GetValue(CloseCommandProperty);
        set => SetValue(CloseCommandProperty, value);
    }
}
