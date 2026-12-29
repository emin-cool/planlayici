using System.Globalization;

namespace Planlayici.Core;

/// <summary>Pazartesi başlayan yedi günlük aralık.</summary>
public readonly record struct WeekRange
{
    /// <summary>Metinler Windows bölge ayarından bağımsız olarak Türkçedir.</summary>
    public static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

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
    public string LongTitle => Title("MMMM");

    /// <summary>"28 Ara – 3 Oca".</summary>
    public string ShortTitle => Title("MMM");

    /// <summary>"2026 / 2027" ya da tek yıl.</summary>
    public string YearTitle => Monday.Year == Sunday.Year
        ? Monday.Year.ToString(Turkish)
        : $"{Monday.Year} / {Sunday.Year}";

    private string Title(string month) => Monday.Month == Sunday.Month
        ? $"{Monday.Day} – {Sunday.ToString($"d {month}", Turkish)}"
        : $"{Monday.ToString($"d {month}", Turkish)} – {Sunday.ToString($"d {month}", Turkish)}";
}
