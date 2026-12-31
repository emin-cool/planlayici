using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Mac;

/// <summary>Ay görünümü. Etkinlik başka güne sürüklenebilir; sığmayanlar "+N daha" ile gün görünümüne götürür.</summary>
public sealed class MonthView : Grid
{
    private const double ChipHeight = 24;
    private const double DayNumberHeight = 32;

    public static readonly StyledProperty<IReadOnlyList<DateOnly>?> DaysProperty = AvaloniaProperty.Register<MonthView, IReadOnlyList<DateOnly>?>(nameof(Days));
    public static readonly StyledProperty<DateOnly> DateProperty = AvaloniaProperty.Register<MonthView, DateOnly>(nameof(Date));
    public static readonly StyledProperty<DateOnly> TodayProperty = AvaloniaProperty.Register<MonthView, DateOnly>(nameof(Today));
    public static readonly StyledProperty<IReadOnlyList<CalendarEvent>?> EventsProperty = AvaloniaProperty.Register<MonthView, IReadOnlyList<CalendarEvent>?>(nameof(Events));
    public static readonly StyledProperty<CalendarEvent?> SelectedProperty = AvaloniaProperty.Register<MonthView, CalendarEvent?>(nameof(Selected));

    private readonly UniformGrid _names = new() { Rows = 1, Columns = 7 };
    private readonly UniformGrid _cells = new() { Columns = 7, Background = Brushes.Transparent };
    private IPointer? _pointer;
    private EventBlock? _pressed;
    private DateOnly _pressedDay;
    private Point _origin;
    private int? _target;

    public MonthView()
    {
        RowDefinitions = new RowDefinitions("Auto,*");
        SetRow(_cells, 1);
        Children.AddRange([_names, _cells]);
        _cells.SizeChanged += (_, _) => Rebuild();
        _cells.PointerPressed += Press;
        _cells.PointerMoved += Drag;
        _cells.PointerReleased += Release;
        _cells.PointerCaptureLost += (_, _) => CancelDrag();
        _cells.DoubleTapped += (_, e) =>
        {
            if (EventBlock.Find(e.Source) is null && CellAt(e.GetPosition(_cells)) is { } cell)
            {
                var start = Days![cell].ToDateTime(new TimeOnly(9, 0));
                RangeRequested?.Invoke(start, start.AddHours(1));
            }
        };
        _cells.ContextRequested += OpenMenu;
    }

    public event Action<CalendarEvent>? EventActivated;
    public event Action<CalendarEvent, DateTime, DateTime>? EventMoved;
    public event Action<DateTime, DateTime>? RangeRequested;
    public event Action<DateOnly>? DayRequested;
    public event Action<CalendarEvent>? CopyRequested;
    public event Action<CalendarEvent>? DeleteRequested;
    public event Action<CalendarEvent, EventColor>? ColorRequested;
    public event Action<DateOnly>? PasteRequested;

    /// <summary>Sağ tık menüsü açılırken sorulur: kopyalanmış etkinlik var mı?</summary>
    public Func<bool>? CanPaste { get; set; }

    public IReadOnlyList<DateOnly>? Days
    {
        get => GetValue(DaysProperty);
        set => SetValue(DaysProperty, value);
    }

    public DateOnly Date
    {
        get => GetValue(DateProperty);
        set => SetValue(DateProperty, value);
    }

    public DateOnly Today
    {
        get => GetValue(TodayProperty);
        set => SetValue(TodayProperty, value);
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

    /// <summary>Süren sürüklemeyi bırakır; sürükleme yoksa false.</summary>
    public bool CancelDrag()
    {
        if (_pressed is null)
        {
            return false;
        }

        _pressed = null;
        Highlight(null);
        _pointer?.Capture(null);
        return true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DaysProperty || change.Property == DateProperty || change.Property == TodayProperty
            || change.Property == EventsProperty || change.Property == SelectedProperty || change.Property == IsVisibleProperty)
        {
            Rebuild();
        }
    }

    private void Rebuild()
    {
        // Görünmezken çizilmez; hafta ve gün görünümünün günleri de aynı bağdan gelir.
        if (!IsVisible || Days is not { Count: >= 28 } days)
        {
            return;
        }

        CancelDrag();
        _names.Children.Clear();
        _cells.Children.Clear();
        foreach (var day in days.Take(7))
        {
            _names.Children.Add(new TextBlock
            {
                Text = day.ToString("ddd", L.Culture),
                Margin = new Thickness(0, 0, 0, 8),
                HorizontalAlignment = HorizontalAlignment.Center,
            });
        }

        var rows = days.Count / 7;
        var room = (int)Math.Max(0, (_cells.Bounds.Height / rows - DayNumberHeight - 2) / ChipHeight);
        _cells.Rows = rows;
        _cells.Children.AddRange(days.Select(day => CreateCell(day, room)));
    }

    private Border CreateCell(DateOnly day, int room)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        var events = (Events ?? [])
            .Where(e => e.Start < midnight.AddDays(1) && e.End > midnight)
            .OrderByDescending(e => e.IsAllDay)
            .ThenBy(e => e.Start)
            .ToList();
        var number = new Button
        {
            Content = day.Day.ToString(L.Culture),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(4, 2, 0, 2),
        }.Class(day == Today ? "MarkedDayButton" : "PlainButton");
        if (day != Today && day.Month != Date.Month)
        {
            number.Use(Button.ForegroundProperty, "TextSecondary");
        }

        AutomationProperties.SetName(
            number, day.ToString(L.T("d MMMM dddd"), L.Culture) + (day == Today ? L.T(", bugün") : "") + L.T(", günü aç"));
        number.Click += (_, _) => DayRequested?.Invoke(day);

        var list = new StackPanel { Children = { number } };
        var shown = events.Count <= room ? events.Count : Math.Max(0, room - 1);
        foreach (var item in events.Take(shown))
        {
            var chip = new EventBlock(item, item.IsSameAs(Selected)) { Height = ChipHeight - 2, Margin = new Thickness(4, 0, 4, 2) };
            if (!item.IsAllDay && item.Start >= midnight)
            {
                chip.ShowTimeBeforeTitle();
            }

            chip.Activated += e => EventActivated?.Invoke(e);
            chip.DeleteRequested += e => DeleteRequested?.Invoke(e);
            list.Children.Add(chip);
        }

        if (shown < events.Count)
        {
            var more = new Button
            {
                Content = shown == 0 ? L.F($"{events.Count} kayıt") : L.F($"+{events.Count - shown} daha"),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(4, 0, 0, 0),
                MinHeight = 0,
                Height = ChipHeight - 2,
            }.Class("PlainButton");
            ToolTip.SetTip(more, string.Join(Environment.NewLine, events.Skip(shown).Select(EventText.Describe)));
            more.Click += (_, _) => DayRequested?.Invoke(day);
            list.Children.Add(more);
        }

        return new Border { BorderThickness = new Thickness(0, 1, 1, 0), Child = list, ClipToBounds = true, Background = Brushes.Transparent }
            .Use(Border.BorderBrushProperty, "GridLine");
    }

    private void Press(object? sender, PointerPressedEventArgs e)
    {
        var position = e.GetPosition(_cells);
        if (CellAt(position) is { } cell && EventBlock.Find(e.Source) is { } block
            && e.GetCurrentPoint(_cells).Properties.IsLeftButtonPressed)
        {
            (_pressed, _pressedDay, _origin, _pointer) = (block, Days![cell], position, e.Pointer);
            block.Focus();
            e.Pointer.Capture(_cells);
            e.Handled = true;
        }
    }

    private void Drag(object? sender, PointerEventArgs e)
    {
        var position = e.GetPosition(_cells);
        if (_pressed is not null && (_target is not null || EventBlock.IsDrag(_origin, position)))
        {
            Highlight(CellAt(position) ?? _target);
        }
    }

    private void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressed is not { } block)
        {
            return;
        }

        var target = _target;
        CancelDrag();
        if (target is { } cell)
        {
            var days = Days![cell].DayNumber - _pressedDay.DayNumber;
            EventMoved?.Invoke(block.Event, block.Event.Start.AddDays(days), block.Event.End.AddDays(days));
        }
        else
        {
            EventActivated?.Invoke(block.Event);
        }
    }

    private void OpenMenu(object? sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        if (_pressed is null)
        {
            DateOnly? day = e.TryGetPosition(_cells, out var position) && CellAt(position) is { } cell ? Days![cell] : null;
            EventMenu.Open(
                _cells,
                EventBlock.Find(e.Source),
                CanPaste?.Invoke() == true,
                item => CopyRequested?.Invoke(item),
                item => DeleteRequested?.Invoke(item),
                (item, color) => ColorRequested?.Invoke(item, color),
                day is { } on ? () => PasteRequested?.Invoke(on) : null);
        }
    }

    private void Highlight(int? cell)
    {
        if (_target is { } old && old < _cells.Children.Count)
        {
            ((Border)_cells.Children[old]).Background = Brushes.Transparent;
        }

        _target = cell;
        if (cell is { } current)
        {
            ((Border)_cells.Children[current]).Use(Border.BackgroundProperty, "SelectedBackground");
        }
    }

    private int? CellAt(Point position)
    {
        var size = _cells.Bounds.Size;
        if (position.X < 0 || position.Y < 0 || position.X >= size.Width || position.Y >= size.Height || _cells.Children.Count == 0)
        {
            return null;
        }

        var column = (int)(position.X / (size.Width / 7));
        var row = (int)(position.Y / (size.Height / _cells.Rows));
        return Math.Min(row * 7 + column, _cells.Children.Count - 1);
    }
}
