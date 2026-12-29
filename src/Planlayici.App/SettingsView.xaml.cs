using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace Planlayici.App;

public partial class SettingsView : UserControl
{
    private const double SideBySideWidth = 860;

    public SettingsView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => PlacePreview();

        // Önizleme kendi takvimini kurar; sayfa ilk açılana kadar gerekmez.
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && DataContext is SettingsViewModel settings)
            {
                PreviewPanel.DataContext = settings.Preview;
            }
        };
        HotkeyButton.PreviewKeyDown += OnHotkeyKeyDown;
        HotkeyButton.LostKeyboardFocus += (_, _) => (DataContext as SettingsViewModel)?.CancelCapture();
    }

    private void PlacePreview()
    {
        var sideBySide = ActualWidth >= SideBySideWidth;
        Grid.SetColumn(PreviewPart, sideBySide ? 1 : 0);
        Grid.SetRow(PreviewPart, sideBySide ? 0 : 1);
        Grid.SetColumnSpan(PreviewPart, sideBySide ? 1 : 2);
        PreviewPart.Margin = sideBySide ? new Thickness(32, 0, 0, 0) : new Thickness(0, 24, 0, 0);
    }

    private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not SettingsViewModel { IsCapturingHotkey: true } settings)
        {
            return;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        e.Handled = true;
        if (key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.Tab))
        {
            settings.PressHotkey(Keyboard.Modifiers, key);
        }
    }
}

/// <summary>Önizlemeyi küçültür; içindekiler tıklanmaz, Tab ile gezilmez ve ekran okuyucuda yinelenmez.</summary>
public sealed class PreviewHost : Viewbox
{
    public PreviewHost()
    {
        IsHitTestVisible = false;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.None);
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.None);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(PreviewHost owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override List<AutomationPeer>? GetChildrenCore() => null;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => nameof(PreviewHost);
    }
}
