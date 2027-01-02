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

/// <summary>
/// Takvimdeki tek etkinlik kutusu; saat ızgarası, tam gün satırı ve ay görünümü ortak kullanır. Renk içeride bir
/// çubuktur, saat başlığın altında yazar.
/// </summary>
internal sealed class EventBlock : Border
{
    /// <summary>Bundan küçüğü rahat okunmaz; daha uzun sözcük üç noktayla kısalır.</summary>
    private const double SmallestFitted = 10.5;
    private const double NarrowWidth = 100;
    private const double TightWidth = 60;
    private const double WideWidth = 240;

    /// <summary>Bundan alçak kutuda başlık ortada durur, altına satır açılmaz.</summary>
    private const double LowHeight = 36;
    private const double TextTop = 5;

    private readonly Border _bar;
    private readonly TextBlock _text;
    private readonly TextBlock? _time;
    private readonly TextBlock? _place;
    private readonly StackPanel _lines;
    private readonly bool _alwaysShowsTime;
    private Run? _inlineTime;
    private readonly Run _title;
    private double _textSize = 14;

    public EventBlock(CalendarEvent item, bool isSelected, EventPlacement? placement = null, bool alwaysShowsTime = false)
    {
        Event = item;
        Placement = placement;
        _alwaysShowsTime = alwaysShowsTime;
        CornerRadius = new CornerRadius(7);
        BorderThickness = new Thickness(isSelected ? 2 : 0);
        ClipToBounds = true;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        this.Use(BackgroundProperty, $"{item.Color}Fill");
        this.Use(BorderBrushProperty, "Accent");

        _text = new TextBlock
        {
            FontSize = 14,
            Margin = new Thickness(13, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,

            // Saat ızgarasında uzun başlık sözcük aralarından alt satırlara iner; tek satırlık şeritlerde kısalır.
            TextWrapping = placement is null ? TextWrapping.NoWrap : TextWrapping.WrapWithOverflow,
        }.Use(TextBlock.ForegroundProperty, "TextPrimary");
        _title = new Run(item.Title);
        _text.Inlines!.Add(_title);

        // Başlık kısalsa da tam metin ipucu ve ekran okuyucu adında kalır.
        var description = EventText.Describe(item);
        AutomationProperties.SetName(this, description);
        ToolTip.SetTip(this, description);
        _bar = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(4, 4, 0, 4), HorizontalAlignment = HorizontalAlignment.Left }
            .Use(BackgroundProperty, $"{item.Color}Strip");
        _lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _text } };
        if (placement is not null)
        {
            _lines.Children.Add(_time = Below(EventText.Hours(item)));
            if (item.Location is { } place)
            {
                _lines.Children.Add(_place = Below(place));
            }
        }

        // Seçim çerçevesi içeriği oynatmasın.
        Child = new Panel { Margin = new Thickness(isSelected ? -2 : 0), Children = { _bar, _lines } };
    }

    /// <summary>Enter, boşluk ve ekran okuyucunun "bas" komutu.</summary>
    public event Action<CalendarEvent>? Activated;

    /// <summary>Odaktayken ⌫ ya da Delete.</summary>
    public event Action<CalendarEvent>? DeleteRequested;

    public CalendarEvent Event { get; }

    public EventPlacement? Placement { get; }

    /// <summary>Metin kutuya sığsın diye kısa kayıtlarda yazı küçülür.</summary>
    public double TextSize
    {
        set => _text.FontSize = _textSize = value;
    }

    /// <summary>En uzun sözcük kutuya sığsın diye dar sütunda pay ve gerekirse yazı küçülür; sözcük ortasından bölünmez.</summary>
    public void Fit(double width, double height)
    {
        var (isNarrow, isTight, isLow) = (width < NarrowWidth, width < TightWidth, height < LowHeight);
        var (left, right) = isTight ? (6.5, 0) : isNarrow ? (9.0, 2.0) : (12.0, 6.0);
        var edge = Math.Min(isNarrow ? 4 : 5, Math.Max(1, height / 6));
        _bar.Width = isNarrow ? 2 : 3;
        _bar.Margin = new Thickness(isTight ? 2 : isNarrow ? 3 : 4, edge, 0, edge);
        _text.FontWeight = isNarrow ? FontWeight.Normal : FontWeight.SemiBold;
        _text.Margin = new Thickness(left, 0, right, 0);

        // Son harf kenara yapışmasın diye küçük bir pay kalır.
        var room = Math.Max(0, width - left - right - 0.5);
        FitTitle(room, isNarrow ? Math.Min(_textSize, 12.5) : _textSize);
        if (_inlineTime is not null)
        {
            _text.Inlines!.Remove(_inlineTime);
            _inlineTime = null;
        }

        _text.MaxHeight = Math.Max(0, height - (isLow ? 0 : TextTop));
        _text.Measure(new Size(width, double.PositiveInfinity));
        var below = height - TextTop - 2 - _text.DesiredSize.Height;
        below -= Show(_time!, !isLow && (!isNarrow || _alwaysShowsTime), left, right, below);
        if (_place is not null)
        {
            Show(_place, _time!.IsVisible && !isNarrow, left, right, below);
        }

        // Alçak ama geniş kutuda (gün görünümü) saat başlığın yanına yazılır.
        if (!_time!.IsVisible && (width >= WideWidth || _alwaysShowsTime))
        {
            _inlineTime = Detail(width >= WideWidth && Event.Location is { } place ? $"  {EventText.Hours(Event)} · {place}" : $"  {EventText.Hours(Event)}");
            _text.Inlines!.Add(_inlineTime);
        }

        _lines.VerticalAlignment = isLow ? VerticalAlignment.Center : VerticalAlignment.Top;
        _lines.Margin = new Thickness(0, isLow ? 0 : TextTop, 0, 0);
    }

    /// <returns>Satırın tuttuğu yükseklik; sığmadıysa 0.</returns>
    private static double Show(TextBlock line, bool isWanted, double left, double right, double room)
    {
        line.IsVisible = true;
        line.Margin = new Thickness(left, 0, right, 0);
        line.Measure(Size.Infinity);
        return (line.IsVisible = isWanted && line.DesiredSize.Height <= room) ? line.DesiredSize.Height : 0;
    }

    private static TextBlock Below(string text) =>
        new TextBlock { Text = text, FontSize = 12, Opacity = 0.85, TextTrimming = TextTrimming.CharacterEllipsis }
            .Use(TextBlock.ForegroundProperty, "TextPrimary");

    private void FitTitle(double room, double most)
    {
        var typeface = new Typeface(_text.FontFamily, _text.FontStyle, _text.FontWeight);
        double WidthOf(string text, double size) => new FormattedText(text, L.Culture, FlowDirection.LeftToRight, typeface, size, null).Width;
        var words = Event.Title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var longest = words.Select(word => WidthOf(word, most)).DefaultIfEmpty(0).Max();
        var size = longest <= room || room <= 0
            ? most
            : Math.Min(most, Math.Max(SmallestFitted, Math.Floor(most * room / longest * 4) / 4));
        _text.FontSize = size;

        // Avalonia sığmayan sözcüğü ortasından alt satıra böler; onun yerine sözcük üç noktayla kısalır.
        string Shorten(string word)
        {
            if (room <= 0 || WidthOf(word, size) <= room)
            {
                return word;
            }

            var length = word.Length - 1;
            while (length > 1 && WidthOf(word[..length] + "…", size) > room)
            {
                length--;
            }

            return word[..length] + "…";
        }

        _title.Text = string.Join(' ', words.Select(Shorten));
    }

    /// <summary>Metin ya da kenar üzerinden de olsa tıklanan etkinlik kutusu.</summary>
    public static EventBlock? Find(object? source) => (source as Visual)?.FindAncestorOfType<EventBlock>(includeSelf: true);

    public static bool IsDrag(Point from, Point to) => Math.Abs(to.X - from.X) >= 4 || Math.Abs(to.Y - from.Y) >= 4;

    public void ShowTimeBeforeTitle() => _text.Inlines!.Insert(0, Detail($"{Event.Start.ToString("HH:mm", L.Culture)} "));

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            Activated?.Invoke(Event);
        }
        else if (e is { Key: Key.Back or Key.Delete, KeyModifiers: KeyModifiers.None })
        {
            e.Handled = true;
            DeleteRequested?.Invoke(Event);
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
