using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Takvimin sağ tık menüsü; hafta, gün ve ay görünümü ortak kullanır.</summary>
internal static class EventMenu
{
    /// <param name="block">Sağ tıklanan etkinlik; boş yerde null.</param>
    /// <param name="paste">Yapıştırılacak bir yer yoksa null.</param>
    public static void Open(EventBlock? block, bool canPaste, Action<CalendarEvent> copy, Action<CalendarEvent, EventColor> recolor, Action? paste)
    {
        var menu = new ContextMenu();
        menu.SetResourceReference(FrameworkElement.StyleProperty, "EventMenu");
        if (block is { Focusable: true })
        {
            Add(menu, L.T("Kopyala"), () => copy(block.Event), isEnabled: true);
            menu.PlacementTarget = block;
        }

        // Dolu bir saate de yapıştırılabilir; kopya yokken komut yalnız boş yerde, soluk görünür.
        if (paste is not null && (canPaste || block is null))
        {
            Add(menu, L.T("Yapıştır"), paste, canPaste);
        }

        if (block is not null && menu.Items.Count > 0)
        {
            var line = new Separator();
            line.SetResourceReference(FrameworkElement.StyleProperty, "EventMenuLine");
            menu.Items.Add(line);
            foreach (var (color, name) in new[] { (EventColor.Sage, L.T("Yeşil")), (EventColor.Ice, L.T("Mavi")), (EventColor.Sand, L.T("Kum")) })
            {
                Add(menu, name, () => recolor(block.Event, color), isEnabled: true, Swatch(color, block.Event.Color == color));
            }
        }

        if (menu.Items.Count > 0)
        {
            menu.Placement = paste is null && block is not null ? PlacementMode.Bottom : PlacementMode.MousePoint;
            menu.IsOpen = true;
        }
    }

    private static void Add(ContextMenu menu, string text, Action action, bool isEnabled, object? icon = null)
    {
        var item = new MenuItem { Header = text, IsEnabled = isEnabled, Icon = icon };
        item.SetResourceReference(FrameworkElement.StyleProperty, "EventMenuItem");
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    /// <summary>Etkinliğin şu anki renginde onay işareti olur.</summary>
    private static Border Swatch(EventColor color, bool isCurrent)
    {
        var swatch = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9) };
        swatch.SetResourceReference(Border.BackgroundProperty, $"{color}Strip");
        if (isCurrent)
        {
            var check = new TextBlock
            {
                Text = "✓",
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            check.SetResourceReference(TextBlock.ForegroundProperty, "OnAccent");
            swatch.Child = check;
        }

        return swatch;
    }
}
