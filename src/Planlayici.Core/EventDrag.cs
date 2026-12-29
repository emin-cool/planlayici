namespace Planlayici.Core;

/// <summary>Sürükleme hesabı. Hareket 15 dakikalık adımlarla, etkinliğin kendi dakikası korunarak yapılır.</summary>
public static class EventDrag
{
    public const int StepMinutes = 15;

    public static (DateTime Start, DateTime End) Move(CalendarEvent item, int days, double minutes)
    {
        var target = item.Start.Date.AddDays(days);
        var minuteOfDay = Math.Clamp(
            item.Start.TimeOfDay.TotalMinutes + Snap(minutes), 0, DayLayout.MinutesPerDay - StepMinutes);
        var start = target.AddMinutes(minuteOfDay);
        return (start, start + (item.End - item.Start));
    }

    public static (DateTime Start, DateTime End) ResizeStart(CalendarEvent item, double minutes)
    {
        var latest = item.End - Shortest(item);
        var start = item.Start.AddMinutes(Snap(minutes));
        return (start < latest ? start : latest, item.End);
    }

    public static (DateTime Start, DateTime End) ResizeEnd(CalendarEvent item, double minutes)
    {
        var earliest = item.Start + Shortest(item);
        var end = item.End.AddMinutes(Snap(minutes));
        return (item.Start, end > earliest ? end : earliest);
    }

    /// <summary>Boş alanda çekilen aralık; yönü önemsizdir.</summary>
    public static (DateTime Start, DateTime End) Range(DateOnly day, double fromMinute, double toMinute)
    {
        var first = Math.Floor(Math.Min(fromMinute, toMinute) / StepMinutes) * StepMinutes;
        var last = Math.Ceiling(Math.Max(fromMinute, toMinute) / StepMinutes) * StepMinutes;
        first = Math.Clamp(first, 0, DayLayout.MinutesPerDay - StepMinutes);
        last = Math.Clamp(last, first + StepMinutes, DayLayout.MinutesPerDay);
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        return (midnight.AddMinutes(first), midnight.AddMinutes(last));
    }

    private static double Snap(double minutes) =>
        Math.Round(minutes / StepMinutes, MidpointRounding.AwayFromZero) * StepMinutes;

    // 5 dakikalık kayıt da taşınabilir; küçültme onu uzatmaz.
    private static TimeSpan Shortest(CalendarEvent item)
    {
        var step = TimeSpan.FromMinutes(StepMinutes);
        var length = item.End - item.Start;
        return length < step ? length : step;
    }
}
