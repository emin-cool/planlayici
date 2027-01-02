using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>
/// Takvimdeki tek etkinlik kutusu; saat ızgarası, tam gün satırı ve ay görünümü ortak kullanır. Masaüstü panelinin
/// sade kutusunda renk sol kenardadır; penceredekinde renk içeride bir çubuktur ve saat başlığın altında yazar.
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

    private readonly TextBlock _text;
    private readonly Border? _bar;
    private readonly TextBlock? _time;
    private readonly TextBlock? _place;
    private Run? _inlineTime;
    private double _textSize = 14;
    private bool _alwaysShowsTime;

    public EventBlock(CalendarEvent item, EventPlacement? placement = null, bool isPlain = false)
    {
        Event = item;
        Placement = placement;
        ClipToBounds = true;
        SetResourceReference(BackgroundProperty, $"{item.Color}Fill");

        _text = new TextBlock
        {
            FontSize = 14,
            Margin = new Thickness(8, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,

            // Saat ızgarasında uzun başlık sözcük aralarından alt satırlara iner; tek satırlık şeritlerde kısalır.
            TextWrapping = placement is null ? TextWrapping.NoWrap : TextWrapping.WrapWithOverflow,
        };
        _text.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        _text.Inlines.Add(new Run(item.Title));

        // Başlık kısalsa da tam metin ipucu ve ekran okuyucu adında kalır.
        var description = EventText.Describe(item);
        AutomationProperties.SetName(_text, description);
        AutomationProperties.SetName(this, description);
        ToolTip = description;
        if (isPlain)
        {
            SetResourceReference(CornerRadiusProperty, "BlockCorner");
            BorderThickness = new Thickness(5, 0, 0, 0);
            SetResourceReference(BorderBrushProperty, $"{item.Color}Strip");
            Child = _text;
            return;
        }

        CornerRadius = new CornerRadius(7);
        _bar = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(4, 4, 0, 4), HorizontalAlignment = HorizontalAlignment.Left };
        _bar.SetResourceReference(BackgroundProperty, $"{item.Color}Strip");
        _text.Margin = new Thickness(13, 0, 6, 0);
        if (placement is null)
        {
            Child = new Grid { Children = { _bar, _text } };
            return;
        }

        _time = Below(EventText.Hours(item));
        _place = item.Location is { } place ? Below(place) : null;
        var lines = new StackPanel { Children = { _text, _time } };
        if (_place is not null)
        {
            lines.Children.Add(_place);
        }

        Child = new Grid { Children = { _bar, lines } };
    }

    /// <summary>Enter, boşluk ve ekran okuyucunun "bas" komutu.</summary>
    public event Action<CalendarEvent>? Activated;

    /// <summary>Odaktayken Delete tuşu.</summary>
    public event Action<CalendarEvent>? DeleteRequested;

    public CalendarEvent Event { get; }

    public EventPlacement? Placement { get; }

    /// <summary>Metin kutuya sığsın diye kısa kayıtlarda yazı küçülür.</summary>
    public double TextSize
    {
        set => _text.FontSize = _textSize = value;
    }

    /// <summary>Ağaçta bu etkinliği gösteren ilk kutu; birden çok güne yayılan etkinlikte ilk günündeki.</summary>
    public static EventBlock? FindIn(DependencyObject root, CalendarEvent item)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child is UIElement { IsVisible: false } ? null : child is EventBlock block ? block.Event.IsSameAs(item) ? block : null : FindIn(child, item)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>En uzun sözcük kutuya sığsın diye dar sütunda pay ve gerekirse yazı küçülür; sözcük ortasından bölünmez.</summary>
    public void Fit(double width, double height)
    {
        if (_bar is not null)
        {
            FitLines(width, height);
            return;
        }

        _text.Margin = width < TightWidth ? new Thickness(4, 0, 1, 0) : width < NarrowWidth ? new Thickness(5, 0, 2, 0) : new Thickness(8, 0, 4, 0);
        if (BorderThickness.Top == 0)
        {
            BorderThickness = new Thickness(width < TightWidth ? 3 : 5, 0, 0, 0);
        }

        // Son harf kenara yapışmasın diye bir birim pay kalır.
        _text.FontSize = FittedSize(width - BorderThickness.Left - BorderThickness.Right - _text.Margin.Left - _text.Margin.Right - 1, _textSize);
    }

    private double FittedSize(double room, double most)
    {
        var typeface = new Typeface(_text.FontFamily, _text.FontStyle, _text.FontWeight, _text.FontStretch);
        var longest = Event.Title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => new FormattedText(word, L.Culture, FlowDirection.LeftToRight, typeface, most, Brushes.Black, 1).Width)
            .DefaultIfEmpty(0).Max();
        return longest <= room || room <= 0
            ? most
            : Math.Min(most, Math.Max(SmallestFitted, Math.Floor(most * room / longest * 4) / 4));
    }

    /// <summary>Başlığın altına sığıyorsa saat, ona da yer kaldıysa yer yazılır. Dar sütunda yalnız başlık kalır.</summary>
    private void FitLines(double width, double height)
    {
        var (isNarrow, isTight, isLow) = (width < NarrowWidth, width < TightWidth, height < LowHeight);
        var (left, right) = isTight ? (6.5, 0) : isNarrow ? (9.0, 2.0) : (12.0, 6.0);
        var edge = Math.Min(isNarrow ? 4 : 5, Math.Max(1, height / 6));
        _bar!.Width = isNarrow ? 2 : 3;
        _bar.Margin = new Thickness(isTight ? 2 : isNarrow ? 3 : 4, edge, 0, edge);
        _text.FontWeight = isNarrow ? FontWeights.Normal : FontWeights.SemiBold;
        _text.Margin = new Thickness(left, 0, right, 0);

        // Son harf kenara yapışmasın diye küçük bir pay kalır.
        var room = Math.Max(0, width - left - right - 0.5);
        _text.FontSize = FittedSize(room, isNarrow ? Math.Min(_textSize, 12.5) : _textSize);
        if (_inlineTime is not null)
        {
            _text.Inlines.Remove(_inlineTime);
            _inlineTime = null;
        }

        _text.MaxHeight = Math.Max(0, height - (isLow ? 0 : TextTop));
        _text.Measure(new Size(width, double.PositiveInfinity));
        var below = height - TextTop - 2 - _text.DesiredSize.Height;
        below -= Show(_time!, !isLow && (!isNarrow || _alwaysShowsTime), left, right, below);
        if (_place is not null)
        {
            Show(_place, _time!.Visibility == Visibility.Visible && !isNarrow, left, right, below);
        }

        // Alçak ama geniş kutuda (gün görünümü) saat başlığın yanına yazılır.
        if (_time!.Visibility != Visibility.Visible && (width >= WideWidth || _alwaysShowsTime))
        {
            _inlineTime = Detail(width >= WideWidth && Event.Location is { } place ? $"  {EventText.Hours(Event)} · {place}" : $"  {EventText.Hours(Event)}");
            _text.Inlines.Add(_inlineTime);
        }

        var lines = (FrameworkElement)_text.Parent;
        lines.VerticalAlignment = isLow ? VerticalAlignment.Center : VerticalAlignment.Top;
        lines.Margin = new Thickness(0, isLow ? 0 : TextTop, 0, 0);
    }

    /// <returns>Satırın tuttuğu yükseklik; sığmadıysa 0.</returns>
    private static double Show(TextBlock line, bool isWanted, double left, double right, double room)
    {
        line.Visibility = Visibility.Visible;
        line.Margin = new Thickness(left, 0, right, 0);
        line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var fits = isWanted && line.DesiredSize.Height <= room;
        line.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
        return fits ? line.DesiredSize.Height : 0;
    }

    private static TextBlock Below(string text)
    {
        var line = new TextBlock { Text = text, FontSize = 12, Opacity = 0.85, TextTrimming = TextTrimming.CharacterEllipsis };
        line.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        return line;
    }

    /// <summary>Odaklanabilir ve tıklanabilir yapar; kilitli panel bunu kullanmaz.</summary>
    public void MakeInteractive(bool isSelected)
    {
        Focusable = true;
        Cursor = Cursors.Hand;
        SetResourceReference(FocusVisualStyleProperty, "FocusRing");
        if (isSelected)
        {
            // Çerçeve içeriği oynatmasın.
            BorderThickness = _bar is null ? new Thickness(5, 2, 2, 2) : new Thickness(2);
            if (_bar is not null)
            {
                ((FrameworkElement)Child).Margin = new Thickness(-2);
            }

            SetResourceReference(BorderBrushProperty, "Accent");
        }
    }

    public void ShowTimeBeforeTitle() => _text.Inlines.InsertBefore(
        _text.Inlines.FirstInline, Detail($"{Event.Start.ToString("HH:mm", L.Culture)} "));

    /// <summary>Sürüklenirken saat, sığmasa da başlığın yanında görünür.</summary>
    public void AlwaysShowTime()
    {
        _alwaysShowsTime = true;
        if (_bar is null)
        {
            _text.Inlines.Add(Detail($"  {EventText.Hours(Event)}"));
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Focusable && e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            Activated?.Invoke(Event);
        }
        else if (Focusable && e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            DeleteRequested?.Invoke(Event);
        }
    }

    protected override AutomationPeer? OnCreateAutomationPeer() => Focusable ? new Peer(this) : base.OnCreateAutomationPeer();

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
