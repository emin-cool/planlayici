using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Takvimdeki tek etkinlik kutusu; saat ızgarası, tam gün satırı ve ay görünümü ortak kullanır.</summary>
internal sealed class EventBlock : Border
{
    private readonly TextBlock _text;

    public EventBlock(CalendarEvent item, EventPlacement? placement = null)
    {
        Event = item;
        Placement = placement;
        CornerRadius = new CornerRadius(4);
        BorderThickness = new Thickness(5, 0, 0, 0);
        ClipToBounds = true;
        SetResourceReference(BackgroundProperty, $"{item.Color}Fill");
        SetResourceReference(BorderBrushProperty, $"{item.Color}Strip");

        _text = new TextBlock
        {
            FontSize = 14,
            Margin = new Thickness(8, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _text.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        _text.Inlines.Add(new Run(item.Title));

        // Başlık kısalsa da tam metin ipucu ve ekran okuyucu adında kalır.
        var description = Describe(item);
        AutomationProperties.SetName(_text, description);
        AutomationProperties.SetName(this, description);
        ToolTip = description;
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

    public static string Describe(CalendarEvent item) =>
        $"{item.Title}, {When(item)}{(item.Location is null ? "" : $", {item.Location}")}";

    /// <summary>29 Aralık Salı, 14:00–16:00, her hafta.</summary>
    public static string When(CalendarEvent item)
    {
        static string Day(DateTime date) => date.ToString("d MMMM dddd", WeekRange.Turkish);

        var last = item.End.AddDays(-1);
        var when = item switch
        {
            { IsAllDay: true } when last.Date > item.Start.Date => $"{Day(item.Start)} – {Day(last)}, tam gün",
            { IsAllDay: true } => $"{Day(item.Start)}, tam gün",
            _ => $"{Day(item.Start)}, {Hours(item)}",
        };
        var repeat = item.Repeat switch
        {
            Repeat.Daily => ", her gün",
            Repeat.Weekly => ", her hafta",
            Repeat.Custom => RecurrenceRule.TryParse(item.Rule) is { } rule ? $", tekrar: {rule.Describe()}" : ", tekrarlanır",
            _ => "",
        };
        return $"{when}{repeat}";
    }

    /// <summary>Uyarı cümlesi için: “Proje” (28 Ara 12:00–13:00).</summary>
    public static string DescribeShort(CalendarEvent item) =>
        $"“{item.Title}” ({item.Start.ToString("d MMM", WeekRange.Turkish)} {Hours(item)})";

    /// <summary>Odaklanabilir ve tıklanabilir yapar; kilitli panel bunu kullanmaz.</summary>
    public void MakeInteractive(bool isSelected)
    {
        Focusable = true;
        Cursor = Cursors.Hand;
        SetResourceReference(FocusVisualStyleProperty, "FocusRing");
        if (isSelected)
        {
            BorderThickness = new Thickness(5, 2, 2, 2);
            SetResourceReference(BorderBrushProperty, "Accent");
        }
    }

    public void ShowTimeBeforeTitle() => _text.Inlines.InsertBefore(
        _text.Inlines.FirstInline, Detail($"{Event.Start.ToString("HH:mm", WeekRange.Turkish)} "));

    public void ShowTimeAfterTitle(bool withLocation) => _text.Inlines.Add(Detail(
        withLocation && Event.Location is { } place ? $"  {Hours(Event)} · {place}" : $"  {Hours(Event)}"));

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Focusable && e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            Activated?.Invoke(Event);
        }
    }

    protected override AutomationPeer? OnCreateAutomationPeer() => Focusable ? new Peer(this) : base.OnCreateAutomationPeer();

    private static string Hours(CalendarEvent item) =>
        string.Create(WeekRange.Turkish, $"{item.Start:HH:mm}–{item.End:HH:mm}");

    private static Run Detail(string text)
    {
        var run = new Run(text);
        run.SetResourceReference(TextElement.ForegroundProperty, "TextSecondary");
        return run;
    }

    private sealed class Peer(EventBlock owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
    {
        public void Invoke() => owner.Dispatcher.BeginInvoke(() => owner.Activated?.Invoke(owner.Event));

        public override object? GetPattern(PatternInterface pattern) =>
            pattern == PatternInterface.Invoke ? this : base.GetPattern(pattern);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string GetClassNameCore() => nameof(EventBlock);
    }
}
