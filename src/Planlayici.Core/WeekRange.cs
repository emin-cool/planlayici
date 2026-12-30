namespace Planlayici.Core;

/// <summary>Pazartesi başlayan yedi günlük aralık.</summary>
public readonly record struct WeekRange
{
    private WeekRange(DateOnly monday) => Monday = monday;

    public DateOnly Monday { get; }

    public DateOnly Sunday => Monday.AddDays(6);

    public IReadOnlyList<DateOnly> Days
    {
        get
        {
            var monday = Monday;
            return Enumerable.Range(0, 7).Select(i => monday.AddDays(i)).ToArray();
        }
    }

    public static WeekRange Containing(DateOnly date)
    {
        var daysSinceMonday = ((int)date.DayOfWeek + 6) % 7;
        return new WeekRange(date.AddDays(-daysSinceMonday));
    }

    public WeekRange AddWeeks(int weeks) => new(Monday.AddDays(7 * weeks));

    public bool Contains(DateOnly date) => date >= Monday && date <= Sunday;

    /// <summary>"28 Aralık – 3 Ocak" ya da aynı ay içinde "11 – 17 Ocak".</summary>
    public string LongTitle => Title("MMMM", Monday);

    /// <summary>"28 Ara – 3 Oca".</summary>
    public string ShortTitle => ShortTitleFrom(Monday);

    /// <summary>"2026 / 2027" ya da tek yıl.</summary>
    public string YearTitle => YearTitleFrom(Monday);

    /// <summary>Haftanın <paramref name="first"/> gününden pazara kadarki bölümü; yalnız pazar kaldıysa tek gün.</summary>
    public string ShortTitleFrom(DateOnly first) => Title("MMM", first);

    public string YearTitleFrom(DateOnly first) => first.Year == Sunday.Year
        ? first.Year.ToString(L.Culture)
        : $"{first.Year} / {Sunday.Year}";

    private string Title(string month, DateOnly first)
    {
        var last = Sunday.ToString($"d {month}", L.Culture);
        return first == Sunday ? last
            : first.Month == Sunday.Month ? $"{first.Day} – {last}"
            : $"{first.ToString($"d {month}", L.Culture)} – {last}";
    }
}
