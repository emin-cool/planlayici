namespace Planlayici.Core;

/// <summary>
/// Kullanıcının gördüğü alanlar, yerel saatle. Tam günde <see cref="End"/> son günün ertesi gece yarısıdır.
/// </summary>
public sealed record EventDraft
{
    public required string Title { get; init; }
    public required DateTime Start { get; init; }
    public required DateTime End { get; init; }
    public bool IsAllDay { get; init; }
    public EventColor Color { get; init; }
    public string? Location { get; init; }
    public string? Note { get; init; }
    public Repeat Repeat { get; init; }
    public DateOnly? RepeatUntil { get; init; }
    public string? Rule { get; init; }
    public int? ReminderMinutes { get; init; }

    /// <summary>Yalnız yeni kayıtta kullanılır; var olan etkinliğin görev bağı düzenlemeyle değişmez.</summary>
    public Guid? TaskId { get; init; }

    /// <summary>Ek Google takvimi; ana takvimde boş. Serinin tek örneği başka takvime alınamaz.</summary>
    public string? Calendar { get; init; }

    public static EventDraft From(CalendarEvent item) => new()
    {
        Title = item.Title,
        Start = item.Start,
        End = item.End,
        IsAllDay = item.IsAllDay,
        Color = item.Color,
        Location = item.Location,
        Note = item.Note,
        Repeat = item.Repeat,
        RepeatUntil = item.RepeatUntil,
        Rule = item.Rule,
        ReminderMinutes = item.ReminderMinutes,
        Calendar = item.Calendar,
    };

    /// <summary>Kaydedilemiyorsa kullanıcıya gösterilecek neden.</summary>
    public string? FindError()
    {
        if (string.IsNullOrWhiteSpace(Title))
        {
            return L.T("Başlık yaz.");
        }

        if (End <= Start)
        {
            return L.T("Bitiş, başlangıçtan sonra olmalı.");
        }

        return Repeat != Repeat.None && RepeatUntil < DateOnly.FromDateTime(Start)
            ? L.T("Tekrarın son günü başlangıçtan önce olamaz.")
            : null;
    }

    public bool HasSameTime(CalendarEvent item) =>
        IsAllDay == item.IsAllDay && Start == item.Start && End == item.End;

    public EventTiming ToTiming(TimeZoneInfo zone)
    {
        if (IsAllDay)
        {
            return new AllDaySpan(DateOnly.FromDateTime(Start), DateOnly.FromDateTime(End).AddDays(-1));
        }

        var start = LocalTime.ToUtc(Start, zone);
        var end = LocalTime.ToUtc(End, zone);
        return new TimedSpan(start, end > start ? end : start + (End - Start), LocalTime.IdOf(zone));
    }
}
