using System.Windows.Input;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Menüdeki küçük ayın tek günü. Ay değişince aynı nesne başka günü gösterir; klavye odağı yerinde kalır.</summary>
public sealed class MiniDay : ObservableObject
{
    private DateOnly _date;
    private bool _isInMonth;
    private bool _isToday;
    private bool _isShown;

    public MiniDay(Action<DateOnly> open) => Open = new RelayCommand(() => open(_date));

    public ICommand Open { get; }

    public string Text => _date.Day.ToString(L.Culture);

    public string Name => _date.ToString(L.T("d MMMM yyyy dddd"), L.Culture) + (IsToday ? L.T(", bugün") : "");

    public bool IsInMonth
    {
        get => _isInMonth;
        private set => Set(ref _isInMonth, value);
    }

    public bool IsToday
    {
        get => _isToday;
        private set => Set(ref _isToday, value);
    }

    /// <summary>Gün görünümünde bakılan gün.</summary>
    public bool IsShown
    {
        get => _isShown;
        private set => Set(ref _isShown, value);
    }

    internal void Show(DateOnly date, bool isInMonth, bool isToday, bool isShown)
    {
        _date = date;
        IsInMonth = isInMonth;
        IsToday = isToday;
        IsShown = isShown;
        Raise(nameof(Text));
        Raise(nameof(Name));
    }
}

public sealed class MiniWeek(IReadOnlyList<MiniDay> days) : ObservableObject
{
    private bool _isShown;

    public IReadOnlyList<MiniDay> Days { get; } = days;

    /// <summary>Hafta görünümünde bakılan hafta.</summary>
    public bool IsShown
    {
        get => _isShown;
        internal set => Set(ref _isShown, value);
    }
}

/// <summary>Menüdeki küçük ay: bakılan haftayı gösterir, güne basınca takvim oraya gider.</summary>
public sealed class MiniMonthViewModel : ObservableObject
{
    private const int WeekCount = 6; // Ayın uzunluğu değişince altındaki satırlar oynamasın.

    private readonly CalendarViewModel _calendar;
    private DateOnly _month;
    private DateOnly _date;

    public MiniMonthViewModel(CalendarViewModel calendar, Action<DateOnly> open)
    {
        _calendar = calendar;
        Weeks = Enumerable.Range(0, WeekCount)
            .Select(_ => new MiniWeek(Enumerable.Range(0, 7).Select(_ => new MiniDay(open)).ToList())).ToList();
        Previous = new RelayCommand(() => Move(-1));
        Next = new RelayCommand(() => Move(1));
        calendar.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CalendarViewModel.Days) or nameof(CalendarViewModel.Today))
            {
                Follow();
            }
        };
        Follow();
    }

    /// <summary>Pazartesiden başlayan kısa gün adları.</summary>
    public static IReadOnlyList<string> DayNames { get; } = L.T("Pt Sa Ça Pe Cu Ct Pz").Split(' ');

    public ICommand Previous { get; }

    public ICommand Next { get; }

    public string Title => _month.ToString("MMMM yyyy", L.Culture);

    public IReadOnlyList<MiniWeek> Weeks { get; }

    /// <summary>Takvim başka güne geçince onun ayı görünür; oklarla bakılan ay yalnız bugün değişti diye kaymaz.</summary>
    private void Follow()
    {
        if (_date != _calendar.Date)
        {
            _date = _calendar.Date;
            _month = new DateOnly(_date.Year, _date.Month, 1);
        }

        Show();
    }

    private void Move(int months)
    {
        _month = _month.AddMonths(months);
        Show();
    }

    private void Show()
    {
        var first = WeekRange.Containing(_month);
        foreach (var (index, week) in Weeks.Index())
        {
            var range = first.AddWeeks(index);
            week.IsShown = _calendar.Mode == CalendarMode.Week && range.Contains(_date);
            foreach (var (day, date) in week.Days.Zip(range.Days))
            {
                day.Show(date, date.Month == _month.Month, date == _calendar.Today, _calendar.Mode == CalendarMode.Day && date == _date);
            }
        }

        Raise(nameof(Title));
    }
}
