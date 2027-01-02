using System.Runtime.CompilerServices;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Açılır listedeki seçenek.</summary>
public sealed record Choice<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

/// <summary>Tekrar listesindeki seçenek; hafta içi, aylık ve yıllık tekrar kuralıyla birlikte durur.</summary>
public sealed record RepeatChoice(Repeat Repeat, string? Rule, string Text)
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
    private string? _rule;
    private string? _calendar;
    private int? _reminder;
    private DateTime _lastStart;
    private string? _error;
    private string? _overlapText;

    /// <param name="calendars">Etkinliğin girebileceği takvimler; bir ya da hiç yoksa seçim gösterilmez.</param>
    public EventEditorViewModel(
        EventDraft draft, CalendarEvent? item, Func<EventDraft, CalendarEvent?> findOverlap, IReadOnlyList<CalendarName>? calendars = null)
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
        _calendar = draft.Calendar;
        Calendars = calendars ?? [];
        RepeatChoices = draft.Repeat == Repeat.Custom && CommonRepeats.All(c => c.Rule != _rule)
            ? [new(Repeat.Custom, _rule, RecurrenceRule.TryParse(_rule)?.Describe() ?? L.T("Özel tekrar")), .. CommonRepeats]
            : CommonRepeats;
        Colors = EventColors.All.Select(c => new ColorOption(c, () => Color, next => Color = next)).ToList();
        ReminderChoices = CommonReminders.Any(c => c.Value == _reminder)
            ? CommonReminders
            : [.. CommonReminders, new(_reminder, ReminderText(_reminder)!)];
        _original = Fields;
        Check();
    }

    /// <summary>Google'dan gelen özel kural yalnız kendi serisinde seçenektir.</summary>
    public IReadOnlyList<RepeatChoice> RepeatChoices { get; }

    public IReadOnlyList<Choice<int?>> ReminderChoices { get; }

    public IReadOnlyList<ColorOption> Colors { get; }

    public IReadOnlyList<CalendarName> Calendars { get; }

    private static IReadOnlyList<RepeatChoice> CommonRepeats { get; } =
    [
        new(Repeat.None, null, L.T("Tekrarlanmaz")),
        new(Repeat.Daily, null, L.T("Her gün")),
        new(Repeat.Custom, RepeatRules.Weekdays, L.T("Hafta içi her gün")),
        new(Repeat.Weekly, null, L.T("Her hafta")),
        new(Repeat.Custom, RepeatRules.Monthly, L.T("Her ay")),
        new(Repeat.Custom, RepeatRules.Yearly, L.T("Her yıl")),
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

    /// <summary>"30 dakika önce"; hatırlatma yoksa null.</summary>
    internal static string? ReminderText(int? minutes) => minutes is null
        ? null
        : CommonReminders.FirstOrDefault(c => c.Value == minutes)?.Text ?? L.F($"{minutes} dakika önce");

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

    public bool ChangesRepeat => (Repeat, Rule, RepeatUntil) != (_original.Repeat, _original.Rule, _original.RepeatUntil);

    public bool ChangesCalendar => Calendar?.Id != _original.Calendar;

    /// <summary>Serinin tek örneği başka takvime alınamaz.</summary>
    public bool CanChooseCalendar => Calendars.Count > 1 && CanRepeat;

    public CalendarName? Calendar
    {
        get => Calendars.FirstOrDefault(c => c.Id == _calendar);
        set
        {
            if (value is not null && Set(ref _calendar, value.Id))
            {
                Check();
            }
        }
    }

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
            if (Set(ref _startDate, RepeatRules.FirstDay(Rule, value)))
            {
                KeepLength();
                Raise(nameof(RepeatHint));
                Check();
            }
            else if (value != _startDate)
            {
                Raise(); // Hafta sonu seçildi ama hafta içi tekrarda ilk gün pazartesidir.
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
        set
        {
            Change(ref _color, value);
            Raise(nameof(ColorName));
            foreach (var option in Colors)
            {
                option.Refresh();
            }
        }
    }

    /// <summary>Kullanıcının verdiği ad renkle birlikte okunsun.</summary>
    public string ColorName => EventColors.NameOf(Color);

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
                Raise(nameof(SelectedRepeat));
                Raise(nameof(RepeatHint));
                Check();
            }
        }
    }

    private string? Rule => Repeat == Repeat.Custom ? _rule : null;

    public RepeatChoice? SelectedRepeat
    {
        get => RepeatChoices.FirstOrDefault(c => c.Repeat == Repeat && c.Rule == Rule);
        set
        {
            if (value is null || value == SelectedRepeat)
            {
                return;
            }

            _rule = value.Rule;
            _repeat = value.Repeat;
            Raise(nameof(Repeat));
            Raise(nameof(IsRepeating));
            Raise();
            Raise(nameof(RepeatHint));
            StartDate = StartDate; // Hafta içi tekrar hafta sonunda başlayamaz.
            Check();
        }
    }

    /// <summary>31 Ocak her ay yinelenince ne olacağı baştan bilinsin.</summary>
    public string? RepeatHint => (Rule, StartDate.Day, StartDate.Month) switch
    {
        (RepeatRules.Monthly, > 28, _) => L.F($"Ayın {StartDate.Day}. günü olmayan aylarda atlanır."),
        (RepeatRules.Yearly, 29, 2) => L.T("Yalnız 29 Şubat'ı olan yıllarda görünür."),
        _ => null,
    };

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
        new(Title, StartDate, StartTime, EndDate, EndTime, IsAllDay, Color, Location, Note, Repeat, Rule, RepeatUntil, Reminder, _calendar);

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
            Rule = Rule,
            ReminderMinutes = Reminder,
            Calendar = _calendar,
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
        string? Rule,
        DateOnly? RepeatUntil,
        int? Reminder,
        string? Calendar);
}
