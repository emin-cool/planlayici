using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Planlayici.Core;

namespace Planlayici.Mac;

/// <summary>Saatli takvim; <see cref="Days"/> kaç gün verirse o kadar sütun çizer (hafta ya da tek gün).</summary>
public sealed class WeekView : Grid
{
    private const int FirstVisibleHour = 8;
    private const double WeekHourHeight = 60;
    private const double DayHourHeight = 72;
    private const double RightInset = 12;
    private const double AllDayRowHeight = 26;
    private const int MaxAllDayRows = 3;
    private const double AutoScrollEdge = 24;

    public static readonly StyledProperty<IReadOnlyList<DateOnly>?> DaysProperty = AvaloniaProperty.Register<WeekView, IReadOnlyList<DateOnly>?>(nameof(Days));
    public static readonly StyledProperty<DateOnly> TodayProperty = AvaloniaProperty.Register<WeekView, DateOnly>(nameof(Today));
    public static readonly StyledProperty<IReadOnlyList<CalendarEvent>?> EventsProperty = AvaloniaProperty.Register<WeekView, IReadOnlyList<CalendarEvent>?>(nameof(Events));
    public static readonly StyledProperty<DateTime?> NowProperty = AvaloniaProperty.Register<WeekView, DateTime?>(nameof(Now));
    public static readonly StyledProperty<CalendarEvent?> SelectedProperty = AvaloniaProperty.Register<WeekView, CalendarEvent?>(nameof(Selected));

    private readonly UniformGrid _header = new() { Rows = 1 };
    private readonly Grid _allDay = new();
    private readonly ScrollViewer _allDayScroll;
    private readonly WeekHoursPanel _hours = new() { Margin = new Thickness(0, 0, RightInset, 0) };
    private readonly ScrollViewer _scroll;
    private readonly Tints _tints;
    private DragState? _drag;
    private bool _placed;

    public WeekView()
    {
        _allDayScroll = new ScrollViewer { Content = _allDay, Focusable = false, MaxHeight = MaxAllDayRows * AllDayRowHeight + 4 };
        _scroll = new ScrollViewer { Content = _hours, Focusable = true, VerticalScrollBarVisibility = ScrollBarVisibility.Visible };
        AutomationProperties.SetName(_scroll, L.T("Takvim saatleri"));
        RowDefinitions = new RowDefinitions("Auto,Auto,*");
        SetRow(_allDayScroll, 1);
        SetRow(_scroll, 2);
        _tints = new Tints(this) { IsHitTestVisible = false }.Use(Tints.TodayProperty, "Accent").Use(Tints.WeekendProperty, "TextPrimary");
        SetRow(_tints, 1);
        SetRowSpan(_tints, 2);
        Children.AddRange([_tints, _header, _allDayScroll, _scroll]);

        _hours.PointerPressed += Press;
        _hours.PointerMoved += Drag;
        _hours.PointerReleased += Release;
        _hours.PointerCaptureLost += (_, _) => CancelDrag();
        _hours.DoubleTapped += (_, e) =>
        {
            var position = e.GetPosition(_hours);
            if (EventBlock.Find(e.Source) is null && _hours.DayIndexAt(position.X) is { } day)
            {
                var (start, end) = HourAt(day, position.Y);
                RangeRequested?.Invoke(start, end);
            }
        };
        ContextRequested += OpenMenu;
    }

    public event Action<CalendarEvent>? EventActivated;
    public event Action<CalendarEvent, DateTime, DateTime>? EventMoved;
    public event Action<DateTime, DateTime>? RangeRequested;
    public event Action<DateOnly>? DayRequested;
    public event Action<CalendarEvent>? CopyRequested;
    public event Action<CalendarEvent>? DeleteRequested;
    public event Action<CalendarEvent, EventColor>? ColorRequested;
    public event Action<DateTime>? PasteRequested;

    /// <summary>Sağ tık menüsü açılırken sorulur: kopyalanmış etkinlik var mı?</summary>
    public Func<bool>? CanPaste { get; set; }

    private enum DragKind
    {
        Move,
        ResizeStart,
        ResizeEnd,
        Create,
    }

    public IReadOnlyList<DateOnly>? Days
    {
        get => GetValue(DaysProperty);
        set => SetValue(DaysProperty, value);
    }

    public DateOnly Today
    {
        get => GetValue(TodayProperty);
        set => SetValue(TodayProperty, value);
    }

    /// <summary>Bugünün sütunundaki çizginin saati.</summary>
    public DateTime? Now
    {
        get => GetValue(NowProperty);
        set => SetValue(NowProperty, value);
    }

    public IReadOnlyList<CalendarEvent>? Events
    {
        get => GetValue(EventsProperty);
        set => SetValue(EventsProperty, value);
    }

    public CalendarEvent? Selected
    {
        get => GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    /// <summary>Süren sürüklemeyi değişiklik yapmadan bırakır; sürükleme yoksa false.</summary>
    public bool CancelDrag()
    {
        if (_drag is not { } drag)
        {
            return false;
        }

        _drag = null;
        drag.Pointer.Capture(null);
        if (drag.Preview is not null)
        {
            RebuildHours();
        }

        return true;
    }

    public void FocusCalendar() => _scroll.Focus();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == NowProperty)
        {
            _hours.Now = Now;
        }

        if (change.Property == DaysProperty || change.Property == TodayProperty || change.Property == EventsProperty
            || change.Property == SelectedProperty || change.Property == IsVisibleProperty)
        {
            Rebuild();
            if (change.Property == SelectedProperty)
            {
                Dispatcher.UIThread.Post(
                    () =>
                    {
                        if (_hours.Blocks.FirstOrDefault(b => b.Event.IsSameAs(Selected)) is { } block && !IsHeadVisible(block))
                        {
                            block.BringIntoView();
                        }
                    },
                    DispatcherPriority.Background);
            }
        }
    }

    /// <summary>Basılan etkinliğin başı zaten görünüyorsa ızgara yerinden oynamaz.</summary>
    private bool IsHeadVisible(EventBlock block)
    {
        var top = block.Bounds.Top - _scroll.Offset.Y;
        return top >= 0 && top + Math.Min(40, block.Bounds.Height) <= _scroll.Viewport.Height;
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var size = base.ArrangeOverride(arrangeSize);
        if (!_placed && _scroll.Extent.Height > _scroll.Viewport.Height && _scroll.Viewport.Height > 0)
        {
            _placed = true;
            _scroll.Offset = new Vector(0, _hours.OffsetOfHour(FirstVisibleHour));
        }

        return size;
    }

    private void Rebuild()
    {
        if (!IsVisible || Days is not { Count: > 0 and <= 7 } days)
        {
            return;
        }

        CancelDrag();
        var height = days.Count == 1 ? DayHourHeight : WeekHourHeight;
        if (_placed && height != _hours.HourHeight)
        {
            // Hafta ile gün arasında geçince aynı saat üstte kalsın.
            var offset = _scroll.Offset.Y * height / _hours.HourHeight;
            Dispatcher.UIThread.Post(() => _scroll.Offset = new Vector(0, offset), DispatcherPriority.Loaded);
        }

        _tints.InvalidateVisual();
        _hours.Days = days;
        _hours.HourHeight = height;
        _header.Columns = days.Count;
        _header.Margin = new Thickness(WeekHoursPanel.GutterWidth, 0, RightInset, 0);
        _header.Children.Clear();
        _header.Children.AddRange(days.Select(CreateDayHeader));
        RebuildAllDay(days);
        RebuildHours();
    }

    private void RebuildHours()
    {
        // Sürüklenen etkinlik yeni yerinde, çakışma sütunlarıyla birlikte önizlenir.
        var events = (Events ?? []).Where(e => _drag?.Preview is null || !e.IsSameAs(_drag.Item)).ToList();
        if (_drag?.Preview is { } preview)
        {
            events.Add(preview);
        }

        _hours.Replace(_hours.Days.SelectMany(day => DayLayout.Arrange(events, day)).Select(placement =>
        {
            var isPreview = ReferenceEquals(placement.Event, _drag?.Preview);
            var block = new EventBlock(placement.Event, isPreview || placement.Event.IsSameAs(Selected), placement, alwaysShowsTime: isPreview);
            block.Activated += e => EventActivated?.Invoke(e);
            block.DeleteRequested += e => DeleteRequested?.Invoke(e);

            // 15 dakikalık kutu 13–16 birim yüksektir; yazı ona göre küçülür.
            var minutes = placement.EndMinute - placement.StartMinute;
            block.TextSize = Math.Clamp((minutes / 60.0 * _hours.HourHeight - 2) * 0.8, 9, 14);
            return block;
        }).ToList());
    }

    /// <summary>Bugünün sütunu belli belirsiz renkli, hafta sonu çok hafif açıktır.</summary>
    private sealed class Tints(WeekView owner) : Control
    {
        public static readonly StyledProperty<IBrush?> TodayProperty = AvaloniaProperty.Register<Tints, IBrush?>("Today");
        public static readonly StyledProperty<IBrush?> WeekendProperty = AvaloniaProperty.Register<Tints, IBrush?>("Weekend");

        static Tints() => AffectsRender<Tints>(TodayProperty, WeekendProperty);

        public override void Render(DrawingContext drawing)
        {
            if (owner.Days is not { Count: > 1 } days)
            {
                return;
            }

            var width = Math.Max(0, Bounds.Width - WeekHoursPanel.GutterWidth - RightInset) / days.Count;
            foreach (var (index, day) in days.Index())
            {
                var isToday = day == owner.Today;
                if (isToday || day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                {
                    using (drawing.PushOpacity(isToday ? 0.06 : 0.025))
                    {
                        drawing.FillRectangle(
                            GetValue(isToday ? TodayProperty : WeekendProperty)!,
                            new Rect(WeekHoursPanel.GutterWidth + (index * width), 0, width, Bounds.Height));
                    }
                }
            }
        }
    }

    private void RebuildAllDay(IReadOnlyList<DateOnly> days)
    {
        _allDay.Children.Clear();
        var placements = AllDayLayout.Arrange(Events ?? [], days);
        _allDayScroll.IsVisible = placements.Count > 0;
        if (placements.Count == 0)
        {
            return;
        }

        _allDay.Margin = new Thickness(0, 0, RightInset, 4);
        _allDay.ColumnDefinitions = new ColumnDefinitions(
            $"{WeekHoursPanel.GutterWidth}," + string.Join(',', days.Select(_ => "*")));
        _allDay.RowDefinitions = new RowDefinitions(
            string.Join(',', Enumerable.Repeat(AllDayRowHeight, placements.Max(p => p.Lane) + 1)));
        _allDay.Children.Add(new TextBlock { Text = L.T("Tam gün"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center }
            .Use(TextBlock.ForegroundProperty, "TextSecondary"));
        foreach (var placement in placements)
        {
            var block = new EventBlock(placement.Event, placement.Event.IsSameAs(Selected)) { Margin = new Thickness(4, 0, 4, 2) };
            block.Activated += e => EventActivated?.Invoke(e);
            block.DeleteRequested += e => DeleteRequested?.Invoke(e);
            block.PointerReleased += (_, _) => EventActivated?.Invoke(placement.Event);
            SetRow(block, placement.Lane);
            SetColumn(block, placement.Column + 1);
            SetColumnSpan(block, placement.ColumnCount);
            _allDay.Children.Add(block);
        }
    }

    private void Press(object? sender, PointerPressedEventArgs e)
    {
        var position = e.GetPosition(_hours);
        if (!e.GetCurrentPoint(_hours).Properties.IsLeftButtonPressed || _hours.DayIndexAt(position.X) is not { } day)
        {
            return;
        }

        var block = EventBlock.Find(e.Source);
        _drag = new DragState(e.Pointer, block?.Event, block is null ? DragKind.Create : KindAt(block, position.Y), position, day);
        (block ?? (Control)_scroll).Focus();
        e.Pointer.Capture(_hours);
        e.Handled = true;
    }

    private void Drag(object? sender, PointerEventArgs e)
    {
        var position = e.GetPosition(_hours);
        if (_drag is not { } drag)
        {
            if (EventBlock.Find(e.Source) is { } hovered)
            {
                hovered.Cursor = new Cursor(KindAt(hovered, position.Y) == DragKind.Move ? StandardCursorType.Hand : StandardCursorType.SizeNorthSouth);
            }

            return;
        }

        if (drag.Preview is null && !EventBlock.IsDrag(drag.Origin, position))
        {
            return;
        }

        ScrollNearEdge(e.GetPosition(_scroll).Y);
        var minutes = _hours.MinuteAt(position.Y) - _hours.MinuteAt(drag.Origin.Y);
        var (start, end) = drag.Kind switch
        {
            DragKind.Move => EventDrag.Move(drag.Item!, (_hours.DayIndexAt(position.X) ?? drag.DayIndex) - drag.DayIndex, minutes),
            DragKind.ResizeStart => EventDrag.ResizeStart(drag.Item!, minutes),
            DragKind.ResizeEnd => EventDrag.ResizeEnd(drag.Item!, minutes),
            _ => EventDrag.Range(_hours.Days[drag.DayIndex], _hours.MinuteAt(drag.Origin.Y), _hours.MinuteAt(position.Y)),
        };
        if (drag.Preview is { } shown && (shown.Start, shown.End) == (start, end))
        {
            return;
        }

        drag.Preview = drag.Item?.MovedTo(start, end)
            ?? new CalendarEvent(Guid.Empty, L.T("Yeni etkinlik"), start, end, EventColor.Sage);
        RebuildHours();
    }

    private void Release(object? sender, PointerReleasedEventArgs e)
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
        else if (drag.Item is { } clicked)
        {
            EventActivated?.Invoke(clicked);
        }
    }

    /// <summary>Tıklanan yarım saatten başlayan bir saat.</summary>
    private (DateTime Start, DateTime End) HourAt(int dayIndex, double y)
    {
        var minute = Math.Floor(_hours.MinuteAt(y) / 30) * 30;
        return EventDrag.Range(_hours.Days[dayIndex], minute, minute + 60);
    }

    /// <summary>Etkinlikte "Kopyala", "Sil" ve renkler, saat ızgarasında "Yapıştır".</summary>
    private void OpenMenu(object? sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        if (_drag is not null)
        {
            return;
        }

        // Klavyeden açılınca konum yoktur; yalnız odaktaki etkinlik kopyalanır.
        DateTime? start = e.TryGetPosition(_scroll, out var shown) && new Rect(_scroll.Bounds.Size).Contains(shown)
            && e.TryGetPosition(_hours, out var position) && _hours.DayIndexAt(position.X) is { } day
            ? HourAt(day, position.Y).Start
            : null;
        EventMenu.Open(
            this,
            EventBlock.Find(e.Source),
            CanPaste?.Invoke() == true,
            item => CopyRequested?.Invoke(item),
            item => DeleteRequested?.Invoke(item),
            (item, color) => ColorRequested?.Invoke(item, color),
            start is { } at ? () => PasteRequested?.Invoke(at) : null);
    }

    /// <summary>Kutunun üst ve alt kenarı süreyi değiştirir; gece yarısında kesilen kenar değiştirmez.</summary>
    private static DragKind KindAt(EventBlock block, double y)
    {
        var edge = Math.Min(8, block.Bounds.Height / 3);
        var midnight = block.Placement!.Day.ToDateTime(TimeOnly.MinValue);
        if (y >= block.Bounds.Bottom - edge && block.Event.End <= midnight.AddDays(1))
        {
            return DragKind.ResizeEnd;
        }

        return y <= block.Bounds.Top + edge && block.Event.Start >= midnight ? DragKind.ResizeStart : DragKind.Move;
    }

    private void ScrollNearEdge(double y)
    {
        if (y < AutoScrollEdge)
        {
            _scroll.LineUp();
        }
        else if (y > _scroll.Viewport.Height - AutoScrollEdge)
        {
            _scroll.LineDown();
        }
    }

    private Control CreateDayHeader(DateOnly day)
    {
        var isToday = day == Today;
        var name = new TextBlock { Text = day.ToString("ddd", L.Culture), FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
        var number = new TextBlock
        {
            Text = day.Day.ToString(L.Culture),
            FontSize = 16,
            FontWeight = isToday ? FontWeight.SemiBold : FontWeight.Normal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        }.Use(TextBlock.ForegroundProperty, isToday ? "OnAccent" : "TextPrimary");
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
            badge.Use(Border.BackgroundProperty, "Accent");
        }

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Height = 44,
            Children = { name, badge },
        };
        if (Days!.Count == 1)
        {
            return row;
        }

        // Dar sütunda ad ile sayı kırpılmak yerine birlikte küçülür.
        var button = new Button
        {
            Content = new Viewbox { Child = row, StretchDirection = StretchDirection.DownOnly },
            HorizontalAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(2, 0),
        }.Class("PlainButton");
        ToolTip.SetTip(button, L.T("Günü aç"));
        AutomationProperties.SetName(
            button, day.ToString(L.T("d MMMM dddd"), L.Culture) + (isToday ? L.T(", bugün") : "") + L.T(", günü aç"));
        button.Click += (_, _) => DayRequested?.Invoke(day);
        return button;
    }

    /// <summary>Basılı tutulan etkinlik ya da boş alan. Önizleme, eşik aşılınca oluşur.</summary>
    private sealed class DragState(IPointer pointer, CalendarEvent? item, DragKind kind, Point origin, int dayIndex)
    {
        public IPointer Pointer { get; } = pointer;
        public CalendarEvent? Item { get; } = item;
        public DragKind Kind { get; } = kind;
        public Point Origin { get; } = origin;
        public int DayIndex { get; } = dayIndex;
        public CalendarEvent? Preview { get; set; }
    }
}
