namespace Planlayici.Core;

public enum Repeat
{
    None,
    Daily,
    Weekly,

    /// <summary>Hafta içi, aylık, yıllık ya da Google'dan gelen kural; <see cref="EventRecord.Rule"/> içindedir.</summary>
    Custom,
}

public abstract record EventTiming;

/// <summary>Saatli etkinlik: UTC anları ve tekrarın hangi yerel saate göre yürüyeceği.</summary>
public sealed record TimedSpan : EventTiming
{
    public TimedSpan(DateTime startUtc, DateTime endUtc, string timeZoneId)
    {
        if (startUtc.Kind != DateTimeKind.Utc || endUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException(L.T("Anlar UTC olmalı."));
        }

        if (endUtc <= startUtc)
        {
            throw new ArgumentException(L.T("Bitiş başlangıçtan sonra olmalı."), nameof(endUtc));
        }

        StartUtc = startUtc;
        EndUtc = endUtc;
        TimeZoneId = timeZoneId;
    }

    public DateTime StartUtc { get; }
    public DateTime EndUtc { get; }
    public string TimeZoneId { get; }
}

/// <summary>Tam gün: yalnız tarih, saat dilimi yok. <see cref="Last"/> dahildir.</summary>
public sealed record AllDaySpan : EventTiming
{
    public AllDaySpan(DateOnly first, DateOnly last)
    {
        if (last < first)
        {
            throw new ArgumentException(L.T("Son gün ilk günden önce olamaz."), nameof(last));
        }

        First = first;
        Last = last;
    }

    public DateOnly First { get; }
    public DateOnly Last { get; }
}

/// <summary>Kalıcı kayıt: tek etkinlik, bir serinin tanımı ya da serinin değiştirilmiş tek örneği.</summary>
public sealed record EventRecord
{
    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public required EventTiming Timing { get; init; }
    public EventColor Color { get; init; }
    public string? Location { get; init; }
    public string? Note { get; init; }
    public Repeat Repeat { get; init; }

    /// <summary>Yalnız <see cref="Repeat.Custom"/>: UNTIL içermeyen RFC 5545 kuralı.</summary>
    public string? Rule { get; init; }

    /// <summary>Başlangıçtan kaç dakika önce hatırlatılacağı; boşsa hatırlatma yok.</summary>
    public int? ReminderMinutes { get; init; }

    /// <summary>Tekrarın son günü (dahil); boşsa süresiz.</summary>
    public DateOnly? RepeatUntil { get; init; }

    /// <summary>Yalnız değiştirilmiş örnekte: serinin hangi gününün yerine geçtiği.</summary>
    public DateOnly? OccurrenceDate { get; init; }

    /// <summary>Zaman ayrılan görev. Serinin değiştirilmiş örneğinde boştur; bağ serinin kendisindedir.</summary>
    public Guid? TaskId { get; init; }

    /// <summary>Ek Google takviminin kimliği; ana takvimde boş. Serinin değiştirilmiş örneğinde de boştur.</summary>
    public string? Calendar { get; init; }
}

/// <summary>Birlikte kaydedilen bütün: etkinlik, değiştirilmiş örnekleri ve atlanan günleri.</summary>
public sealed record EventAggregate(EventRecord Root)
{
    public IReadOnlyList<EventRecord> Overrides { get; init; } = [];
    public IReadOnlyList<DateOnly> Skipped { get; init; } = [];
}
