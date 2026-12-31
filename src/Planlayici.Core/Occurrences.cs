namespace Planlayici.Core;

/// <summary>Kayıtları, bakılan aralıkta görünen yerel saatli etkinliklere açar.</summary>
public static class Occurrences
{
    public static IReadOnlyList<CalendarEvent> Between(
        IEnumerable<EventAggregate> events, DateOnly from, DateOnly toExclusive, TimeZoneInfo viewer)
    {
        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = toExclusive.ToDateTime(TimeOnly.MinValue);
        return events
            .SelectMany(e => Expand(e, from, toExclusive, viewer))
            .Where(e => e.Start < end && e.End > start)
            .OrderBy(e => e.Start)
            .ThenBy(e => e.Title, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Kaydın görünen ilk örneği; bütün örnekleri silinmiş bir seride null.</summary>
    public static CalendarEvent? First(EventAggregate item, TimeZoneInfo viewer)
    {
        var first = FirstDate(item.Root.Timing, viewer);
        return Between([item], first.AddDays(-1), first.AddYears(1), viewer).FirstOrDefault();
    }

    /// <summary>Serinin ilk günü, kendi saat diliminde. Örnek günleri buradan sayılır.</summary>
    internal static DateOnly FirstDate(EventTiming timing, TimeZoneInfo viewer) => timing switch
    {
        AllDaySpan span => span.First,
        TimedSpan span => DateOnly.FromDateTime(
            LocalTime.FromUtc(span.StartUtc, LocalTime.Find(span.TimeZoneId, viewer))),
        _ => throw new InvalidOperationException(),
    };

    /// <summary>Serinin verilen gündeki örneği; o gün gerçekten seride mi diye bakmaz.</summary>
    internal static CalendarEvent At(EventRecord root, DateOnly date, TimeZoneInfo viewer) =>
        Show(root, root, TimingAt(root.Timing, date, viewer), viewer) with { OccurrenceDate = date };

    private static IEnumerable<CalendarEvent> Expand(
        EventAggregate item, DateOnly from, DateOnly toExclusive, TimeZoneInfo viewer)
    {
        var root = item.Root;
        if (root.Repeat == Repeat.None)
        {
            yield return Show(root, root, root.Timing, viewer);
        }
        else
        {
            var replaced = item.Overrides.Select(o => o.OccurrenceDate!.Value).Concat(item.Skipped).ToHashSet();
            var first = FirstDate(root.Timing, viewer);

            // Uzun etkinlik aralıktan önce başlayabilir; iki günlük pay saat dilimi farkını da karşılar.
            var reach = LengthInDays(root.Timing) + 2;
            foreach (var date in RuleOf(root).Dates(first, from.AddDays(-reach), toExclusive.AddDays(2)))
            {
                if (date > root.RepeatUntil)
                {
                    break;
                }

                if (!replaced.Contains(date))
                {
                    yield return At(root, date, viewer);
                }
            }
        }

        foreach (var changed in item.Overrides)
        {
            yield return Show(changed, root, changed.Timing, viewer) with
            {
                OccurrenceDate = changed.OccurrenceDate,
                IsException = true,
            };
        }
    }

    private static RecurrenceRule RuleOf(EventRecord root) => root.Repeat switch
    {
        Repeat.Daily => RecurrenceRule.Daily,
        Repeat.Weekly => RecurrenceRule.Weekly,

        // Kural okunamazsa yalnız ilk örnek görünür; kayıt kaybolmaz.
        _ => RecurrenceRule.TryParse(root.Rule) ?? RecurrenceRule.Once,
    };

    private static int LengthInDays(EventTiming timing) => timing switch
    {
        AllDaySpan span => span.Last.DayNumber - span.First.DayNumber + 1,
        TimedSpan span => (int)Math.Ceiling((span.EndUtc - span.StartUtc).TotalDays),
        _ => throw new InvalidOperationException(),
    };

    /// <summary>Yerel başlangıç saati ve gerçek süre korunur; yaz saati geçişinde 09.00 yine 09.00'dur.</summary>
    internal static EventTiming TimingAt(EventTiming timing, DateOnly date, TimeZoneInfo viewer)
    {
        if (timing is AllDaySpan days)
        {
            return new AllDaySpan(date, date.AddDays(days.Last.DayNumber - days.First.DayNumber));
        }

        var span = (TimedSpan)timing;
        var zone = LocalTime.Find(span.TimeZoneId, viewer);
        var time = TimeOnly.FromDateTime(LocalTime.FromUtc(span.StartUtc, zone));
        var start = LocalTime.ToUtc(date.ToDateTime(time), zone);
        return new TimedSpan(start, start + (span.EndUtc - span.StartUtc), span.TimeZoneId);
    }

    private static CalendarEvent Show(EventRecord record, EventRecord root, EventTiming timing, TimeZoneInfo viewer)
    {
        DateTime start, end;
        if (timing is AllDaySpan days)
        {
            start = days.First.ToDateTime(TimeOnly.MinValue);
            end = days.Last.AddDays(1).ToDateTime(TimeOnly.MinValue);
        }
        else
        {
            var span = (TimedSpan)timing;
            start = LocalTime.FromUtc(span.StartUtc, viewer);
            end = LocalTime.FromUtc(span.EndUtc, viewer);
            if (end <= start)
            {
                // Saat geri alınırken biten kısa etkinlik: yerel saat geriye gider, süre gerçek kalır.
                end = start + (span.EndUtc - span.StartUtc);
            }
        }

        return new CalendarEvent(record.Id, record.Title, start, end, record.Color, record.Location)
        {
            RootId = root.Id,
            TaskId = root.TaskId,
            Calendar = root.Calendar,
            Note = record.Note,
            IsAllDay = timing is AllDaySpan,
            Repeat = record.Repeat,
            RepeatUntil = record.RepeatUntil,
            Rule = record.Rule,
            ReminderMinutes = record.ReminderMinutes,
        };
    }
}
