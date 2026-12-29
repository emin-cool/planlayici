namespace Planlayici.Core;

/// <summary>
/// Bir etkinliğin tek gün sütunundaki yeri. Çakışanlar <see cref="Column"/> / <see cref="ColumnCount"/>
/// ile yan yana bölünür.
/// </summary>
public sealed record EventPlacement(
    CalendarEvent Event,
    DateOnly Day,
    int StartMinute,
    int EndMinute,
    int Column,
    int ColumnCount);

public static class DayLayout
{
    public const int MinutesPerDay = 24 * 60;

    /// <summary>
    /// Güne düşen saatli etkinlikleri yerleştirir; tam gün kayıtları ayrı satırdadır. Gece yarısını aşanlar gün sınırında kesilir.
    /// Bitişik etkinlikler (09.15'te biten ve başlayan) çakışma sayılmaz.
    /// </summary>
    public static IReadOnlyList<EventPlacement> Arrange(IEnumerable<CalendarEvent> events, DateOnly day)
    {
        var dayStart = day.ToDateTime(TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);

        var slices = events
            .Where(e => !e.IsAllDay && e.Start < dayEnd && e.End > dayStart)
            .Select(e => new Slice(
                e,
                e.Start <= dayStart ? 0 : (int)(e.Start - dayStart).TotalMinutes,
                e.End >= dayEnd ? MinutesPerDay : (int)Math.Ceiling((e.End - dayStart).TotalMinutes)))
            .OrderBy(s => s.Start)
            .ThenByDescending(s => s.End)
            .ThenBy(s => s.Event.Title, StringComparer.Ordinal)
            .ToList();

        var result = new List<EventPlacement>(slices.Count);
        var cluster = new List<(Slice Slice, int Column)>();
        var columnEnds = new List<int>();
        var clusterEnd = 0;

        void Flush()
        {
            result.AddRange(cluster.Select(c =>
                new EventPlacement(c.Slice.Event, day, c.Slice.Start, c.Slice.End, c.Column, columnEnds.Count)));
            cluster.Clear();
            columnEnds.Clear();
        }

        foreach (var slice in slices)
        {
            if (cluster.Count > 0 && slice.Start >= clusterEnd)
            {
                Flush();
                clusterEnd = 0;
            }

            var column = columnEnds.FindIndex(end => end <= slice.Start);
            if (column < 0)
            {
                column = columnEnds.Count;
                columnEnds.Add(slice.End);
            }
            else
            {
                columnEnds[column] = slice.End;
            }

            cluster.Add((slice, column));
            clusterEnd = Math.Max(clusterEnd, slice.End);
        }

        Flush();
        return result;
    }

    private readonly record struct Slice(CalendarEvent Event, int Start, int End);
}
