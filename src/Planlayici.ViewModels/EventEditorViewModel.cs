using System.Runtime.CompilerServices;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Açılır listedeki seçenek.</summary>
public sealed record Choice<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

/// <summary>Ayrıntı panelindeki alanlar. Kaydetmez; yalnız taslağı kurar ve denetler.</summary>
public sealed class EventEditorViewModel : ObservableObject
{
    private readonly Func<EventDraft, CalendarEvent?> _findOverlap;
    private readonly Snapshot _original;

    private string _title;
    private DateOnly _startDate;
    private string _startTime;
    private DateOnly _endDate;
    private string _endTime;
    private bool _isAllDay;
    private EventColor _color;
    private string _location;
    private string _note;
    private Repeat _repeat;
    private DateOnly? _repeatUntil;
    private readonly string? _rule;
    private int? _reminder;
    private DateTime _lastStart;
    private string? _error;
    private string? _overlapText;

    public EventEditorViewModel(EventDraft draft, CalendarEvent? item, Func<EventDraft, CalendarEvent?> findOverlap)
    {
        // Tam günden saatliye dönülürse kullanılacak saatler.
        var (from, to) = draft.IsAllDay
            ? (new TimeOnly(9, 0), new TimeOnly(10, 0))
            : (TimeOnly.FromDateTime(draft.Start), TimeOnly.FromDateTime(draft.End));

        _findOverlap = findOverlap;
        Item = item;
        _title = draft.Title;
        _isAllDay = draft.IsAllDay;
        _startDate = DateOnly.FromDateTime(draft.Start);
        _endDate = DateOnly.FromDateTime(draft.End).AddDays(draft.IsAllDay ? -1 : 0);
        _startTime = TimeText.Format(from);
        _endTime = TimeText.Format(to);
        _lastStart = _startDate.ToDateTime(from);
        _color = draft.Color;
        _location = draft.Location ?? "";
        _note = draft.Note ?? "";
        _repeat = draft.Repeat;
        _repeatUntil = draft.RepeatUntil;
        _rule = draft.Rule;
        _reminder = draft.ReminderMinutes;
        RepeatChoices = draft.Repeat == Repeat.Custom
            ? [new(Repeat.Custom, RecurrenceRule.TryParse(_rule)?.Describe() ?? L.T("Özel tekrar")), .. CommonRepeats]
            : CommonRepeats;
        ReminderChoices = CommonReminders.Any(c => c.Value == _reminder)
            ? CommonReminders
            : [.. CommonReminders, new(_reminder, L.F($"{_reminder} dakika önce"))];
        _original = Fields;
        Check();
    }

    /// <summary>Google'dan gelen özel kural yalnız kendi serisinde seçenektir.</summary>
    public IReadOnlyList<Choice<Repeat>> RepeatChoices { get; }

    public IReadOnlyList<Choice<int?>> ReminderChoices { get; }

    private static IReadOnlyList<Choice<Repeat>> CommonRepeats { get; } =
    [
        new(Repeat.None, L.T("Tekrarlanmaz")),
        new(Repeat.Daily, L.T("Her gün")),
        new(Repeat.Weekly, L.T("Her hafta")),
    ];

    private static IReadOnlyList<Choice<int?>> CommonReminders { get; } =
    [
        new(null, L.T("Hatırlatma yok")),
        new(0, L.T("Başlarken")),
        new(5, L.T("5 dakika önce")),
        new(10, L.T("10 dakika önce")),
        new(15, L.T("15 dakika önce")),
        new(30, L.T("30 dakika önce")),
        new(60, L.T("1 saat önce")),
        new(120, L.T("2 saat önce")),
        new(1440, L.T("1 gün önce")),
    ];

    /// <summary>Düzenlenen etkinlik; yeni kayıtta boş.</summary>
    public CalendarEvent? Item { get; }

    /// <summary>Yeni kaydın kimliği baştan bellidir: çift tıklanan Kaydet ikinci etkinlik üretmez.</summary>
    public Guid NewId { get; } = Guid.NewGuid();

    /// <summary>Bu zamanın ayrıldığı görev; bağsız etkinlikte boş.</summary>
    public PlannerTask? Task { get; init; }

    public string? TaskText => Task is null ? null : L.F($"Görev: {Task.Title}");

    public string Heading => Item is null ? L.T("Yeni etkinlik") : L.T("Etkinliği düzenle");

    /// <summary>Serinin değiştirilmiş tek örneğinde tekrar ayarı yoktur.</summary>
    public bool CanRepeat => Item is not { IsException: true };

    public bool IsException => !CanRepeat;

    public bool IsDirty => Fields != _original;

    public bool ChangesRepeat => (Repeat, RepeatUntil) != (_original.Repeat, _original.RepeatUntil);

    public string Title
    {
        get => _title;
        set => Change(ref _title, value);
    }

    public DateOnly StartDate
    {
        get => _startDate;
        set
        {
            if (Set(ref _startDate, value))
            {
                KeepLength();
                Check();
            }
        }
    }

    public string StartTime
    {
        get => _startTime;
        set
        {
            if (Set(ref _startTime, value))
            {
                KeepLength();
                Check();
            }
        }
    }

    public DateOnly EndDate
    {
        get => _endDate;
        set => Change(ref _endDate, value);
    }

    public string EndTime
    {
        get => _endTime;
        set => Change(ref _endTime, value);
    }

    public bool IsAllDay
    {
        get => _isAllDay;
        set
        {
            // 23.00–00.00 arası, tam güne çevrilince ertesi günü kapsamamalı.
            if (value && !_isAllDay && _endDate > _startDate
                && TimeText.TryParse(_endTime, out var end) && end == TimeOnly.MinValue)
            {
                EndDate = _endDate.AddDays(-1);
            }

            if (Set(ref _isAllDay, value))
            {
                Raise(nameof(HasTime));
                Check();
            }
        }
    }

    public bool HasTime => !IsAllDay;

    public EventColor Color
    {
        get => _color;
        set => Change(ref _color, value);
    }

    public string Location
    {
        get => _location;
        set => Change(ref _location, value);
    }

    public string Note
    {
        get => _note;
        set => Change(ref _note, value);
    }

    public Repeat Repeat
    {
        get => _repeat;
        set
        {
            if (Set(ref _repeat, value))
            {
                Raise(nameof(IsRepeating));
                Check();
            }
        }
    }

    public bool IsRepeating => Repeat != Repeat.None;

    public DateOnly? RepeatUntil
    {
        get => _repeatUntil;
        private set
        {
            if (Set(ref _repeatUntil, value))
            {
                Raise(nameof(HasRepeatEnd));
                Raise(nameof(RepeatEnd));
                Check();
            }
        }
    }

    public bool HasRepeatEnd
    {
        get => RepeatUntil is not null;
        set => RepeatUntil = value ? RepeatEnd : null;
    }

    public DateOnly RepeatEnd
    {
        get => RepeatUntil ?? StartDate.AddMonths(1);
        set => RepeatUntil = value;
    }

    /// <summary>Tam günde sabah 09.00'a göre sayılır.</summary>
    public int? Reminder
    {
        get => _reminder;
        set
        {
            Change(ref _reminder, value);
            Raise(nameof(ReminderChoice));
        }
    }

    /// <summary>"Yok" seçeneğinin değeri null'dur; değerle seçemeyen listeler seçeneğin kendisini bağlar.</summary>
    public Choice<int?>? ReminderChoice
    {
        get => ReminderChoices.FirstOrDefault(c => c.Value == Reminder);
        set => Reminder = value is null ? Reminder : value.Value;
    }

    /// <summary>Kaydetme denendiğinde ya da veri hatasında gösterilir.</summary>
    public string? Error
    {
        get => _error;
        set => Set(ref _error, value);
    }

    /// <summary>Uyarıdır, kaydetmeyi engellemez.</summary>
    public string? OverlapText
    {
        get => _overlapText;
        private set => Set(ref _overlapText, value);
    }

    private Snapshot Fields =>
        new(Title, StartDate, StartTime, EndDate, EndTime, IsAllDay, Color, Location, Note, Repeat, RepeatUntil, Reminder);

    /// <summary>Alanlar geçerliyse taslağı verir; değilse nedenini <see cref="Error"/> içine yazar.</summary>
    public EventDraft? Read()
    {
        var draft = Build();
        Error = draft is null ? L.T("Saati 09:30 biçiminde yaz.") : draft.FindError();
        return Error is null ? draft : null;
    }

    /// <summary>Saat okunamıyorsa null.</summary>
    private EventDraft? Build()
    {
        var (from, to) = (TimeOnly.MinValue, TimeOnly.MinValue);
        if (HasTime && !(TimeText.TryParse(StartTime, out from) && TimeText.TryParse(EndTime, out to)))
        {
            return null;
        }

        return new EventDraft
        {
            Title = Title,
            Start = StartDate.ToDateTime(from),
            End = EndDate.AddDays(IsAllDay ? 1 : 0).ToDateTime(to),
            IsAllDay = IsAllDay,
            Color = Color,
            Location = Location,
            Note = Note,
            Repeat = Repeat,
            RepeatUntil = IsRepeating ? RepeatUntil : null,
            Rule = _rule,
            ReminderMinutes = Reminder,
        };
    }

    private void Change<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (Set(ref field, value, name))
        {
            Check();
        }
    }

    /// <summary>Başlangıç değişince bitiş aynı süre kadar kayar.</summary>
    private void KeepLength()
    {
        if (!TimeText.TryParse(StartTime, out var from) || !TimeText.TryParse(EndTime, out var to))
        {
            return;
        }

        var start = StartDate.ToDateTime(from);
        var end = EndDate.ToDateTime(to) + (start - _lastStart);
        _lastStart = start;
        EndDate = DateOnly.FromDateTime(end);
        EndTime = TimeText.Format(TimeOnly.FromDateTime(end));
    }

    private void Check()
    {
        Error = null;
        Raise(nameof(IsDirty));

        // Başlık henüz yazılmamışken de çakışma görünsün.
        var draft = Build();
        if (draft is not null && string.IsNullOrWhiteSpace(draft.Title))
        {
            draft = draft with { Title = L.T("Yeni etkinlik") };
        }

        OverlapText = draft is not null && _findOverlap(draft) is { } other
            ? L.F($"{EventText.DescribeShort(other)} ile çakışıyor.")
            : null;
    }

    private sealed record Snapshot(
        string Title,
        DateOnly StartDate,
        string StartTime,
        DateOnly EndDate,
        string EndTime,
        bool IsAllDay,
        EventColor Color,
        string Location,
        string Note,
        Repeat Repeat,
        DateOnly? RepeatUntil,
        int? Reminder);
}
