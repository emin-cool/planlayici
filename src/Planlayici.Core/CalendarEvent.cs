namespace Planlayici.Core;

public enum EventColor
{
    Sage,
    Ice,
    Sand,
    Amber,
    Coral,
    Rose,
    Lilac,
    Stone,
}

/// <summary>
/// Ekranda görünen tek bir etkinlik ya da serinin tek örneği, yerel saatle.
/// Kalıcı kayıt <see cref="EventRecord"/> içindedir.
/// </summary>
public sealed record CalendarEvent
{
    public CalendarEvent(Guid id, string title, DateTime start, DateTime end, EventColor color, string? location = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (end <= start)
        {
            throw new ArgumentException(L.T("Bitiş başlangıçtan sonra olmalı."), nameof(end));
        }

        Id = id;
        RootId = id;
        Title = title;
        Start = start;
        End = end;
        Color = color;
        Location = location;
    }

    public Guid Id { get; }
    public string Title { get; private init; }
    public DateTime Start { get; private init; }
    public DateTime End { get; private init; }
    public EventColor Color { get; }
    public string? Location { get; private init; }
    public string? Note { get; init; }

    /// <summary>Tam günde <see cref="End"/> son günün ertesi gece yarısıdır.</summary>
    public bool IsAllDay { get; init; }

    public Repeat Repeat { get; init; }
    public DateOnly? RepeatUntil { get; init; }
    public string? Rule { get; init; }
    public int? ReminderMinutes { get; init; }

    /// <summary>Kaydın bütünü; serinin değiştirilmiş örneğinde serinin kimliği.</summary>
    public Guid RootId { get; init; }

    /// <summary>Bu zamanın ayrıldığı görev.</summary>
    public Guid? TaskId { get; init; }

    /// <summary>Bulunduğu ek Google takvimi; ana takvimdekiler ve yalnız bu bilgisayardakiler için boş.</summary>
    public string? Calendar { get; init; }

    /// <summary>Seri örneğinde, serinin kendi takvimindeki günü.</summary>
    public DateOnly? OccurrenceDate { get; init; }

    /// <summary>Serinin tek başına değiştirilmiş örneği.</summary>
    public bool IsException { get; init; }

    /// <summary>Saat değişse de aynı etkinlik mi? Serinin örnekleri günleriyle ayrılır.</summary>
    public bool IsSameAs(CalendarEvent? other) =>
        other is not null && Id == other.Id && OccurrenceDate == other.OccurrenceDate;

    /// <summary>Gizlilik açıkken gösterilen hali: zamanı ve rengi kalır, metni gizlenir.</summary>
    public CalendarEvent Masked() => this with { Title = L.T("Etkinlik"), Location = null, Note = null };

    public CalendarEvent MovedTo(DateTime start, DateTime end) => this with { Start = start, End = end };
}
