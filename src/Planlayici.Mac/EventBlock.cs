using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Mac;

/// <summary>Takvimdeki tek etkinlik kutusu; saat ızgarası, tam gün satırı ve ay görünümü ortak kullanır.</summary>
internal sealed class EventBlock : Border
{
    private readonly TextBlock _text;

    public EventBlock(CalendarEvent item, bool isSelected, EventPlacement? placement = null)
    {
        Event = item;
        Placement = placement;
        CornerRadius = new CornerRadius(4);
        BorderThickness = isSelected ? new Thickness(5, 2, 2, 2) : new Thickness(5, 0, 0, 0);
        ClipToBounds = true;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        this.Use(BackgroundProperty, $"{item.Color}Fill");
        this.Use(BorderBrushProperty, isSelected ? "Accent" : $"{item.Color}Strip");

        _text = new TextBlock
        {
            FontSize = 14,
            Margin = new Thickness(8, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,

            // Saat ızgarasında uzun başlık alt satırlara iner; tek satırlık şeritlerde kısalır.
            TextWrapping = placement is null ? TextWrapping.NoWrap : TextWrapping.Wrap,
        }.Use(TextBlock.ForegroundProperty, "TextPrimary");
        _text.Inlines!.Add(new Run(item.Title));

        // Başlık kısalsa da tam metin ipucu ve ekran okuyucu adında kalır.
        var description = EventText.Describe(item);
        AutomationProperties.SetName(this, description);
        ToolTip.SetTip(this, description);
        Child = _text;
    }

    /// <summary>Enter, boşluk ve ekran okuyucunun "bas" komutu.</summary>
    public event Action<CalendarEvent>? Activated;

    public CalendarEvent Event { get; }

    public EventPlacement? Placement { get; }

    /// <summary>Metin kutuya sığsın diye kısa kayıtlarda yazı küçülür.</summary>
    public double TextSize
    {
        set => _text.FontSize = value;
    }

    /// <summary>Metin ya da kenar üzerinden de olsa tıklanan etkinlik kutusu.</summary>
    public static EventBlock? Find(object? source) => (source as Visual)?.FindAncestorOfType<EventBlock>(includeSelf: true);

    public static bool IsDrag(Point from, Point to) => Math.Abs(to.X - from.X) >= 4 || Math.Abs(to.Y - from.Y) >= 4;

    public void ShowTimeBeforeTitle() => _text.Inlines!.Insert(0, Detail($"{Event.Start.ToString("HH:mm", L.Culture)} "));

    public void ShowTimeAfterTitle(bool withLocation) => _text.Inlines!.Add(Detail(
        withLocation && Event.Location is { } place ? $"  {EventText.Hours(Event)} · {place}" : $"  {EventText.Hours(Event)}"));

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            Activated?.Invoke(Event);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private static Run Detail(string text) => new Run(text).Use(TextElement.ForegroundProperty, "TextSecondary");

    private sealed class Peer(EventBlock owner) : ControlAutomationPeer(owner), IInvokeProvider
    {
        public void Invoke() => Dispatcher.UIThread.Post(() => owner.Activated?.Invoke(owner.Event));

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string GetClassNameCore() => nameof(EventBlock);
    }
}
