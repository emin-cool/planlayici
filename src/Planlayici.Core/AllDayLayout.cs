namespace Planlayici.Core;

/// <summary>Tam gün kaydının gün sütunları üzerindeki şeridi.</summary>
public sealed record AllDayPlacement(CalendarEvent Event, int Column, int ColumnCount, int Lane);

public static class AllDayLayout
{
    /// <summary>Kayıtları görünen günlere kırpar; aynı güne düşenleri alt alta satırlara dağıtır.</summary>
    public static IReadOnlyList<AllDayPlacement> Arrange(IEnumerable<CalendarEvent> events, IReadOnlyList<DateOnly> days)
    {
        var result = new List<AllDayPlacement>();
        var laneEnds = new List<int>();
        foreach (var item in events.Where(e => e.IsAllDay).OrderBy(e => e.Start).ThenByDescending(e => e.End))
        {
            var first = Math.Max(0, DateOnly.FromDateTime(item.Start).DayNumber - days[0].DayNumber);
            var end = Math.Min(days.Count, DateOnly.FromDateTime(item.End).DayNumber - days[0].DayNumber);
            if (end <= first)
            {
                continue;
            }

            var lane = laneEnds.FindIndex(e => e <= first);
            if (lane < 0)
            {
                lane = laneEnds.Count;
                laneEnds.Add(0);
            }

            laneEnds[lane] = end;
            result.Add(new AllDayPlacement(item, first, end - first, lane));
        }

        return result;
    }
}
