using System.Globalization;
using System.Text.RegularExpressions;

namespace Planlayici.Core;

/// <summary>
/// Tek satırdan etkinlik ya da görev: "yarın 15:00 diş hekimi", "her salı saat 18-19 spor", "rapor !".
/// Saat varsa etkinlik, yoksa görevdir. Türkçe ve İngilizce sözcükler birlikte tanınır.
/// </summary>
public sealed partial record QuickEntry(string Title)
{
    private static readonly string[][] Weekdays =
    [
        ["pazar", "sunday", "sun"],
        ["pazartesi", "monday", "mon", "pzt"],
        ["salı", "tuesday", "tue", "sal"],
        ["çarşamba", "wednesday", "wed", "çar"],
        ["perşembe", "thursday", "thu", "per"],
        ["cuma", "friday", "fri", "cum"],
        ["cumartesi", "saturday", "cmt"],
    ];

    private static readonly string[][] Months =
    [
        ["ocak", "january", "jan"], ["şubat", "february", "feb"], ["mart", "march", "mar"], ["nisan", "april", "apr"],
        ["mayıs", "may"], ["haziran", "june", "jun"], ["temmuz", "july", "jul"], ["ağustos", "august", "aug"],
        ["eylül", "september", "sep"], ["ekim", "october", "oct"], ["kasım", "november", "nov"], ["aralık", "december", "dec"],
    ];

    private static readonly string DayName = Any(Weekdays);
    private static readonly string MonthName = Any(Months);

    public DateOnly? Date { get; private init; }

    public DateTime? Start { get; private init; }

    public DateTime? End { get; private init; }

    public Repeat Repeat { get; private init; }

    /// <summary>Hafta içi, aylık ve yıllık tekrarın kuralı.</summary>
    public string? Rule { get; private init; }

    public bool IsImportant { get; private init; }

    public bool IsEvent => Start is not null;

    /// <summary>Başlık çıkmıyorsa null.</summary>
    /// <param name="now">Yerel saat; geçmiş saat yarına kayar.</param>
    public static QuickEntry? Parse(string? text, DateTime now)
    {
        var rest = $" {text?.Trim()} ";
        var today = DateOnly.FromDateTime(now);
        DateOnly? date = null;
        TimeOnly? start = null, end = null;
        TimeSpan? length = null;
        var repeat = Repeat.None;
        string? rule = null;

        var important = Take(@"!(?:yüksek|önemli|high|important)?(?=\s)") is not null;

        if (Take($@"(?:her|every)\s+({DayName})(?:\s+günü)?(?=\s)") is { } everyDay)
        {
            (repeat, date) = (Repeat.Weekly, Next(everyDay.Groups[1].Value));
        }
        else if (Take(@"(?:hafta\s+içi(?:\s+her\s+gün)?|her\s+iş\s+günü|every\s+weekday|weekdays)(?=\s)") is not null)
        {
            (repeat, rule) = (Repeat.Custom, RepeatRules.Weekdays);
        }
        else if (Take(@"(?:her\s+ay|every\s+month|monthly)(?=\s)") is not null)
        {
            (repeat, rule) = (Repeat.Custom, RepeatRules.Monthly);
        }
        else if (Take(@"(?:her\s+yıl|her\s+sene|every\s+year|yearly)(?=\s)") is not null)
        {
            (repeat, rule) = (Repeat.Custom, RepeatRules.Yearly);
        }
        else if (Take(@"(?:her\s+gün|every\s+day|daily)(?=\s)") is not null)
        {
            repeat = Repeat.Daily;
        }
        else if (Take(@"(?:her\s+hafta|every\s+week|weekly)(?=\s)") is not null)
        {
            repeat = Repeat.Weekly;
        }

        // Saat aralığı: "saat 9-11", "15:00–16:30", "6pm-8pm", "3-4pm". Yalın "5-6" metindir.
        if (Take(
            @"(saat\s+|at\s+|from\s+)?(\d{1,2})(?:[:.](\d{2}))?\s?(am|pm)?\s*(?:-|–|to)\s*(\d{1,2})(?:[:.](\d{2}))?\s?(am|pm)?(?:'\p{L}+)?(?=\s)",
            m => (m.Groups[1].Success || m.Groups[7].Success || (m.Groups[3].Success && m.Groups[6].Success && m.Value.Contains(':')))
                && Range(m) is not null) is { } between)
        {
            (start, end) = Range(between)!.Value;
        }
        else if (Take(@"(?:saat|at)\s+(\d{1,2})(?:[:.](\d{2}))?\s?(am|pm)?(?:'\p{L}+)?(?=\s)", m => Valid(m, 1, 3)) is { } said)
        {
            start = Time(said, 1, 3);
        }
        else if (Take(@"(?:at\s+)?(\d{1,2}):(\d{2})\s?(am|pm)?(?:'\p{L}+)?(?=\s)", m => Valid(m, 1, 3)) is { } clock)
        {
            start = Time(clock, 1, 3);
        }
        else if (Take(@"(\d{1,2})()\s?(am|pm)(?=\s)", m => Valid(m, 1, 3)) is { } half)
        {
            start = Time(half, 1, 3);
        }
        else if (Take(@"(\d{1,2})()()'(?:de|da|te|ta)(?=\s)", m => Valid(m, 1, 3)) is { } suffix)
        {
            start = Time(suffix, 1, 3);
        }

        if (start is not null && end is null
            && Take(@"(?:for\s+)?(\d{1,3})(?:[.,](5))?\s*(saat|sa|dakika|dk|hours?|h|minutes?|mins?|m)(?=\s)") is { } span)
        {
            var amount = int.Parse(span.Groups[1].Value, CultureInfo.InvariantCulture) + (span.Groups[2].Success ? 0.5 : 0);
            length = span.Groups[3].Value.ToLowerInvariant()[0] is 's' or 'h' ? TimeSpan.FromHours(amount) : TimeSpan.FromMinutes(amount);
        }

        date = FindDate() ?? date;
        var title = Spaces().Replace(rest, " ").Trim().Trim(',', '-', '–').Trim();
        if (title.Length == 0)
        {
            return null;
        }

        title = char.ToUpper(title[0], L.Culture) + title[1..];
        if (start is not { } from)
        {
            return new QuickEntry(title)
            {
                Date = date ?? (repeat == Repeat.None ? null : RepeatRules.FirstDay(rule, today)),
                Repeat = repeat,
                Rule = rule,
                IsImportant = important,
            };
        }

        var day = RepeatRules.FirstDay(rule, date ?? (from > TimeOnly.FromDateTime(now) ? today : today.AddDays(1)));
        var begins = day.ToDateTime(from);
        var ends = end is { } to ? day.ToDateTime(to) : begins + (length is { } l && l > TimeSpan.Zero ? l : TimeSpan.FromHours(1));
        return new QuickEntry(title)
        {
            Date = day,
            Start = begins,
            End = ends > begins ? ends : ends.AddDays(1), // 23:00–01:00
            Repeat = repeat,
            Rule = rule,
            IsImportant = important,
        };

        // Kabul edilmeyen ("25:80", "31 şubat") metinde kalır.
        Match? Take(string pattern, Func<Match, bool>? accepts = null)
        {
            var match = Regex.Match(rest, @"(?<=\s)" + pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success || accepts?.Invoke(match) == false)
            {
                return null;
            }

            rest = rest.Remove(match.Index, match.Length);
            return match;
        }

        DateOnly? FindDate()
        {
            if (Take(@"(?:bugün|today|bu\s+akşam|tonight)(?=\s)") is not null)
            {
                return today;
            }

            if (Take(@"(?:öbür\s+gün|the\s+day\s+after\s+tomorrow|day\s+after\s+tomorrow)(?=\s)") is not null)
            {
                return today.AddDays(2);
            }

            if (Take(@"(?:yarın|yarin|tomorrow)(?=\s)") is not null)
            {
                return today.AddDays(1);
            }

            if (Take(@"(\d{1,3})\s+gün\s+sonra(?=\s)") is { } later || Take(@"in\s+(\d{1,3})\s+days?(?=\s)") is { } inDays && (later = inDays) is not null)
            {
                return today.AddDays(int.Parse(later.Groups[1].Value, CultureInfo.InvariantCulture));
            }

            if (Take($@"(?:haftaya|gelecek|next)\s+({DayName})(?:\s+günü)?(?=\s)") is { } nextWeek)
            {
                var index = Find(Weekdays, nextWeek.Groups[1].Value);
                return WeekRange.Containing(today).AddWeeks(1).Monday.AddDays((index + 6) % 7);
            }

            DateOnly? found = null;
            if (Take($@"(?:on\s+)?(\d{{1,2}})\s+({MonthName})(?:'\p{{L}}+)?(?:\s+(\d{{4}}))?(?=\s)", m =>
                    (found = Calendar(m.Groups[1].Value, Find(Months, m.Groups[2].Value) + 1, m.Groups[3].Value)) is not null) is not null
                || Take($@"(?:on\s+)?({MonthName})\s+(\d{{1,2}})(?:st|nd|rd|th)?(?:,?\s+(\d{{4}}))?(?=\s)", m =>
                    (found = Calendar(m.Groups[2].Value, Find(Months, m.Groups[1].Value) + 1, m.Groups[3].Value)) is not null) is not null
                || Take(@"(?:on\s+)?(\d{1,2})[./](0?[1-9]|1[0-2])(?:[./](\d{4}))?(?=\s)", m =>
                    (found = Calendar(m.Groups[1].Value, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), m.Groups[3].Value)) is not null) is not null)
            {
                return found;
            }

            return Take($@"(?:on\s+)?({DayName})(?:\s+günü)?(?=\s)") is { } weekday ? Next(weekday.Groups[1].Value) : null;
        }

        DateOnly Next(string name) => today.AddDays((Find(Weekdays, name) - (int)today.DayOfWeek + 7) % 7);

        // Yıl yazılmadıysa geçmiş gün gelecek yılındır.
        DateOnly? Calendar(string dayText, int month, string yearText)
        {
            var dayNumber = int.Parse(dayText, CultureInfo.InvariantCulture);
            var year = yearText.Length == 4 ? int.Parse(yearText, CultureInfo.InvariantCulture) : today.Year;
            if (year is < 1 or > 9998 || dayNumber < 1 || dayNumber > DateTime.DaysInMonth(year, month))
            {
                return null;
            }

            var found = new DateOnly(year, month, dayNumber);
            return yearText.Length == 0 && found < today && dayNumber <= DateTime.DaysInMonth(year + 1, month) ? found.AddYears(1) : found;
        }
    }

    public EventDraft ToEvent() => new() { Title = Title, Start = Start!.Value, End = End!.Value, Repeat = Repeat, Rule = Rule };

    public TaskDraft ToTask() => new()
    {
        Title = Title,
        PlannedDate = Date,
        Repeat = Repeat switch
        {
            Repeat.None => null,
            Repeat.Daily => RepeatRules.Daily,
            Repeat.Weekly => RepeatRules.Weekly,
            _ => Rule,
        },
        Priority = IsImportant ? TaskPriority.High : TaskPriority.Normal,
    };

    /// <summary>"3-4pm" ikisi de öğleden sonradır, "11-1pm" sabah başlar.</summary>
    private static (TimeOnly Start, TimeOnly End)? Range(Match match)
    {
        if (Time(match, 5, 7) is not { } end)
        {
            return null;
        }

        var start = Time(match, 2, 4);
        if (!match.Groups[4].Success && match.Groups[7].Success
            && Time(match, 2, 7) is { } sameHalf && (start is null || sameHalf < end))
        {
            start = sameHalf;
        }

        return start is { } from ? (from, end) : null;
    }

    private static bool Valid(Match match, int hourGroup, int suffixGroup) => Time(match, hourGroup, suffixGroup) is not null;

    private static TimeOnly? Time(Match match, int hourGroup, int suffixGroup)
    {
        var hour = int.Parse(match.Groups[hourGroup].Value, CultureInfo.InvariantCulture);
        var minute = match.Groups[hourGroup + 1] is { Success: true, Length: > 0 } m ? int.Parse(m.Value, CultureInfo.InvariantCulture) : 0;
        switch (match.Groups[suffixGroup].Value.ToLowerInvariant())
        {
            case "pm" when hour < 12:
                hour += 12;
                break;
            case "am" when hour == 12:
                hour = 0;
                break;
        }

        return hour > 23 || minute > 59 ? null : new TimeOnly(hour, minute);
    }

    /// <summary>Uzun adlar önce: "pazartesi", "pazar" sanılmasın.</summary>
    private static string Any(string[][] names) => string.Join('|', names.SelectMany(n => n).OrderByDescending(n => n.Length));

    private static int Find(string[][] names, string name) =>
        Array.FindIndex(names, n => n.Contains(name, StringComparer.InvariantCultureIgnoreCase));

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
