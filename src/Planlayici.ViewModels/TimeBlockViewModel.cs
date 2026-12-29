using System.Runtime.CompilerServices;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>"Takvimde zaman ayır" alanları: tarih, başlangıç ve süre.</summary>
public sealed class TimeBlockViewModel : ObservableObject
{
    private readonly Func<EventDraft, CalendarEvent?> _findOverlap;
    private readonly (DateOnly, string, TimeSpan) _original;
    private DateOnly _date;
    private string _startTime;
    private TimeSpan _length = TimeSpan.FromHours(1);
    private string? _error;
    private string? _overlapText;

    public TimeBlockViewModel(DateTime start, Func<EventDraft, CalendarEvent?> findOverlap)
    {
        _findOverlap = findOverlap;
        _date = DateOnly.FromDateTime(start);
        _startTime = TimeText.Format(TimeOnly.FromDateTime(start));
        _original = (_date, _startTime, _length);
        Check();
    }

    public static IReadOnlyList<Choice<TimeSpan>> LengthChoices { get; } =
    [
        new(TimeSpan.FromMinutes(15), L.T("15 dakika")),
        new(TimeSpan.FromMinutes(30), L.T("30 dakika")),
        new(TimeSpan.FromMinutes(45), L.T("45 dakika")),
        new(TimeSpan.FromHours(1), L.T("1 saat")),
        new(TimeSpan.FromHours(1.5), L.T("1,5 saat")),
        new(TimeSpan.FromHours(2), L.T("2 saat")),
        new(TimeSpan.FromHours(3), L.T("3 saat")),
        new(TimeSpan.FromHours(4), L.T("4 saat")),
    ];

    /// <summary>Etkinliğin kimliği baştan bellidir: yinelenen kaydetme isteği ikinci etkinlik üretmez.</summary>
    public Guid Id { get; } = Guid.NewGuid();

    public bool IsDirty => (Date, StartTime, Length) != _original;

    public DateOnly Date
    {
        get => _date;
        set => Change(ref _date, value);
    }

    public string StartTime
    {
        get => _startTime;
        set => Change(ref _startTime, value);
    }

    public TimeSpan Length
    {
        get => _length;
        set => Change(ref _length, value);
    }

    /// <summary>Ayrılacak aralık; saat okunamıyorsa boş.</summary>
    public string? Summary => Build(L.T("Zaman"), null) is { } draft
        ? $"{draft.Start.ToString(L.T("d MMMM dddd"), L.Culture)}, {draft.Start:HH:mm}–{draft.End:HH:mm}"
        : null;

    public string? Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    /// <summary>Uyarıdır, ayırmayı engellemez.</summary>
    public string? OverlapText
    {
        get => _overlapText;
        private set => Set(ref _overlapText, value);
    }

    /// <summary>Göreve bağlı etkinliğin taslağı; saat okunamıyorsa nedenini <see cref="Error"/> içine yazar.</summary>
    public EventDraft? Read(string title, Guid taskId)
    {
        var draft = Build(title, taskId);
        Error = draft is null ? L.T("Saati 09:30 biçiminde yaz.") : null;
        return draft;
    }

    private EventDraft? Build(string title, Guid? taskId)
    {
        if (!TimeText.TryParse(StartTime, out var time))
        {
            return null;
        }

        var start = Date.ToDateTime(time);
        return new EventDraft { Title = title, Start = start, End = start + Length, TaskId = taskId };
    }

    private void Change<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (Set(ref field, value, name))
        {
            Check();
        }
    }

    private void Check()
    {
        Error = null;
        Raise(nameof(Summary));
        OverlapText = Build(L.T("Zaman"), null) is { } draft && _findOverlap(draft) is { } other
            ? L.F($"{EventText.DescribeShort(other)} ile çakışıyor.")
            : null;
    }
}
