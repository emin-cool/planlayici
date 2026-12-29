namespace Planlayici.Core;

public static class MonthGrid
{
    /// <summary>Ayı kapsayan tam haftalar, pazartesiden pazara. Komşu ayların günlerini de içerir.</summary>
    public static IReadOnlyList<DateOnly> Days(DateOnly anyDay)
    {
        var first = new DateOnly(anyDay.Year, anyDay.Month, 1);
        var start = WeekRange.Containing(first).Monday;
        var end = WeekRange.Containing(first.AddMonths(1).AddDays(-1)).Sunday;
        return Enumerable.Range(0, end.DayNumber - start.DayNumber + 1).Select(i => start.AddDays(i)).ToArray();
    }
}
