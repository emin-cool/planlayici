using System.Globalization;

namespace Planlayici.Core;

/// <summary>Uygulamada seçilebilen tekrarlar. Etkinlikte de görevde de aynı RFC 5545 kuralıyla yazılır.</summary>
public static class RepeatRules
{
    public const string Daily = "FREQ=DAILY";
    public const string Weekdays = "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR";
    public const string Weekly = "FREQ=WEEKLY";
    public const string Monthly = "FREQ=MONTHLY";
    public const string Yearly = "FREQ=YEARLY";

    private const string MonthDay = "BYMONTHDAY=";

    /// <summary>Hafta sonuna denk gelen başlangıç, sıradaki pazartesiye kayar; diğerleri olduğu gibi kalır.</summary>
    public static DateOnly FirstDay(string? rule, DateOnly day) => rule != Weekdays ? day : day.DayOfWeek switch
    {
        DayOfWeek.Saturday => day.AddDays(2),
        DayOfWeek.Sunday => day.AddDays(1),
        _ => day,
    };

    /// <summary>
    /// Görevin sıradaki günü: hem yapılacağı günden hem bugünden sonra. Ayın 31'indeki görev kısa ayda son
    /// güne gelir, sonraki ay yine 31'inde olur.
    /// </summary>
    /// <returns>Kural tanınmıyorsa null.</returns>
    public static (DateOnly Day, string Rule)? Next(string rule, DateOnly planned, DateOnly today)
    {
        var after = planned > today ? planned : today;
        switch (rule)
        {
            case Daily:
                return (after.AddDays(1), rule);
            case Weekdays:
                return (FirstDay(rule, after.AddDays(1)), rule);
            case Weekly:
                return (planned.AddDays((((after.DayNumber - planned.DayNumber) / 7) + 1) * 7), rule);
            case Yearly:
                var years = 1;
                while (planned.AddYears(years) <= after)
                {
                    years++;
                }

                return (planned.AddYears(years), rule);
        }

        if (!IsMonthly(rule))
        {
            return null;
        }

        var day = rule.Contains(MonthDay, StringComparison.Ordinal)
            && int.TryParse(rule[(rule.IndexOf(MonthDay, StringComparison.Ordinal) + MonthDay.Length)..], CultureInfo.InvariantCulture, out var written)
                ? written : planned.Day;
        var month = new DateOnly(planned.Year, planned.Month, 1);
        DateOnly next;
        do
        {
            month = month.AddMonths(1);
            next = month.AddDays(Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)) - 1);
        }
        while (next <= after);

        return (next, day > 28 ? $"{Monthly};{MonthDay}{day}" : Monthly);
    }

    /// <summary>"Her gün", "Hafta içi her gün", "Her ay"…</summary>
    public static string Describe(string rule) => rule switch
    {
        Weekdays => L.T("Hafta içi her gün"),
        _ when IsMonthly(rule) => L.T("Her ay"),
        _ => RecurrenceRule.TryParse(rule)?.Describe() ?? L.T("Özel tekrar"),
    };

    /// <summary>Ayın hangi günü olduğu görev kuralına sonradan eklenebilir; seçim listesinde ikisi aynıdır.</summary>
    public static bool IsMonthly(string? rule) =>
        rule == Monthly || (rule?.StartsWith($"{Monthly};{MonthDay}", StringComparison.Ordinal) == true
            && int.TryParse(rule[(Monthly.Length + 1 + MonthDay.Length)..], NumberStyles.None, CultureInfo.InvariantCulture, out _));

    /// <summary>
    /// Seri başka güne taşınınca kural da kendiliğinden kayar mı? Aylık ve yıllıkta kayar; ama ay sonunda ya da
    /// ay değişiminde her örnek aynı sayıda gün kaymaz, o yüzden ayrı değiştirilmiş örnekler yerini bulamaz.
    /// </summary>
    internal static bool CanShift(string? rule, DateOnly first, int days, bool hasExceptions)
    {
        if (rule is not (Monthly or Yearly))
        {
            return false;
        }

        var moved = first.AddDays(days);
        return !hasExceptions || (moved.Month == first.Month && moved.Year == first.Year && first.Day <= 28 && moved.Day <= 28);
    }
}
