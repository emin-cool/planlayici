using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Mac;

/// <summary>Takvimin sağ tık menüsü; hafta, gün ve ay görünümü ortak kullanır.</summary>
internal static class EventMenu
{
    /// <param name="block">Sağ tıklanan etkinlik; boş yerde null.</param>
    /// <param name="paste">Yapıştırılacak bir yer yoksa null.</param>
    public static void Open(Control view, EventBlock? block, bool canPaste, Action<CalendarEvent> copy, Action<CalendarEvent> delete, Action<CalendarEvent, EventColor> recolor, Action? paste)
    {
        var menu = new ContextMenu();
        if (block is not null)
        {
            Add(menu, L.T("Kopyala"), () => copy(block.Event), isEnabled: true);
        }

        // Dolu bir saate de yapıştırılabilir; kopya yokken komut yalnız boş yerde, soluk görünür.
        if (paste is not null && (canPaste || block is null))
        {
            Add(menu, L.T("Yapıştır"), paste, canPaste);
        }

        if (block is not null)
        {
            Add(menu, L.T("Sil"), () => delete(block.Event), isEnabled: true);
            menu.Items.Add(new Separator());
            foreach (var color in EventColors.All)
            {
                Add(menu, EventColors.NameOf(color), () => recolor(block.Event, color), isEnabled: true, Swatch(color, block.Event.Color == color));
            }
        }

        if (menu.Items.Count > 0)
        {
            menu.Open(view);
        }
    }

    private static void Add(ContextMenu menu, string text, Action action, bool isEnabled, object? icon = null)
    {
        var item = new MenuItem { Header = text, IsEnabled = isEnabled, Icon = icon };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    /// <summary>Etkinliğin şu anki renginde onay işareti olur.</summary>
    private static Border Swatch(EventColor color, bool isCurrent) => new Border
    {
        Width = 18,
        Height = 18,
        CornerRadius = new CornerRadius(9),
        Child = !isCurrent ? null : new Avalonia.Controls.Shapes.Path
        {
            Data = Avalonia.Media.StreamGeometry.Parse("M5,9.3 L8,12 L13,6.3"),
            StrokeThickness = 1.8,
            StrokeLineCap = Avalonia.Media.PenLineCap.Round,
        }.Use(Avalonia.Controls.Shapes.Shape.StrokeProperty, "OnAccent"),
    }.Use(Border.BackgroundProperty, $"{color}Strip");
}
