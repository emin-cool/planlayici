using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml;

namespace Planlayici.Core;

/// <summary>İçe aktarılan dosyanın sonucu.</summary>
public sealed record ImportedCalendar(IReadOnlyList<EventAggregate> Events, int Unreadable);

/// <summary>
/// iCalendar (.ics) dosyası: Google, Outlook ve Apple takvimleriyle alışveriş. Kurallar Google eşitlemesiyle
/// aynı yoldan okunur; gösterilemeyen tekrar yanlış günlere konmaz, okunamadı sayılır.
/// </summary>
public static class CalendarFile
{
    private const string Day = "yyyyMMdd";
    private const string Moment = "yyyyMMdd'T'HHmmss";

    public static string Write(IEnumerable<EventAggregate> events, TimeZoneInfo zone, DateTimeOffset now)
    {
        var file = new StringBuilder();
        var stamp = now.UtcDateTime.ToString(Moment, CultureInfo.InvariantCulture) + "Z";
        Line("BEGIN:VCALENDAR");
        Line("VERSION:2.0");
        Line("PRODID:-//Planlayici//Planlayici//TR");
        Line("CALSCALE:GREGORIAN");
        foreach (var item in events)
        {
            Event(item, item.Root, null);
            foreach (var changed in item.Overrides)
            {
                Event(item, changed, changed.OccurrenceDate);
            }
        }

        Line("END:VCALENDAR");
        return file.ToString();

        void Event(EventAggregate item, EventRecord record, DateOnly? occurrence)
        {
            var root = item.Root;
            var repeats = root.Repeat != Repeat.None;
            Line("BEGIN:VEVENT");
            Line($"UID:{root.Id:D}@planlayici");
            Line($"DTSTAMP:{stamp}");
            if (occurrence is { } date)
            {
                Line("RECURRENCE-ID" + Start(Occurrences.TimingAt(root.Timing, date, zone), repeats));
            }

            Line("DTSTART" + Start(record.Timing, repeats));
            Line("DTEND" + End(record.Timing, repeats));
            Line($"SUMMARY:{Escape(record.Title)}");
            Text("LOCATION", record.Location);
            Text("DESCRIPTION", record.Note);
            if (occurrence is null && repeats)
            {
                var body = EventMapping.ToRemote(EventMapping.FromLocal(item), "", ["rule"], zone);
                Line(body["recurrence"]!.AsArray()[0]!.GetValue<string>());
                foreach (var skipped in item.Skipped)
                {
                    Line("EXDATE" + Start(Occurrences.TimingAt(root.Timing, skipped, zone), repeats));
                }
            }

            if (record.ReminderMinutes is { } minutes)
            {
                Line("BEGIN:VALARM");
                Line("ACTION:DISPLAY");
                Line($"DESCRIPTION:{Escape(record.Title)}");
                Line($"TRIGGER:-PT{minutes}M");
                Line("END:VALARM");
            }

            Line("END:VEVENT");
        }

        void Text(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                Line($"{name}:{Escape(value)}");
            }
        }

        // Satır en çok 75 bayt; devamı boşlukla başlar.
        void Line(string text)
        {
            var bytes = 0;
            foreach (var rune in text.EnumerateRunes())
            {
                if (bytes + rune.Utf8SequenceLength > 73)
                {
                    file.Append("\r\n ");
                    bytes = 1;
                }

                file.Append(rune.ToString());
                bytes += rune.Utf8SequenceLength;
            }

            file.Append("\r\n");
        }

        string Start(EventTiming timing, bool repeats) => timing is AllDaySpan days
            ? $";VALUE=DATE:{days.First.ToString(Day, CultureInfo.InvariantCulture)}"
            : At(((TimedSpan)timing).StartUtc, ((TimedSpan)timing).TimeZoneId, repeats);

        string End(EventTiming timing, bool repeats) => timing is AllDaySpan days
            ? $";VALUE=DATE:{days.Last.AddDays(1).ToString(Day, CultureInfo.InvariantCulture)}"
            : At(((TimedSpan)timing).EndUtc, ((TimedSpan)timing).TimeZoneId, repeats);

        // Tekrarlayan kayıt yerel saatle yürür; yaz saatinde kaymaması için dilimiyle yazılır.
        string At(DateTime utc, string id, bool repeats) => repeats
            ? $";TZID={id}:{LocalTime.FromUtc(utc, LocalTime.Find(id, zone)).ToString(Moment, CultureInfo.InvariantCulture)}"
            : $":{utc.ToString(Moment, CultureInfo.InvariantCulture)}Z";
    }

    /// <exception cref="FormatException">Dosya takvim dosyası değil.</exception>
    public static ImportedCalendar Read(string text, TimeZoneInfo zone)
    {
        var lines = text.ReplaceLineEndings("\n").Replace("\n ", "").Replace("\n\t", "").Split('\n');
        if (!lines.Any(l => l.Trim().Equals("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase)))
        {
            throw new FormatException(L.T("Bu bir takvim dosyası (.ics) değil."));
        }

        var masters = new Dictionary<string, (JsonObject Body, int? Reminder)>();
        var instances = new List<(string Uid, JsonObject Body)>();
        var unreadable = 0;
        foreach (var block in Blocks(lines))
        {
            try
            {
                var (uid, body, reminder) = Convert(block, zone);
                if (body["originalStartTime"] is null)
                {
                    masters[uid] = (body, reminder);
                }
                else
                {
                    instances.Add((uid, body));
                }
            }
            catch (Exception e) when (e is FormatException or ArgumentException or OverflowException)
            {
                unreadable++;
            }
        }

        var events = new List<EventAggregate>();
        foreach (var (uid, (body, reminder)) in masters)
        {
            try
            {
                if (EventMapping.FromRemote(null, body, instances.Where(i => i.Uid == uid).Select(i => i.Body), zone) is { } snapshot)
                {
                    var item = EventMapping.ToLocal(snapshot, null, IdOf(uid));
                    events.Add(item with { Root = item.Root with { ReminderMinutes = reminder } });
                    continue;
                }
            }
            catch (Exception e) when (e is FormatException or ArgumentException)
            {
            }

            unreadable++;
        }

        return new ImportedCalendar(events, unreadable);
    }

    private static IEnumerable<List<(string Name, string Parameters, string Value)>> Blocks(string[] lines)
    {
        List<(string, string, string)>? block = null;
        var inner = "";
        foreach (var line in lines)
        {
            var colon = Colon(line);
            if (colon < 0)
            {
                continue;
            }

            var head = line[..colon].Split(';', 2);
            var (name, value) = (head[0].Trim().ToUpperInvariant(), line[(colon + 1)..]);
            var kind = value.Trim().ToUpperInvariant();
            switch (name)
            {
                case "BEGIN" when kind == "VEVENT":
                    (block, inner) = ([], "");
                    break;
                case "END" when kind == "VEVENT" && block is not null:
                    yield return block;
                    block = null;
                    break;
                case "BEGIN" or "END":
                    inner = name == "BEGIN" ? kind : "";
                    break;
                default:
                    // Alarmın kendi açıklaması etkinliğin notunu ezmesin.
                    if (inner.Length == 0 || name == "TRIGGER")
                    {
                        block?.Add((name, head.Length == 2 ? head[1] : "", value));
                    }

                    break;
            }
        }
    }

    /// <summary>Parametre değerindeki tırnaklı iki nokta ayraç değildir.</summary>
    private static int Colon(string line)
    {
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            quoted ^= line[i] == '"';
            if (line[i] == ':' && !quoted)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Dosyadaki kaydı eşitlemenin okuduğu biçime çevirir.</summary>
    private static (string Uid, JsonObject Body, int? Reminder) Convert(
        List<(string Name, string Parameters, string Value)> block, TimeZoneInfo zone)
    {
        var start = Find("DTSTART") ?? throw new FormatException();
        var body = new JsonObject
        {
            ["summary"] = Unescape(Find("SUMMARY")?.Value),
            ["location"] = Unescape(Find("LOCATION")?.Value),
            ["description"] = Unescape(Find("DESCRIPTION")?.Value),
            ["start"] = Point(start),
            ["status"] = Find("STATUS")?.Value.Trim().ToLowerInvariant(),
        };

        if (Find("DTEND") is { } end)
        {
            body["end"] = Point(end);
        }
        else
        {
            var length = Find("DURATION") is { } duration ? XmlConvert.ToTimeSpan(duration.Value.Trim()) : TimeSpan.Zero;
            var from = Point(start);
            if (from["date"] is { } day)
            {
                var last = DateOnly.Parse(day.GetValue<string>(), CultureInfo.InvariantCulture).AddDays(Math.Max(1, length.Days));
                from["date"] = last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            else
            {
                var moment = DateTimeOffset.Parse(from["dateTime"]!.GetValue<string>(), CultureInfo.InvariantCulture) + length;
                from["dateTime"] = moment.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            }

            body["end"] = from;
        }

        if (Find("RECURRENCE-ID") is { } original)
        {
            body["originalStartTime"] = Point(original);
        }
        else
        {
            var recurrence = block
                .Where(p => p.Name is "RRULE" or "EXDATE" or "RDATE" or "EXRULE")
                .Select(p => (JsonNode)$"{p.Name}:{p.Value.Trim()}")
                .ToArray();
            if (recurrence.Length > 0)
            {
                body["recurrence"] = new JsonArray(recurrence);
            }
        }

        int? reminder = null;
        if (Find("TRIGGER") is { } trigger && trigger.Value.Trim() is ['-', 'P', ..] before)
        {
            reminder = (int)XmlConvert.ToTimeSpan(before[1..]).TotalMinutes;
        }

        var uid = Find("UID")?.Value.Trim() is { Length: > 0 } id ? id : $"{start.Value}|{Find("SUMMARY")?.Value}";
        return (uid, body, reminder);

        (string Name, string Parameters, string Value)? Find(string name) =>
            block.Where(p => p.Name == name).Select(p => ((string, string, string)?)p).FirstOrDefault();

        JsonObject Point((string Name, string Parameters, string Value) property)
        {
            var value = property.Value.Trim();
            if (value.Length == 8)
            {
                return new JsonObject
                {
                    ["date"] = DateOnly.ParseExact(value, Day, CultureInfo.InvariantCulture).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                };
            }

            var id = property.Parameters.Split(';').FirstOrDefault(p => p.StartsWith("TZID=", StringComparison.OrdinalIgnoreCase));
            var local = id is null ? zone : LocalTime.Find(id[5..].Trim('"'), zone);
            var moment = DateTime.ParseExact(value.TrimEnd('Z'), Moment, CultureInfo.InvariantCulture);
            var utc = value.EndsWith('Z') ? moment : LocalTime.ToUtc(moment, local);
            return new JsonObject
            {
                ["dateTime"] = utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                ["timeZone"] = LocalTime.IdOf(local),
            };
        }
    }

    /// <summary>Aynı dosya ikinci kez alınınca kayıtlar çoğalmasın: kimlik dosyadaki UID'den gelir.</summary>
    private static Guid IdOf(string uid) => Guid.TryParse(uid.Split('@')[0], out var own)
        ? own
        : new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(uid)).AsSpan(0, 16));

    private static string Escape(string text) => text.ReplaceLineEndings("\n")
        .Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\n", "\\n");

    private static string? Unescape(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var result = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            result.Append(text[i] == '\\' && i + 1 < text.Length
                ? text[++i] is 'n' or 'N' ? '\n' : text[i]
                : text[i]);
        }

        return result.ToString();
    }
}
