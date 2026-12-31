using System.Windows.Input;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Süre çubuğu: bir rengin ya da bir günün payı.</summary>
/// <param name="Share">En uzun çubuğa göre 0–1.</param>
/// <param name="Detail">Fareyle üstüne gelince ve ekran okuyucuda.</param>
public sealed record TimeBar(string Name, string LengthText, double Share, string BrushKey, string Detail);

/// <summary>Özetteki görev satırı; tıklanınca görev açılır.</summary>
public sealed record SummaryTask(string Title, string Detail, bool IsLate, ICommand Open);

/// <summary>Haftalık özet: ne bitti, zaman nereye gitti, ne kaldı.</summary>
public sealed class SummaryViewModel : ObservableObject
{
    private readonly CalendarStore _events;
    private readonly TaskStore _tasks;
    private readonly TimeProvider _clock;
    private DateOnly _monday;
    private DateOnly _today;
    private bool _isOpen;
    private bool _hidesDetails;
    private IReadOnlyList<string> _hiddenCalendars = [];
    private WeekSummary? _week;

    public SummaryViewModel(CalendarStore events, TaskStore tasks, TimeProvider clock)
    {
        (_events, _tasks, _clock) = (events, tasks, clock);
        _today = ReadToday();
        _monday = MondayOf(_today);
        Previous = new RelayCommand(() => Move(_monday.AddDays(-7)));
        Next = new RelayCommand(() => Move(_monday.AddDays(7)));
        GoToThisWeek = new RelayCommand(() => Move(MondayOf(_today)));
        _events.Changed += Refresh;
        EventColors.Changed += Refresh;
    }

    /// <summary>Görev, Yapılacaklar sayfasında açılır.</summary>
    public event Action<Guid>? TaskRequested;

    public ICommand Previous { get; }

    public ICommand Next { get; }

    public ICommand GoToThisWeek { get; }

    /// <summary>Kapalıyken hesaplanmaz.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (Set(ref _isOpen, value))
            {
                Refresh();
            }
        }
    }

    public bool HidesDetails
    {
        set
        {
            if (_hidesDetails != value)
            {
                _hidesDetails = value;
                Raise("");
            }
        }
    }

    public IReadOnlyList<string>? HiddenCalendars
    {
        set
        {
            if (!_hiddenCalendars.SequenceEqual(value ?? []))
            {
                _hiddenCalendars = value ?? [];
                Refresh();
            }
        }
    }

    public bool IsThisWeek => _monday == MondayOf(_today);

    public bool IsOtherWeek => !IsThisWeek;

    /// <summary>"28 Aralık – 3 Ocak"</summary>
    public string RangeTitle
    {
        get
        {
            var sunday = _monday.AddDays(6);
            var format = L.T("d MMMM");
            return _monday.Month == sunday.Month
                ? L.IsEnglish
                    ? $"{_monday.ToString(format, L.Culture)} – {sunday.Day}"
                    : $"{_monday.Day} – {sunday.ToString(format, L.Culture)}"
                : $"{_monday.ToString(format, L.Culture)} – {sunday.ToString(format, L.Culture)}";
        }
    }

    public string YearTitle => _monday.Year == _monday.AddDays(6).Year ? $"{_monday.Year}" : $"{_monday.Year} / {_monday.AddDays(6).Year}";

    /// <summary>"Takvimde 23 sa 30 dk planlı; önceki haftadan 2 sa fazla."</summary>
    public string TimeText
    {
        get
        {
            if (_week is not { } week || week.Length == TimeSpan.Zero)
            {
                return L.T("Takvimde saatli etkinlik yok.");
            }

            var length = EventText.Length(week.Length);
            var change = week.Length - week.LengthBefore;
            return week.LengthBefore == TimeSpan.Zero ? L.F($"Takvimde toplam {length}.")
                : change == TimeSpan.Zero ? L.F($"Takvimde toplam {length}; önceki haftayla aynı.")
                : change > TimeSpan.Zero ? L.F($"Takvimde toplam {length}; önceki haftadan {EventText.Length(change)} fazla.")
                : L.F($"Takvimde toplam {length}; önceki haftadan {EventText.Length(-change)} az.");
        }
    }

    public bool HasTime => _week?.Length > TimeSpan.Zero;

    public IReadOnlyList<TimeBar> Colors
    {
        get
        {
            if (_week is not { Colors.Count: > 0 } week)
            {
                return [];
            }

            var longest = week.Colors[0].Length;
            return week.Colors.Select(c => new TimeBar(
                EventColors.NameOf(c.Color), EventText.Length(c.Length), c.Length / longest, $"{c.Color}Strip",
                L.F($"{EventColors.NameOf(c.Color)}: {EventText.Length(c.Length)}, planlı zamanın %{(int)Math.Round(100 * (c.Length / week.Length))} kadarı"))).ToList();
        }
    }

    /// <summary>Renklerin ne anlama geldiğini kullanıcı henüz yazmadıysa bunun yolunu gösterir.</summary>
    public string? NamesHint => HasTime && EventColors.All.All(c => EventColors.OwnName(c) is null)
        ? L.T("Renklere Ayarlar'dan ad verebilirsin: “Ders”, “İş”, “Spor”. Bu liste o adlarla görünür.")
        : null;

    public IReadOnlyList<TimeBar> Days
    {
        get
        {
            if (_week is not { } week || !HasTime)
            {
                return [];
            }

            var longest = week.Days.Max(d => d.Length);
            return week.Days.Select(d => new TimeBar(
                d.Day.ToString("dddd", L.Culture),
                d.Length == TimeSpan.Zero ? L.T("boş") : EventText.Length(d.Length),
                d.Length / longest,
                "TextSecondary", // Renkler yukarıda bir anlam taşır; günler nötr kalır.
                d.Day.ToString(L.T("d MMMM dddd"), L.Culture) + ": " + (d.Colors.Count == 0
                    ? L.T("boş")
                    : string.Join(", ", d.Colors.Select(c => $"{EventColors.NameOf(c.Color)} {EventText.Length(c.Length)}"))))).ToList();
        }
    }

    /// <summary>"5 görev bitti; önceki hafta 3."</summary>
    public string FinishedText
    {
        get
        {
            var (count, before) = (_week?.Finished.Count ?? 0, _week?.FinishedBefore ?? 0);
            return count == 0 ? L.T("Tamamlanan görev yok.")
                : before == 0 ? L.F($"{count} görev bitti.")
                : L.F($"{count} görev bitti; önceki hafta {before}.");
        }
    }

    public IReadOnlyList<SummaryTask> Finished => _week is not { } week ? [] : week.Finished.Select(t => Row(
        t, TimeZoneInfo.ConvertTime(t.CompletedAt!.Value, _clock.LocalTimeZone).ToString(L.T("d MMMM dddd"), L.Culture), false)).ToList();

    public bool HasLeft => _week is { Left.Count: > 0 };

    public IReadOnlyList<SummaryTask> Left => _week is not { } week ? [] : week.Left.Select(t =>
    {
        var isLate = t.DueDate < _today;
        return Row(t, t.DueDate is { } due && (due < _monday.AddDays(7) || t.PlannedDate is null)
            ? isLate ? L.F($"Son tarihi geçti: {Day(due)}") : L.F($"Son tarih {Day(due)}")
            : L.F($"Yapılacağı gün {Day(t.PlannedDate!.Value)}"), isLate);
    }).ToList();

    /// <summary>Gece yarısı geçmiş olabilir.</summary>
    public void RefreshToday()
    {
        var today = ReadToday();
        if (today != _today)
        {
            var wasThisWeek = IsThisWeek;
            _today = today;
            if (wasThisWeek)
            {
                _monday = MondayOf(today);
            }

            Refresh();
        }
    }

    private static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    private static string Day(DateOnly day) => day.ToString(L.T("d MMM ddd"), L.Culture);

    private SummaryTask Row(PlannerTask task, string detail, bool isLate) => new(
        _hidesDetails ? L.T("Görev") : task.Title, detail, isLate, new RelayCommand(() => TaskRequested?.Invoke(task.Id)));

    private DateOnly ReadToday() => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    private void Move(DateOnly monday)
    {
        _monday = monday;
        Refresh();
    }

    private void Refresh()
    {
        if (!IsOpen)
        {
            return;
        }

        try
        {
            var events = _events.Between(_monday.AddDays(-7), _monday.AddDays(7))
                .Where(e => !_hiddenCalendars.Contains(e.Calendar ?? "")).ToList();
            _week = WeekSummary.Of(_monday, _today, events, _tasks.Tasks, _clock.LocalTimeZone);
        }
        catch (PlannerDataException)
        {
            return; // Dosya o an kullanılamıyor; görünen özet kalır.
        }

        Raise("");
    }
}
