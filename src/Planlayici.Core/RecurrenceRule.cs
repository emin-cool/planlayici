using System.Globalization;

namespace Planlayici.Core;

/// <summary>
/// RFC 5545 tekrar kuralının Google Takvim'de yaygın kullanılan bölümü. Desteklenmeyen parça içeren kural
/// okunmaz; yanlış günlere etkinlik koymaktansa hiç gösterilmez.
/// </summary>
public sealed class RecurrenceRule
{
    private static readonly string[] DayCodes = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];

    private Frequency _frequency;
    private int _interval = 1;
    private int? _count;
    private DayOfWeek _weekStart = DayOfWeek.Monday;
    private List<(int Ordinal, DayOfWeek Day)> _days = [];
    private List<int> _monthDays = [];
    private List<int> _months = [];

    private RecurrenceRule()
    {
    }

    private enum Frequency
    {
        Daily,
        Weekly,
        Monthly,
        Yearly,
    }

    public static RecurrenceRule Daily { get; } = new() { _frequency = Frequency.Daily };

    public static RecurrenceRule Weekly { get; } = new() { _frequency = Frequency.Weekly };

    public static RecurrenceRule Once { get; } = new() { _count = 1 };

    /// <param name="text">"FREQ=WEEKLY;BYDAY=MO,WE". UNTIL ayrı alanda tutulur, burada yok sayılır.</param>
    public static RecurrenceRule? TryParse(string? text)
    {
        var rule = new RecurrenceRule();
        var hasFrequency = false;
        foreach (var part in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pair = part.Split('=', 2);
            var values = pair.Length == 2 ? pair[1].ToUpperInvariant().Split(',') : [];
            var known = pair[0].ToUpperInvariant() switch
            {
                "FREQ" => hasFrequency = values.Length == 1 && Enum.TryParse(values[0], true, out rule._frequency)
                    && !char.IsAsciiDigit(values[0][0]),
                "INTERVAL" => Number(values, 1, 999, out rule._interval),
                "COUNT" => Number(values, 1, 100_000, out var count) && (rule._count = count) > 0,
                "WKST" => values.Length == 1 && TryDay(values[0], out rule._weekStart),
                "BYDAY" => values.All(rule.AddDay),
                "BYMONTHDAY" => values.All(v => Add(rule._monthDays, v, 31)),
                "BYMONTH" => values.All(v => Add(rule._months, v, 12)) && rule._months.All(m => m > 0),
                "UNTIL" => true,
                _ => false,
            };
            if (!known)
            {
                return null;
            }
        }

        var hasOrdinals = rule._days.Any(d => d.Ordinal != 0);
        return hasFrequency && rule._frequency switch
        {
            Frequency.Daily => !hasOrdinals && rule._monthDays.Count == 0,
            Frequency.Weekly => !hasOrdinals && rule._monthDays.Count == 0 && rule._months.Count == 0,
            Frequency.Monthly => rule._days.Count == 0 || rule._monthDays.Count == 0,
            _ => rule._months.Count > 0
                ? rule._days.Count == 0 || rule._monthDays.Count == 0
                : rule._days.Count == 0 && rule._monthDays.Count == 0,
        }
            ? rule
            : null;
    }

    /// <summary>Serinin <paramref name="from"/> ile <paramref name="toExclusive"/> arasındaki günleri, sırayla.</summary>
    public IEnumerable<DateOnly> Dates(DateOnly first, DateOnly from, DateOnly toExclusive)
    {
        // Seri her zaman ilk günüyle başlar; kural o günü saymasa da.
        if (first >= from && first < toExclusive)
        {
            yield return first;
        }

        var seen = 1;
        for (var period = _count is null ? PeriodsBefore(first, from) : 0; !(seen >= _count); period++)
        {
            if (PeriodStart(first, period) is not { } start || start >= toExclusive)
            {
                yield break;
            }

            foreach (var date in DatesIn(first, start).Where(d => d > first).Distinct().Order())
            {
                if (seen >= _count || date >= toExclusive)
                {
                    yield break;
                }

                seen++;
                if (date >= from)
                {
                    yield return date;
                }
            }
        }
    }

    /// <summary>"Her hafta: Pzt, Çar"; "2 ayda bir".</summary>
    public string Describe()
    {
        var every = (_frequency, _interval) switch
        {
            (Frequency.Daily, 1) => L.T("Her gün"),
            (Frequency.Weekly, 1) => L.T("Her hafta"),
            (Frequency.Monthly, 1) => L.T("Her ay"),
            (_, 1) => L.T("Her yıl"),
            (Frequency.Daily, var n) => L.F($"{n} günde bir"),
            (Frequency.Weekly, var n) => L.F($"{n} haftada bir"),
            (Frequency.Monthly, var n) => L.F($"{n} ayda bir"),
            (_, var n) => L.F($"{n} yılda bir"),
        };
        var names = L.Culture.DateTimeFormat.AbbreviatedDayNames;
        var details = _days
            .Select(d => d.Ordinal switch
            {
                0 => names[(int)d.Day],
                -1 => L.F($"son {names[(int)d.Day]}"),
                var n => L.F($"{n}. {names[(int)d.Day]}"),
            })
            .Concat(_monthDays.Select(d => d == -1 ? L.T("son gün") : L.F($"ayın {d}. günü")));
        var text = every + (_days.Count + _monthDays.Count > 0 ? $": {string.Join(", ", details)}" : "");
        return _count is null ? text : L.F($"{text}, {_count} kez");
    }

    private static bool Number(string[] values, int minimum, int maximum, out int number)
    {
        number = minimum;
        return values.Length == 1
            && int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out number)
            && number >= minimum && number <= maximum;
    }

    private static bool Add(List<int> list, string value, int limit)
    {
        var valid = int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            && number != 0 && Math.Abs(number) <= limit;
        list.Add(number);
        return valid;
    }

    private static bool TryDay(string code, out DayOfWeek day)
    {
        var index = Array.IndexOf(DayCodes, code);
        day = (DayOfWeek)Math.Max(0, index);
        return index >= 0;
    }

    private bool AddDay(string value)
    {
        var ordinal = 0;
        if (value.Length < 2
            || !TryDay(value[^2..], out var day)
            || (value.Length > 2 && (!int.TryParse(
                value[..^2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out ordinal)
                || ordinal == 0 || Math.Abs(ordinal) > 5)))
        {
            return false;
        }

        _days.Add((ordinal, day));
        return true;
    }

    private int PeriodsBefore(DateOnly first, DateOnly from) => Math.Max(0, -1 + (_frequency switch
    {
        Frequency.Daily => from.DayNumber - first.DayNumber,
        Frequency.Weekly => (from.DayNumber - first.DayNumber) / 7,
        Frequency.Monthly => (from.Year - first.Year) * 12 + from.Month - first.Month,
        _ => from.Year - first.Year,
    }) / _interval);

    /// <summary>Takvimin sonuna varılırsa null.</summary>
    private DateOnly? PeriodStart(DateOnly first, int period)
    {
        var step = (long)period * _interval;
        switch (_frequency)
        {
            case Frequency.Daily:
                return first.DayNumber + step > DateOnly.MaxValue.DayNumber ? null : first.AddDays((int)step);
            case Frequency.Weekly:
                var week = first.DayNumber - (((int)first.DayOfWeek - (int)_weekStart + 7) % 7) + 7 * step;
                return week + 6 > DateOnly.MaxValue.DayNumber ? null : DateOnly.FromDayNumber((int)Math.Max(0, week));
            default:
                var months = (first.Year * 12L) + (_frequency == Frequency.Monthly ? first.Month - 1 : 0)
                    + step * (_frequency == Frequency.Monthly ? 1 : 12);
                return months / 12 > 9998 ? null : new DateOnly((int)(months / 12), (int)(months % 12) + 1, 1);
        }
    }

    private IEnumerable<DateOnly> DatesIn(DateOnly first, DateOnly start) => _frequency switch
    {
        Frequency.Daily => (_days.Count == 0 || _days.Any(d => d.Day == start.DayOfWeek))
            && (_months.Count == 0 || _months.Contains(start.Month)) ? [start] : [],
        Frequency.Weekly => Enumerable.Range(0, 7).Select(start.AddDays)
            .Where(d => _days.Count == 0 ? d.DayOfWeek == first.DayOfWeek : _days.Any(x => x.Day == d.DayOfWeek)),
        Frequency.Monthly => _months.Count == 0 || _months.Contains(start.Month) ? InMonth(first, start) : [],
        _ => (_months.Count == 0 ? [first.Month] : _months)
            .SelectMany(m => InMonth(first, new DateOnly(start.Year, m, 1))),
    };

    private IEnumerable<DateOnly> InMonth(DateOnly first, DateOnly month)
    {
        var length = DateTime.DaysInMonth(month.Year, month.Month);
        if (_days.Count == 0)
        {
            return (_monthDays.Count == 0 ? [first.Day] : _monthDays)
                .Select(d => d < 0 ? length + 1 + d : d)
                .Where(d => d >= 1 && d <= length)
                .Select(d => month.AddDays(d - 1));
        }

        return _days.SelectMany(rule =>
        {
            var all = Enumerable.Range(0, length).Select(month.AddDays).Where(d => d.DayOfWeek == rule.Day).ToList();
            var index = rule.Ordinal > 0 ? rule.Ordinal - 1 : all.Count + rule.Ordinal;
            return rule.Ordinal == 0 ? all : index >= 0 && index < all.Count ? [all[index]] : [];
        });
    }
}
