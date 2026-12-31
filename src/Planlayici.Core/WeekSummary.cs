namespace Planlayici.Core;

/// <summary>Bir renge ayrılan süre.</summary>
public sealed record ColorTime(EventColor Color, TimeSpan Length);

/// <summary>Haftanın bir gününde renklere göre süre.</summary>
public sealed record DayTime(DateOnly Day, IReadOnlyList<ColorTime> Colors)
{
    public TimeSpan Length { get; } = WeekSummary.Sum(Colors);
}

/// <summary>Haftada ne yapıldığı ve takvimdeki zamanın nereye gittiği.</summary>
public sealed record WeekSummary
{
    /// <summary>Bu hafta tamamlananlar, en yenisi üstte.</summary>
    public required IReadOnlyList<PlannerTask> Finished { get; init; }

    public required int FinishedBefore { get; init; }

    /// <summary>Günü hafta sonuna kadar gelen ya da geçen açık görevler; yalnız içinde bulunulan haftada.</summary>
    public required IReadOnlyList<PlannerTask> Left { get; init; }

    /// <summary>En çoktan en aza.</summary>
    public required IReadOnlyList<ColorTime> Colors { get; init; }

    public required IReadOnlyList<DayTime> Days { get; init; }

    public required TimeSpan LengthBefore { get; init; }

    public TimeSpan Length => Sum(Colors);

    /// <param name="events">Önceki haftayı da kapsayan etkinlikler. Tam gün kayıtları süreye katılmaz.</param>
    public static WeekSummary Of(
        DateOnly monday, DateOnly today, IReadOnlyList<CalendarEvent> events, IReadOnlyList<PlannerTask> tasks, TimeZoneInfo zone)
    {
        var (before, after) = (monday.AddDays(-7), monday.AddDays(7));
        var days = Enumerable.Range(0, 7).Select(monday.AddDays).Select(d => new DayTime(d, ByColor(events, d, d.AddDays(1)))).ToList();
        var finished = tasks.Where(t => t is { IsDone: true, CompletedAt: not null })
            .Select(t => (Task: t, Day: DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(t.CompletedAt!.Value, zone).DateTime))).ToList();
        return new WeekSummary
        {
            Finished = finished.Where(f => f.Day >= monday && f.Day < after)
                .OrderByDescending(f => f.Task.CompletedAt).Select(f => f.Task).ToList(),
            FinishedBefore = finished.Count(f => f.Day >= before && f.Day < monday),
            Left = today < monday || today >= after ? [] : tasks
                .Where(t => !t.IsDone && (t.PlannedDate ?? t.DueDate) is not null && (t.PlannedDate < after || t.DueDate < after))
                .OrderBy(t => t.DueDate ?? t.PlannedDate).ThenBy(t => t.Position).ToList(),
            Colors = ByColor(events, monday, after),
            Days = days,
            LengthBefore = Sum(ByColor(events, before, monday)),
        };
    }

    internal static TimeSpan Sum(IEnumerable<ColorTime> times) => times.Aggregate(TimeSpan.Zero, (sum, t) => sum + t.Length);

    /// <summary>Gece yarısını aşan etkinlik iki güne bölünür; çakışan etkinliklerin ikisi de sayılır.</summary>
    private static List<ColorTime> ByColor(IReadOnlyList<CalendarEvent> events, DateOnly from, DateOnly toExclusive)
    {
        var (start, end) = (from.ToDateTime(TimeOnly.MinValue), toExclusive.ToDateTime(TimeOnly.MinValue));
        return events.Where(e => !e.IsAllDay && e.Start < end && e.End > start)
            .GroupBy(e => e.Color, e => (e.End < end ? e.End : end) - (e.Start > start ? e.Start : start))
            .Select(g => new ColorTime(g.Key, g.Aggregate(TimeSpan.Zero, (sum, length) => sum + length)))
            .OrderByDescending(t => t.Length).ThenBy(t => t.Color).ToList();
    }
}
