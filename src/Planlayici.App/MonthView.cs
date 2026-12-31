using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Ay görünümü. Etkinlik başka güne sürüklenebilir; sığmayanlar "+N daha" ile gün görünümüne götürür.</summary>
public sealed class MonthView : Grid
{
    private const double ChipHeight = 24;
    private const double DayNumberHeight = 32;

    public static readonly DependencyProperty DaysProperty = DependencyProperty.Register(
        nameof(Days), typeof(IReadOnlyList<DateOnly>), typeof(MonthView), new PropertyMetadata(null, OnChanged));

    public static readonly DependencyProperty DateProperty = DependencyProperty.Register(
        nameof(Date), typeof(DateOnly), typeof(MonthView), new PropertyMetadata(default(DateOnly), OnChanged));

    public static readonly DependencyProperty TodayProperty = DependencyProperty.Register(
        nameof(Today), typeof(DateOnly), typeof(MonthView), new PropertyMetadata(default(DateOnly), OnChanged));

    public static readonly DependencyProperty EventsProperty = DependencyProperty.Register(
        nameof(Events), typeof(IReadOnlyList<CalendarEvent>), typeof(MonthView), new PropertyMetadata(null, OnChanged));

    public static readonly DependencyProperty SelectedProperty = DependencyProperty.Register(
        nameof(Selected), typeof(CalendarEvent), typeof(MonthView), new PropertyMetadata(null, OnChanged));

    private readonly UniformGrid _names = new() { Rows = 1, Columns = 7 };
    private readonly UniformGrid _cells = new() { Columns = 7, Background = Brushes.Transparent };
    private EventBlock? _pressed;
    private DateOnly _pressedDay;
    private Point _origin;
    private int? _target;

    public MonthView()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        SetRow(_cells, 1);
        Children.Add(_names);
        Children.Add(_cells);

        Loaded += (_, _) => Rebuild();
        IsVisibleChanged += (_, _) => Rebuild();
        _cells.SizeChanged += (_, _) => Rebuild();
        _cells.MouseLeftButtonDown += Press;
        _cells.MouseMove += Drag;
        _cells.MouseLeftButtonUp += Release;
        _cells.LostMouseCapture += (_, _) => CancelDrag();
        _cells.ContextMenuOpening += OpenMenu;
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
        get => (IReadOnlyList<DateOnly>?)GetValue(DaysProperty);
        set => SetValue(DaysProperty, value);
    }

    public DateOnly Date
    {
        get => (DateOnly)GetValue(DateProperty);
        set => SetValue(DateProperty, value);
    }

    public DateOnly Today
    {
        get => (DateOnly)GetValue(TodayProperty);
        set => SetValue(TodayProperty, value);
    }

    public IReadOnlyList<CalendarEvent>? Events
    {
        get => (IReadOnlyList<CalendarEvent>?)GetValue(EventsProperty);
        set => SetValue(EventsProperty, value);
    }

    public CalendarEvent? Selected
    {
        get => (CalendarEvent?)GetValue(SelectedProperty);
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
        _cells.ReleaseMouseCapture();
        return true;
    }

    private static void OnChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((MonthView)sender).Rebuild();

    private void Rebuild()
    {
        // Görünmezken çizilmez; hafta ve gün görünümünün günleri de aynı bağdan gelir.
        if (!IsLoaded || !IsVisible || Days is not { Count: >= 28 } days)
        {
            return;
        }

        CancelDrag();
        _names.Children.Clear();
        _cells.Children.Clear();
        foreach (var day in days.Take(7))
        {
            var name = new TextBlock
            {
                Text = day.ToString("ddd", L.Culture),
                FontSize = 15,
                Margin = new Thickness(0, 0, 0, 8),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            AutomationProperties.SetName(name, day.ToString("dddd", L.Culture));
            _names.Children.Add(name);
        }

        var rows = days.Count / 7;
        var room = (int)Math.Max(0, (_cells.ActualHeight / rows - DayNumberHeight - 2) / ChipHeight);
        _cells.Rows = rows;
        foreach (var day in days)
        {
            _cells.Children.Add(CreateCell(day, room));
        }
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
        };
        number.SetResourceReference(StyleProperty, day == Today ? "MarkedDayButton" : "PlainButton");
        if (day != Today && day.Month != Date.Month)
        {
            number.SetResourceReference(Control.ForegroundProperty, "TextSecondary");
        }

        AutomationProperties.SetName(
            number, day.ToString(L.T("d MMMM dddd"), L.Culture) + (day == Today ? L.T(", bugün") : "") + L.T(", günü aç"));
        number.Click += (_, _) => DayRequested?.Invoke(day);

        var list = new StackPanel();
        list.Children.Add(number);
        var shown = events.Count <= room ? events.Count : Math.Max(0, room - 1);
        foreach (var item in events.Take(shown))
        {
            var chip = new EventBlock(item) { Height = ChipHeight - 2, Margin = new Thickness(4, 0, 4, 2) };
            chip.MakeInteractive(item.IsSameAs(Selected));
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
                ToolTip = string.Join(Environment.NewLine, events.Skip(shown).Select(EventText.Describe)),
            };
            more.SetResourceReference(StyleProperty, "PlainButton");
            more.Click += (_, _) => DayRequested?.Invoke(day);
            list.Children.Add(more);
        }

        var cell = new Border { BorderThickness = new Thickness(0, 1, 1, 0), Child = list, ClipToBounds = true };
        cell.SetResourceReference(Border.BorderBrushProperty, "GridLine");
        return cell;
    }

    private void Press(object sender, MouseButtonEventArgs e)
    {
        var position = e.GetPosition(_cells);
        if (CellAt(position) is not { } cell)
        {
            return;
        }

        if (WeekView.FindBlock(e.OriginalSource) is { } block)
        {
            _pressed = block;
            _pressedDay = Days![cell];
            _origin = position;
            block.Focus();
            _cells.CaptureMouse();
            e.Handled = true;
        }
        else if (e.ClickCount == 2)
        {
            var start = Days![cell].ToDateTime(new TimeOnly(9, 0));
            RangeRequested?.Invoke(start, start.AddHours(1));
        }
    }

    private void Drag(object sender, MouseEventArgs e)
    {
        if (_pressed is null)
        {
            return;
        }

        var position = e.GetPosition(_cells);
        if (_target is not null || WeekView.IsDrag(_origin, position))
        {
            Highlight(CellAt(position) ?? _target);
        }
    }

    private void Release(object sender, MouseButtonEventArgs e)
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

    private void OpenMenu(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if (_pressed is null)
        {
            DateOnly? day = e.CursorLeft >= 0 && CellAt(Mouse.GetPosition(_cells)) is { } cell ? Days![cell] : null;
            EventMenu.Open(
                WeekView.FindBlock(e.OriginalSource),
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
            ((Border)_cells.Children[old]).ClearValue(Border.BackgroundProperty);
        }

        _target = cell;
        if (cell is { } current)
        {
            ((Border)_cells.Children[current]).SetResourceReference(Border.BackgroundProperty, "SelectedBackground");
        }
    }

    private int? CellAt(Point position)
    {
        if (position.X < 0 || position.Y < 0 || position.X >= _cells.ActualWidth || position.Y >= _cells.ActualHeight)
        {
            return null;
        }

        var column = (int)(position.X / (_cells.ActualWidth / 7));
        var row = (int)(position.Y / (_cells.ActualHeight / _cells.Rows));
        return Math.Min(row * 7 + column, _cells.Children.Count - 1);
    }
}
