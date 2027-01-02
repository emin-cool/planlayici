using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>
/// Saatli takvim; <see cref="Days"/> kaç gün verirse o kadar sütun çizer (hafta ya da tek gün).
/// Pencerede 24 saat kaydırılır; <see cref="FitToHeight"/> ile masaüstünde 08–22 aralığı sığdırılır
/// ve aralık dışındaki kayıtlar ayrı satırlarda gösterilir; düzenlerken orada da 24 saat kaydırılır. <see cref="IsInteractive"/> seçme, sürükleme
/// ve yeniden boyutlandırmayı açar.
/// </summary>
public sealed class WeekView : Grid
{
    private const int FirstVisibleHour = 8;
    private const int LastVisibleHour = 22;
    private const double WeekHourHeight = 60;
    private const double DayHourHeight = 72;
    private const double ScrollBarWidth = 10;
    private const double AllDayRowHeight = 26;
    private const int MaxAllDayRows = 3;
    private const double AutoScrollEdge = 24;

    public static readonly DependencyProperty DaysProperty = DependencyProperty.Register(
        nameof(Days), typeof(IReadOnlyList<DateOnly>), typeof(WeekView), new PropertyMetadata(null, OnChanged));

    public static readonly DependencyProperty TodayProperty = DependencyProperty.Register(
        nameof(Today), typeof(DateOnly), typeof(WeekView), new PropertyMetadata(default(DateOnly), OnChanged));

    public static readonly DependencyProperty EventsProperty = DependencyProperty.Register(
        nameof(Events), typeof(IReadOnlyList<CalendarEvent>), typeof(WeekView), new PropertyMetadata(null, OnChanged));

    public static readonly DependencyProperty EmptyBeforeProperty = DependencyProperty.Register(
        nameof(EmptyBefore), typeof(DateOnly?), typeof(WeekView), new PropertyMetadata(null, OnChanged));

    public static readonly DependencyProperty NowProperty = DependencyProperty.Register(
        nameof(Now), typeof(DateTime?), typeof(WeekView),
        new PropertyMetadata(null, (sender, e) => ((WeekView)sender)._hours.Now = (DateTime?)e.NewValue));

    public static readonly DependencyProperty SelectedProperty = DependencyProperty.Register(
        nameof(Selected), typeof(CalendarEvent), typeof(WeekView), new PropertyMetadata(null, OnSelectedChanged));

    public static readonly DependencyProperty IsInteractiveProperty = DependencyProperty.Register(
        nameof(IsInteractive), typeof(bool), typeof(WeekView), new PropertyMetadata(false, OnInteractiveChanged));

    private static readonly DependencyProperty TodayTintProperty = DependencyProperty.Register(
        "TodayTint", typeof(Brush), typeof(WeekView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty WeekendTintProperty = DependencyProperty.Register(
        "WeekendTint", typeof(Brush), typeof(WeekView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly UniformGrid _header = NewDayRow();
    private readonly Grid _allDay = new();
    private readonly ScrollViewer _allDayScroll;
    private readonly UniformGrid _earlier = NewDayRow();
    private readonly UniformGrid _later = NewDayRow();
    private readonly WeekHoursPanel _hours = new();
    private readonly ScrollViewer _scroll = new() { Focusable = true };
    private DragState? _drag;

    public WeekView()
    {
        foreach (var row in new[] { _header, _earlier, _later })
        {
            row.SetResourceReference(EffectProperty, GlassLook.GroupHaloKey);
        }

        SetResourceReference(TodayTintProperty, "Accent");
        SetResourceReference(WeekendTintProperty, "TextPrimary");
        _allDayScroll = new ScrollViewer
        {
            Content = _allDay,
            Focusable = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = MaxAllDayRows * AllDayRowHeight + 4,
        };
        _scroll.Content = _hours;
        AutomationProperties.SetName(_scroll, L.T("Takvim saatleri"));

        UIElement[] rows = [_header, _allDayScroll, _earlier, _scroll, _later];
        for (var i = 0; i < rows.Length; i++)
        {
            RowDefinitions.Add(new RowDefinition { Height = rows[i] == _scroll ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            SetRow(rows[i], i);
            Children.Add(rows[i]);
        }

        Loaded += (_, _) =>
        {
            Rebuild();
            ScrollToFirstHour();
        };
        _scroll.SizeChanged += (_, e) =>
        {
            if (FitToHeight && IsInteractive && e.HeightChanged)
            {
                Rebuild();
            }
        };
        IsVisibleChanged += (_, _) => Rebuild();
        _hours.MouseLeftButtonDown += Press;
        _hours.MouseMove += Drag;
        _hours.MouseLeftButtonUp += Release;
        _hours.LostMouseCapture += (_, _) => CancelDrag();
        ContextMenuOpening += OpenMenu;
    }

    public event Action<CalendarEvent>? EventActivated;
    public event Action<CalendarEvent, DateTime, DateTime>? EventMoved;
    public event Action<DateTime, DateTime>? RangeRequested;
    public event Action<DateOnly>? DayRequested;
    public event Action<CalendarEvent>? CopyRequested;
    public event Action<CalendarEvent>? DeleteRequested;
    public event Action<CalendarEvent, EventColor>? ColorRequested;
    public event Action<DateTime>? PasteRequested;

    private enum DragKind
    {
        Move,
        ResizeStart,
        ResizeEnd,
        Create,
    }

    public IReadOnlyList<DateOnly>? Days
    {
        get => (IReadOnlyList<DateOnly>?)GetValue(DaysProperty);
        set => SetValue(DaysProperty, value);
    }

    public DateOnly Today
    {
        get => (DateOnly)GetValue(TodayProperty);
        set => SetValue(TodayProperty, value);
    }

    /// <summary>Bugünün sütunundaki çizginin saati.</summary>
    public DateTime? Now
    {
        get => (DateTime?)GetValue(NowProperty);
        set => SetValue(NowProperty, value);
    }

    public IReadOnlyList<CalendarEvent>? Events
    {
        get => (IReadOnlyList<CalendarEvent>?)GetValue(EventsProperty);
        set => SetValue(EventsProperty, value);
    }

    /// <summary>Bu günden önceki sütunlar yerinde kalır, etkinlikleri çizilmez.</summary>
    public DateOnly? EmptyBefore
    {
        get => (DateOnly?)GetValue(EmptyBeforeProperty);
        set => SetValue(EmptyBeforeProperty, value);
    }

    public CalendarEvent? Selected
    {
        get => (CalendarEvent?)GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    /// <summary>Sağ tık menüsü açılırken sorulur: kopyalanmış etkinlik var mı?</summary>
    public Func<bool>? CanPaste { get; set; }

    public bool FitToHeight { get; set; }

    /// <summary>Boş saate tek tıklama da etkinlik açar; kapalıyken çift tıklama gerekir.</summary>
    public bool ClickCreates { get; set; }

    public bool IsInteractive
    {
        get => (bool)GetValue(IsInteractiveProperty);
        set => SetValue(IsInteractiveProperty, value);
    }

    /// <summary>Masaüstünde düzenlerken 14 saat ekrana sığar, kalanına kaydırarak ulaşılır.</summary>
    private double FittedHourHeight =>
        Math.Max(24, (_scroll.ActualHeight - WeekHoursPanel.VerticalInset) / (LastVisibleHour - FirstVisibleHour));

    /// <summary>Süren sürüklemeyi değişiklik yapmadan bırakır; sürükleme yoksa false.</summary>
    public bool CancelDrag()
    {
        if (_drag is not { } drag)
        {
            return false;
        }

        _drag = null;
        _hours.ReleaseMouseCapture();
        if (drag.Preview is not null)
        {
            RebuildHours();
        }

        return true;
    }

    public void FocusCalendar() => _scroll.Focus();

    /// <summary>Metin ya da kenar üzerinden de olsa tıklanan etkinlik kutusu.</summary>
    internal static EventBlock? FindBlock(object source)
    {
        for (var element = source as DependencyObject; element is not null;)
        {
            if (element is EventBlock block)
            {
                return block;
            }

            element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        }

        return null;
    }

    internal static bool IsDrag(Point from, Point to) =>
        Math.Abs(to.X - from.X) >= SystemParameters.MinimumHorizontalDragDistance
        || Math.Abs(to.Y - from.Y) >= SystemParameters.MinimumVerticalDragDistance;

    /// <summary>Bugünün sütunu belli belirsiz renkli, hafta sonu çok hafif açıktır. Masaüstü panelinde zemin boş kalır.</summary>
    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        if (FitToHeight || Days is not { Count: > 1 } days)
        {
            return;
        }

        var top = _header.ActualHeight;
        var width = Math.Max(0, ActualWidth - WeekHoursPanel.GutterWidth - ScrollBarWidth) / days.Count;
        foreach (var (index, day) in days.Index())
        {
            var isToday = day == Today;
            if (!isToday && day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                continue;
            }

            drawing.PushOpacity(isToday ? 0.06 : 0.025);
            drawing.DrawRectangle(
                (Brush)GetValue(isToday ? TodayTintProperty : WeekendTintProperty), null,
                new Rect(WeekHoursPanel.GutterWidth + (index * width), top, width, Math.Max(0, ActualHeight - top)));
            drawing.Pop();
        }
    }

    private static UniformGrid NewDayRow() => new() { Rows = 1 };

    private static void OnChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((WeekView)sender).Rebuild();

    private static void OnSelectedChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var view = (WeekView)sender;
        view.Rebuild();
        if (view._hours.Blocks.FirstOrDefault(b => b.Event.IsSameAs(view.Selected)) is { } block && !view.IsHeadVisible(block))
        {
            block.BringIntoView();
        }
    }

    /// <summary>Basılan etkinliğin başı zaten görünüyorsa ızgara yerinden oynamaz.</summary>
    private bool IsHeadVisible(EventBlock block)
    {
        _scroll.UpdateLayout();
        var top = _hours.TopOf(block.Placement!) - _scroll.VerticalOffset;
        return top >= 0 && top + Math.Min(40, block.ActualHeight) <= _scroll.ViewportHeight;
    }

    private static void OnInteractiveChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var view = (WeekView)sender;
        view.Rebuild();
        view.ScrollToFirstHour();
    }

    private void ScrollToFirstHour()
    {
        if (_hours.HourHeight is not null)
        {
            // Yeni yükseklik ölçülmeden verilen konum eskisine göre kırpılır.
            _scroll.UpdateLayout();
            _scroll.ScrollToVerticalOffset(_hours.OffsetOfHour(FirstVisibleHour) + (FitToHeight ? WeekHoursPanel.VerticalInset / 2 : 0));
        }
    }

    private void Rebuild()
    {
        if (!IsLoaded || !IsVisible || Days is not { Count: > 0 and <= 7 } days)
        {
            return;
        }

        CancelDrag();
        var fits = FitToHeight && !IsInteractive;
        var hourHeight = fits ? (double?)null
            : FitToHeight ? FittedHourHeight
            : days.Count == 1 ? DayHourHeight : WeekHourHeight;
        if (_hours.HourHeight is { } old && hourHeight is { } current && old != current)
        {
            // Hafta ile gün arasında geçince aynı saat üstte kalsın.
            _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset * current / old);
        }

        InvalidateVisual();
        _hours.IsPlain = FitToHeight;
        _hours.Days = days;
        _hours.StartHour = fits ? FirstVisibleHour : 0;
        _hours.EndHour = fits ? LastVisibleHour : 24;
        _hours.HourHeight = hourHeight;
        _scroll.VerticalScrollBarVisibility = fits ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Visible;

        var margin = new Thickness(WeekHoursPanel.GutterWidth, 0, fits ? 0 : ScrollBarWidth, 0);
        foreach (var row in new[] { _header, _earlier, _later })
        {
            row.Columns = days.Count;
            row.Margin = margin;
            row.Children.Clear();
        }

        foreach (var day in days)
        {
            _header.Children.Add(CreateDayHeader(day, day == Today));

            var placements = DayLayout.Arrange(day < EmptyBefore ? [] : Events ?? [], day);
            _earlier.Children.Add(CreateOutsideMarker(placements.Where(IsEarlier).ToList(), "↑", L.T("08:00 öncesi")));
            _later.Children.Add(CreateOutsideMarker(placements.Where(IsLater).ToList(), "↓", L.T("22:00 sonrası")));
        }

        RebuildAllDay(days, margin);
        RebuildHours();
    }

    private bool IsEarlier(EventPlacement placement) => placement.EndMinute <= _hours.StartHour * 60;

    private bool IsLater(EventPlacement placement) => placement.StartMinute >= _hours.EndHour * 60;

    private void RebuildHours()
    {
        // Sürüklenen etkinlik yeni yerinde, çakışma sütunlarıyla birlikte önizlenir.
        var events = (Events ?? []).Where(e => _drag?.Preview is null || !e.IsSameAs(_drag.Item)).ToList();
        if (_drag?.Preview is { } preview)
        {
            events.Add(preview);
        }

        var blocks = new List<EventBlock>();
        foreach (var day in _hours.Days)
        {
            // Boş sütunda da sürüklenen kayıt görünür.
            var shown = day < EmptyBefore ? events.Where(e => ReferenceEquals(e, _drag?.Preview)) : events;
            foreach (var placement in DayLayout.Arrange(shown, day).Where(p => !IsEarlier(p) && !IsLater(p)))
            {
                var isPreview = ReferenceEquals(placement.Event, _drag?.Preview);
                var block = new EventBlock(placement.Event, placement, isPlain: FitToHeight);
                if (IsInteractive)
                {
                    block.MakeInteractive(isPreview || placement.Event.IsSameAs(Selected));
                    block.Activated += e => EventActivated?.Invoke(e);
                    block.DeleteRequested += e => DeleteRequested?.Invoke(e);
                }

                if (isPreview)
                {
                    block.AlwaysShowTime();
                }

                if (_hours.HourHeight is { } height)
                {
                    // 15 dakikalık kutu 13–16 DIP yüksektir; yazı ona göre küçülür.
                    var minutes = placement.EndMinute - placement.StartMinute;
                    block.TextSize = Math.Clamp((minutes / 60.0 * height - 2) * 0.8, 9, 14);
                }

                blocks.Add(block);
            }
        }

        _hours.Replace(blocks);
    }

    private void RebuildAllDay(IReadOnlyList<DateOnly> days, Thickness margin)
    {
        _allDay.Children.Clear();
        _allDay.ColumnDefinitions.Clear();
        _allDay.RowDefinitions.Clear();
        var empty = days.Count(d => d < EmptyBefore);
        var placements = AllDayLayout.Arrange(Events ?? [], days.Skip(empty).ToList());
        _allDayScroll.Visibility = placements.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (placements.Count == 0)
        {
            return;
        }

        var rows = placements.Max(p => p.Lane) + 1;

        // Kaydırma çubuğu çıkınca sütunlar saat ızgarasıyla hizalı kalsın.
        _allDay.Margin = new Thickness(0, 0, rows > MaxAllDayRows ? 0 : margin.Right, 4);
        _allDay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(margin.Left) });
        foreach (var _ in days)
        {
            _allDay.ColumnDefinitions.Add(new ColumnDefinition());
        }

        for (var i = 0; i < rows; i++)
        {
            _allDay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(AllDayRowHeight) });
        }

        var label = new TextBlock { Text = L.T("Tam gün"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        label.SetResourceReference(EffectProperty, GlassLook.HaloKey);
        _allDay.Children.Add(label);

        foreach (var placement in placements)
        {
            var block = new EventBlock(placement.Event, isPlain: FitToHeight) { Margin = new Thickness(4, 0, 4, 2) };
            if (IsInteractive)
            {
                block.MakeInteractive(placement.Event.IsSameAs(Selected));
                block.Activated += e => EventActivated?.Invoke(e);
                block.DeleteRequested += e => DeleteRequested?.Invoke(e);
                block.MouseLeftButtonUp += (_, _) => EventActivated?.Invoke(placement.Event);
            }

            SetRow(block, placement.Lane);
            SetColumn(block, placement.Column + empty + 1);
            SetColumnSpan(block, placement.ColumnCount);
            _allDay.Children.Add(block);
        }
    }

    private void Press(object sender, MouseButtonEventArgs e)
    {
        var position = e.GetPosition(_hours);
        if (!IsInteractive || _hours.DayIndexAt(position.X) is not { } dayIndex)
        {
            return;
        }

        var block = FindBlock(e.OriginalSource);
        if (block is null && e.ClickCount == 2 && !ClickCreates)
        {
            RequestHourAt(dayIndex, position.Y);
            e.Handled = true;
            return;
        }

        _drag = new DragState(block?.Event, block is null ? DragKind.Create : KindAt(block, position.Y), position, dayIndex);
        if (block is null)
        {
            _scroll.Focus();
        }
        else
        {
            block.Focus();
        }

        _hours.CaptureMouse();
        e.Handled = true;
    }

    private void Drag(object sender, MouseEventArgs e)
    {
        var position = e.GetPosition(_hours);
        if (_drag is not { } drag)
        {
            if (IsInteractive && FindBlock(e.OriginalSource) is { } hovered)
            {
                hovered.Cursor = KindAt(hovered, position.Y) == DragKind.Move ? Cursors.Hand : Cursors.SizeNS;
            }

            return;
        }

        if (drag.Preview is null && !IsDrag(drag.Origin, position))
        {
            return;
        }

        ScrollNearEdge(e.GetPosition(_scroll).Y);
        var minutes = _hours.MinuteAt(position.Y) - _hours.MinuteAt(drag.Origin.Y);
        var (start, end) = drag.Kind switch
        {
            DragKind.Move => EventDrag.Move(
                drag.Item!, (_hours.DayIndexAt(position.X) ?? drag.DayIndex) - drag.DayIndex, minutes),
            DragKind.ResizeStart => EventDrag.ResizeStart(drag.Item!, minutes),
            DragKind.ResizeEnd => EventDrag.ResizeEnd(drag.Item!, minutes),
            _ => EventDrag.Range(
                _hours.Days[drag.DayIndex], _hours.MinuteAt(drag.Origin.Y), _hours.MinuteAt(position.Y)),
        };

        if (drag.Preview is { } shown && (shown.Start, shown.End) == (start, end))
        {
            return;
        }

        drag.Preview = drag.Item?.MovedTo(start, end)
            ?? new CalendarEvent(Guid.Empty, L.T("Yeni etkinlik"), start, end, EventColor.Sage);
        RebuildHours();
    }

    private void Release(object sender, MouseButtonEventArgs e)
    {
        if (_drag is not { } drag)
        {
            return;
        }

        // Önizleme önce kalkar: seri sorusunda vazgeçilirse etkinlik eski yerindedir.
        CancelDrag();
        if (drag.Preview is { } result)
        {
            if (drag.Item is { } item)
            {
                EventMoved?.Invoke(item, result.Start, result.End);
            }
            else
            {
                RangeRequested?.Invoke(result.Start, result.End);
            }
        }
        else if (drag.Item is { } item)
        {
            EventActivated?.Invoke(item);
        }
        else if (ClickCreates)
        {
            RequestHourAt(drag.DayIndex, drag.Origin.Y);
        }
    }

    private void RequestHourAt(int dayIndex, double y)
    {
        var (start, end) = HourAt(dayIndex, y);
        RangeRequested?.Invoke(start, end);
    }

    /// <summary>Tıklanan yarım saatten başlayan bir saat.</summary>
    private (DateTime Start, DateTime End) HourAt(int dayIndex, double y)
    {
        var minute = Math.Floor(_hours.MinuteAt(y) / 30) * 30;
        return EventDrag.Range(_hours.Days[dayIndex], minute, minute + 60);
    }

    /// <summary>Etkinlikte "Kopyala", "Sil" ve renkler, saat ızgarasında "Yapıştır". Kilitli panelde menü yoktur.</summary>
    private void OpenMenu(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if (!IsInteractive || _drag is not null)
        {
            return;
        }

        // Klavyeden açılınca konum yoktur; yalnız odaktaki etkinlik kopyalanır.
        var position = Mouse.GetPosition(_hours);
        var isInHours = e.CursorLeft >= 0 && _scroll.IsMouseOver;
        DateTime? start = isInHours && _hours.DayIndexAt(position.X) is { } day ? HourAt(day, position.Y).Start : null;
        EventMenu.Open(
            FindBlock(e.OriginalSource),
            CanPaste?.Invoke() == true,
            item => CopyRequested?.Invoke(item),
            item => DeleteRequested?.Invoke(item),
            (item, color) => ColorRequested?.Invoke(item, color),
            start is { } at ? () => PasteRequested?.Invoke(at) : null);
    }

    /// <summary>Kutunun üst ve alt kenarı süreyi değiştirir; gece yarısında kesilen kenar değiştirmez.</summary>
    private DragKind KindAt(EventBlock block, double y)
    {
        var top = _hours.TopOf(block.Placement!);
        var height = block.ActualHeight;
        var edge = Math.Min(8, height / 3);
        var midnight = block.Placement!.Day.ToDateTime(TimeOnly.MinValue);
        if (y >= top + height - edge && block.Event.End <= midnight.AddDays(1))
        {
            return DragKind.ResizeEnd;
        }

        return y <= top + edge && block.Event.Start >= midnight ? DragKind.ResizeStart : DragKind.Move;
    }

    private void ScrollNearEdge(double y)
    {
        if (y < AutoScrollEdge)
        {
            _scroll.LineUp();
        }
        else if (y > _scroll.ViewportHeight - AutoScrollEdge)
        {
            _scroll.LineDown();
        }
    }

    private FrameworkElement CreateDayHeader(DateOnly day, bool isToday)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Height = 44,
        };

        var name = new TextBlock
        {
            Text = day.ToString("ddd", L.Culture),
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var fullName = day.ToString(L.T("d MMMM dddd"), L.Culture) + (isToday ? L.T(", bugün") : "");
        name.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        name.SetResourceReference(EffectProperty, GlassLook.HaloKey);
        AutomationProperties.SetName(name, fullName);

        var number = new TextBlock
        {
            Text = day.Day.ToString(L.Culture),
            FontSize = 16,
            FontWeight = isToday ? FontWeights.SemiBold : FontWeights.Normal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        number.SetResourceReference(TextBlock.ForegroundProperty, isToday ? "OnAccent" : "TextPrimary");

        var badge = new Border
        {
            Margin = new Thickness(isToday ? 6 : 5, 0, 0, 0),
            MinWidth = isToday ? 32 : 0,
            Height = 32,
            CornerRadius = new CornerRadius(16),
            VerticalAlignment = VerticalAlignment.Center,
            Child = number,
        };
        if (isToday)
        {
            badge.SetResourceReference(Border.BackgroundProperty, "Accent");
        }
        else
        {
            number.SetResourceReference(EffectProperty, GlassLook.HaloKey);
        }

        row.Children.Add(name);
        row.Children.Add(badge);
        if (!IsInteractive || FitToHeight || Days!.Count == 1)
        {
            return row;
        }

        // Dar sütunda ad ile sayı kırpılmak yerine birlikte küçülür.
        var button = new Button
        {
            Content = new Viewbox { Child = row, StretchDirection = StretchDirection.DownOnly },
            HorizontalAlignment = HorizontalAlignment.Center,
            ToolTip = L.T("Günü aç"),
        };
        button.SetResourceReference(StyleProperty, "PlainButton");
        button.Padding = new Thickness(2, 0, 2, 0);
        AutomationProperties.SetName(button, fullName + L.T(", günü aç"));
        button.Click += (_, _) => DayRequested?.Invoke(day);
        return button;
    }

    private static FrameworkElement CreateOutsideMarker(List<EventPlacement> hidden, string arrow, string where)
    {
        if (hidden.Count == 0)
        {
            return new Border();
        }

        var descriptions = string.Join(Environment.NewLine, hidden.Select(p => EventText.Describe(p.Event)));
        var marker = new TextBlock
        {
            Text = hidden.Count == 1
                ? $"{arrow} {hidden[0].Event.Start:HH:mm} {hidden[0].Event.Title}"
                : L.F($"{arrow} {hidden.Count} kayıt"),
            FontSize = 13,
            Margin = new Thickness(6, 2, 6, 4),
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = descriptions,
        };
        marker.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        marker.SetResourceReference(EffectProperty, GlassLook.HaloKey);
        AutomationProperties.SetName(marker, $"{where}: {descriptions}");
        return marker;
    }

    /// <summary>Basılı tutulan etkinlik ya da boş alan. Önizleme, eşik aşılınca oluşur.</summary>
    private sealed class DragState(CalendarEvent? item, DragKind kind, Point origin, int dayIndex)
    {
        public CalendarEvent? Item { get; } = item;
        public DragKind Kind { get; } = kind;
        public Point Origin { get; } = origin;
        public int DayIndex { get; } = dayIndex;
        public CalendarEvent? Preview { get; set; }
    }
}
