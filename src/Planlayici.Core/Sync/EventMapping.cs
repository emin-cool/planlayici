using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Planlayici.Core;

/// <summary>
/// Yerel etkinlik bütünü ile Google Calendar kaydı arasındaki çeviri. Serinin değişen örnekleri
/// "2027-01-05/title" gibi adlarla aynı görüntüde durur. Görev bağı yerelde kalır.
/// </summary>
internal static partial class EventMapping
{
    public const string Skipped = "skipped";
    public const string Changed = "changed";
    public static string UntitledText => L.T("(Başlıksız)");
    private const string ExcludedDates = "_exdates";

    /// <summary>Google'daki e-posta hatırlatmaları; uygulamada karşılığı yok, yazarken geri konur.</summary>
    private const string EmailReminders = "_emails";
    private const int LongestReminder = 40320; // Google'ın sınırı: dört hafta.
    private const string DateText = "yyyy-MM-dd";
    private const string BasicDate = "yyyyMMdd";
    private const string BasicTime = "yyyyMMdd'T'HHmmss";
    private const string UtcText = "yyyy-MM-dd'T'HH:mm:ss'Z'";
    private static readonly string[] OwnFields = ["title", "location", "note", "color", "time", "rule", "until", EmailReminders];

    public static bool IsOwn(string key) => !key.Contains('/');

    public static string Prefix(DateOnly date) => Format(date) + "/";

    /// <summary>Görüntüde atlanan ya da değiştirilen günler.</summary>
    public static IEnumerable<DateOnly> DatesOf(Snapshot snapshot) => snapshot.Keys
        .Where(k => k.EndsWith("/state", StringComparison.Ordinal))
        .Select(k => DateOnly.ParseExact(k[..DateText.Length], DateText, CultureInfo.InvariantCulture));

    public static Snapshot FromLocal(EventAggregate item)
    {
        var result = new Snapshot();
        Put(result, "", item.Root);
        if (item.Root.Repeat == Repeat.None)
        {
            return result;
        }

        result["rule"] = item.Root.Repeat switch
        {
            Repeat.Daily => "FREQ=DAILY",
            Repeat.Weekly => "FREQ=WEEKLY",
            _ => item.Root.Rule,
        };
        result["until"] = item.Root.RepeatUntil is { } until ? Format(until) : null;
        foreach (var changed in item.Overrides)
        {
            var prefix = Prefix(changed.OccurrenceDate!.Value);
            result[prefix + "state"] = Changed;
            Put(result, prefix, changed);
        }

        foreach (var date in item.Skipped)
        {
            result[Prefix(date) + "state"] = Skipped;
        }

        return result;
    }

    /// <summary>Görev bağı ve örneklerin kimlikleri eldeki kayıttan korunur.</summary>
    public static EventAggregate ToLocal(Snapshot snapshot, EventAggregate? current, Guid id)
    {
        var rule = snapshot["rule"];
        var repeat = rule switch
        {
            null => Repeat.None,
            "FREQ=DAILY" => Repeat.Daily,
            "FREQ=WEEKLY" => Repeat.Weekly,
            _ => Repeat.Custom,
        };
        var root = Read(snapshot, "", id) with
        {
            Repeat = repeat,
            Rule = repeat == Repeat.Custom ? rule : null,
            RepeatUntil = repeat != Repeat.None && snapshot["until"] is { } until ? ParseDate(until) : null,
            TaskId = current?.Root.TaskId,
            Calendar = current?.Root.Calendar,
        };
        if (repeat == Repeat.None)
        {
            return new EventAggregate(root);
        }

        var dates = DatesOf(snapshot).ToLookup(d => snapshot[Prefix(d) + "state"]);
        return new EventAggregate(root)
        {
            Skipped = dates[Skipped].ToList(),
            Overrides = dates[Changed].Select(date =>
            {
                var known = current?.Overrides.FirstOrDefault(o => o.OccurrenceDate == date);
                return Read(snapshot, Prefix(date), known?.Id ?? Guid.NewGuid()) with
                {
                    OccurrenceDate = date,
                };
            }).ToList(),
        };
    }

    /// <summary>Birleştirmeden sonra anlamsız kalan örnek alanlarını atar.</summary>
    public static Snapshot Tidy(Snapshot snapshot) => snapshot.Where(key =>
    {
        if (IsOwn(key))
        {
            return key != "until" || snapshot["rule"] is not null;
        }

        var prefix = key[..(DateText.Length + 1)];
        return snapshot["rule"] is not null && snapshot[prefix + "state"] switch
        {
            Skipped => key == prefix + "state",
            Changed => snapshot[prefix + "title"] is not null && snapshot[prefix + "time"] is not null,
            _ => false,
        };
    });

    /// <summary>Örneğin seriden gelen, değiştirilmemiş hali.</summary>
    public static Snapshot Default(EventRecord root, DateOnly date, TimeZoneInfo viewer)
    {
        var result = new Snapshot();
        Put(result, Prefix(date), root with { Timing = Occurrences.TimingAt(root.Timing, date, viewer) });
        return result;
    }

    /// <summary>
    /// Google'dan gelen parçaları son bilinen hale işler. Seri gelmeden yalnız bir örneği gelebilir. Tekrar
    /// kuralı uygulamanın gösteremeyeceği türdense null.
    /// </summary>
    /// <param name="calendarColor">Kendi rengi olmayan kaydın rengi.</param>
    public static Snapshot? FromRemote(
        Snapshot? known, JsonObject? master, IEnumerable<JsonObject> instances, TimeZoneInfo viewer,
        EventColor calendarColor = EventColor.Sage)
    {
        var result = known?.Where(_ => true) ?? new Snapshot();
        if (master is not null)
        {
            if (!ReadMaster(result, master, viewer, calendarColor))
            {
                return null;
            }

            result = Tidy(result);
        }

        foreach (var instance in instances)
        {
            if (instance["originalStartTime"] is not JsonObject original
                || OccurrenceDate(result, original, viewer) is not { } date)
            {
                continue;
            }

            var prefix = Prefix(date);
            result = result.Where(k => !k.StartsWith(prefix, StringComparison.Ordinal));
            if (instance.Text("status") == "cancelled")
            {
                result[prefix + "state"] = Skipped;
            }
            else if (ReadFields(result, prefix, instance, viewer, calendarColor))
            {
                result[prefix + "state"] = Changed;
            }
        }

        return result;
    }

    /// <summary>Değişen alanların Google'a yazılacak karşılığı.</summary>
    /// <param name="keys">Öneksiz alan adları.</param>
    public static JsonObject ToRemote(Snapshot snapshot, string prefix, IReadOnlyCollection<string> keys, TimeZoneInfo viewer)
    {
        var body = new JsonObject();
        foreach (var (key, name) in new[] { ("title", "summary"), ("location", "location"), ("note", "description") })
        {
            if (keys.Contains(key))
            {
                body[name] = snapshot[prefix + key];
            }
        }

        if (keys.Contains("color"))
        {
            body["colorId"] = snapshot[prefix + "color"] switch
            {
                nameof(EventColor.Ice) => "7",
                nameof(EventColor.Sand) => "5",
                nameof(EventColor.Amber) => "6",
                nameof(EventColor.Coral) => "11",
                nameof(EventColor.Rose) => "4",
                nameof(EventColor.Lilac) => "3",
                nameof(EventColor.Stone) => "8",
                _ => "2",
            };
        }

        if (keys.Contains("reminder"))
        {
            var overrides = new JsonArray();
            if (snapshot[prefix + "reminder"] is { } minutes)
            {
                overrides.Add(Reminder("popup", Math.Min(int.Parse(minutes, CultureInfo.InvariantCulture), LongestReminder)));
            }

            foreach (var email in (snapshot[prefix + EmailReminders] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                overrides.Add(Reminder("email", int.Parse(email, CultureInfo.InvariantCulture)));
            }

            body["reminders"] = new JsonObject { ["useDefault"] = false, ["overrides"] = overrides };
        }

        var timing = ParseTiming(snapshot[prefix + "time"]!);
        if (keys.Contains("time"))
        {
            (body["start"], body["end"]) = timing is AllDaySpan days
                ? (Day(days.First), Day(days.Last.AddDays(1)))
                : (Moment((TimedSpan)timing, ((TimedSpan)timing).StartUtc), Moment((TimedSpan)timing, ((TimedSpan)timing).EndUtc));
        }

        // Günler kuralın içindedir; seri taşınınca kural da yeniden yazılmalı.
        if (keys.Contains("rule") || keys.Contains("until") || (keys.Contains("time") && snapshot["rule"] is not null && prefix == ""))
        {
            body["recurrence"] = snapshot["rule"] is { } rule
                ? new JsonArray($"RRULE:{rule}{UntilPart(snapshot["until"], timing, viewer)}")
                : null;
        }

        return body;

        static JsonNode Reminder(string method, int minutes) => new JsonObject { ["method"] = method, ["minutes"] = minutes };

        static JsonObject Day(DateOnly date) => new() { ["date"] = Format(date), ["dateTime"] = null, ["timeZone"] = null };

        JsonObject Moment(TimedSpan span, DateTime utc) => new()
        {
            ["date"] = null,
            ["dateTime"] = utc.ToString(UtcText, CultureInfo.InvariantCulture),
            ["timeZone"] = span.TimeZoneId,
        };
    }

    /// <summary>Google'daki takvim rengine en yakın uygulama rengi.</summary>
    /// <param name="hex">"#9fe1e7"; okunamıyorsa yeşil.</param>
    public static EventColor NearestColor(string? hex)
    {
        if (hex is not { Length: 7 } || !int.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            return EventColor.Sage;
        }

        var color = System.Drawing.Color.FromArgb(rgb);
        var strongest = Math.Max(color.R, Math.Max(color.G, color.B));
        var weakest = Math.Min(color.R, Math.Min(color.G, color.B));
        if (strongest - weakest < 0.12 * 255)
        {
            return EventColor.Stone;
        }

        return color.GetHue() switch
        {
            < 18 or >= 345 => EventColor.Coral,
            < 42 => EventColor.Amber,
            < 66 => EventColor.Sand,
            < 172 => EventColor.Sage,
            < 238 => EventColor.Ice,
            < 295 => EventColor.Lilac,
            _ => EventColor.Rose,
        };
    }

    /// <summary>Hatırlatma yazılınca Google'daki e-posta hatırlatmaları silinmesin.</summary>
    public static void KeepEmails(Snapshot target, Snapshot remote) => target[EmailReminders] = remote[EmailReminders];

    /// <summary>Kuralı değiştirmeden atlanan günlerden birini geri açar.</summary>
    /// <returns>Gün kuralın kendisinde atlanmamışsa null.</returns>
    public static JsonObject? WithoutExcluded(Snapshot remote, DateOnly date, TimeZoneInfo viewer)
    {
        var excluded = Excluded(remote).ToList();
        if (!excluded.Remove(date))
        {
            return null;
        }

        var timing = ParseTiming(remote["time"]!);
        var body = ToRemote(remote, "", ["rule"], viewer);
        foreach (var other in excluded)
        {
            body["recurrence"]!.AsArray().Add(timing is AllDaySpan
                ? $"EXDATE;VALUE=DATE:{other.ToString(BasicDate, CultureInfo.InvariantCulture)}"
                : $"EXDATE:{StartOn(timing, other, viewer).ToString(BasicTime, CultureInfo.InvariantCulture)}Z");
        }

        return body;
    }

    /// <summary>Örneğin serideki asıl başlangıcı, Google'ın yazdığı biçimde.</summary>
    public static string OriginalStart(Snapshot snapshot, DateOnly date, TimeZoneInfo viewer) =>
        ParseTiming(snapshot["time"]!) is TimedSpan timing
            ? StartOn(timing, date, viewer).ToString(UtcText, CultureInfo.InvariantCulture)
            : Format(date);

    public static DateOnly? OccurrenceDate(Snapshot series, JsonObject original, TimeZoneInfo viewer)
    {
        if (original.Text("date") is { } day)
        {
            return ParseDate(day);
        }

        if (original.Text("dateTime") is not { } moment || series["time"] is not { } time)
        {
            return null;
        }

        var zone = ParseTiming(time) is TimedSpan span ? LocalTime.Find(span.TimeZoneId, viewer) : viewer;
        return DateOnly.FromDateTime(LocalTime.FromUtc(ParseMoment(moment), zone));
    }

    /// <summary>"30 Ara 10:00"; çakışma notunda gösterilir.</summary>
    public static string Describe(string time, TimeZoneInfo viewer) => ParseTiming(time) switch
    {
        AllDaySpan span => span.First.ToString("d MMM", L.Culture),
        TimedSpan span => LocalTime.FromUtc(span.StartUtc, viewer).ToString("d MMM HH:mm", L.Culture),
        _ => time,
    };

    private static void Put(Snapshot target, string prefix, EventRecord record)
    {
        target[prefix + "title"] = record.Title;
        target[prefix + "location"] = Clean(record.Location);
        target[prefix + "note"] = Clean(record.Note);
        target[prefix + "color"] = record.Color.ToString();
        target[prefix + "reminder"] = record.ReminderMinutes?.ToString(CultureInfo.InvariantCulture);
        target[prefix + "time"] = record.Timing switch
        {
            AllDaySpan span => $"{Format(span.First)}|{Format(span.Last)}",
            TimedSpan span => string.Join('|', Utc(span.StartUtc), Utc(span.EndUtc), span.TimeZoneId),
            _ => throw new InvalidOperationException(),
        };
    }

    private static EventRecord Read(Snapshot snapshot, string prefix, Guid id) => new()
    {
        Id = id,
        Title = snapshot[prefix + "title"]!,
        Timing = ParseTiming(snapshot[prefix + "time"]!),
        Color = Enum.TryParse<EventColor>(snapshot[prefix + "color"], out var color) ? color : EventColor.Sage,
        Location = snapshot[prefix + "location"],
        Note = snapshot[prefix + "note"],
        ReminderMinutes = snapshot[prefix + "reminder"] is { } minutes ? int.Parse(minutes, CultureInfo.InvariantCulture) : null,
    };

    private static bool ReadMaster(Snapshot target, JsonObject master, TimeZoneInfo viewer, EventColor calendarColor)
    {
        foreach (var date in Excluded(target).ToList())
        {
            target[Prefix(date) + "state"] = null;
        }

        foreach (var key in OwnFields.Append(ExcludedDates))
        {
            target[key] = null;
        }

        if (!ReadFields(target, "", master, viewer, calendarColor))
        {
            return false;
        }

        var lines = (master["recurrence"] as JsonArray ?? []).Select(l => l!.GetValue<string>()).ToList();
        if (lines.Count == 0)
        {
            return true;
        }

        var timing = ParseTiming(target["time"]!);
        var zone = timing is TimedSpan span ? LocalTime.Find(span.TimeZoneId, viewer) : viewer;
        var excluded = new List<DateOnly>();
        foreach (var line in lines)
        {
            var colon = line.IndexOf(':');
            var name = colon < 0 ? "" : line[..colon].Split(';')[0].ToUpperInvariant();
            var value = line[(colon + 1)..];
            if (name == "EXDATE")
            {
                excluded.AddRange(value.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(d => DayOf(d.Trim(), zone)));
            }
            else if (name != "RRULE" || target["rule"] is not null || !ReadRule(target, value, timing, zone))
            {
                return false; // RDATE, EXRULE, ikinci kural ya da bilinmeyen parça.
            }
        }

        if (target["rule"] is null)
        {
            return false;
        }

        target[ExcludedDates] = excluded.Count == 0 ? null : string.Join(',', excluded.Distinct().Order().Select(Format));
        foreach (var date in excluded)
        {
            target[Prefix(date) + "state"] ??= Skipped;
        }

        return true;
    }

    private static bool ReadRule(Snapshot target, string text, EventTiming timing, TimeZoneInfo zone)
    {
        if (RecurrenceRule.TryParse(text) is null)
        {
            return false;
        }

        var parts = text.ToUpperInvariant().Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var until = parts.Find(p => p.StartsWith("UNTIL=", StringComparison.Ordinal));
        parts.RemoveAll(p => p.StartsWith("UNTIL=", StringComparison.Ordinal) || p == "INTERVAL=1");
        var hasInterval = parts.Exists(p => p.StartsWith("INTERVAL=", StringComparison.Ordinal));
        if (!hasInterval)
        {
            parts.RemoveAll(p => p.StartsWith("WKST=", StringComparison.Ordinal));
        }

        // "Her hafta aynı gün" uygulamanın kendi haftalık tekrarıdır.
        var first = Occurrences.FirstDate(timing, zone);
        if (!hasInterval && parts.Contains("FREQ=WEEKLY") && parts.Count == 2)
        {
            parts.Remove($"BYDAY={first.DayOfWeek.ToString()[..2].ToUpperInvariant()}");
        }

        target["rule"] = string.Join(';', parts);
        if (until is not null)
        {
            var value = until["UNTIL=".Length..];
            var last = DayOf(value, zone);
            if (timing is TimedSpan span && value.EndsWith('Z')
                && UtcOf(value) < StartOn(span, last, zone))
            {
                last = last.AddDays(-1); // Sınır, o günkü örnekten önce.
            }

            target["until"] = Format(last);
        }

        return true;
    }

    private static bool ReadFields(
        Snapshot target, string prefix, JsonObject item, TimeZoneInfo viewer, EventColor calendarColor)
    {
        if (item["start"] is not JsonObject start || item["end"] is not JsonObject end)
        {
            return false;
        }

        if (start.Text("date") is { } day)
        {
            var first = ParseDate(day);
            var last = end.Text("date") is { } after ? ParseDate(after).AddDays(-1) : first;
            target[prefix + "time"] = $"{Format(first)}|{Format(last < first ? first : last)}";
        }
        else if (start.Text("dateTime") is { } from && end.Text("dateTime") is { } to)
        {
            var (startUtc, endUtc) = (ParseMoment(from), ParseMoment(to));
            endUtc = endUtc > startUtc ? endUtc : startUtc.AddMinutes(1); // Süresi olmayan kayıt da görünsün.
            target[prefix + "time"] = string.Join(
                '|', Utc(startUtc), Utc(endUtc), start.Text("timeZone") ?? LocalTime.IdOf(viewer));
        }
        else
        {
            return false;
        }

        target[prefix + "title"] = Clean(item.Text("summary")) ?? UntitledText;
        target[prefix + "location"] = Clean(item.Text("location"));
        target[prefix + "note"] = Clean(PlainText(item.Text("description")));
        target[prefix + "color"] = (item.Text("colorId") switch
        {
            "2" or "10" => EventColor.Sage,
            "7" or "9" => EventColor.Ice,
            "5" => EventColor.Sand,
            "6" => EventColor.Amber,
            "11" => EventColor.Coral,
            "4" => EventColor.Rose,
            "1" or "3" => EventColor.Lilac,
            "8" => EventColor.Stone,
            _ => calendarColor,
        }).ToString();
        ReadReminders(target, prefix, item);
        return true;
    }

    /// <summary>
    /// Takvimin varsayılanı "hatırlatma yok" okunur; yoksa Google'daki her kayıt burada da bildirim verirdi.
    /// Birden çok bildirimden başlangıca en yakını alınır.
    /// </summary>
    private static void ReadReminders(Snapshot target, string prefix, JsonObject item)
    {
        if (item["reminders"] is not JsonObject reminders)
        {
            if (prefix.Length > 0)
            {
                target[prefix + "reminder"] = target["reminder"];
            }

            return;
        }

        var overrides = (reminders["overrides"] as JsonArray ?? []).OfType<JsonObject>()
            .Where(o => o["minutes"] is not null).ToLookup(o => o.Text("method"), o => (int)o["minutes"]!);
        target[prefix + "reminder"] = overrides["popup"].Any()
            ? overrides["popup"].Min().ToString(CultureInfo.InvariantCulture)
            : null;
        if (prefix.Length == 0 && overrides["email"].Any())
        {
            target[EmailReminders] = string.Join(',', overrides["email"]);
        }
    }

    /// <summary>Google notları HTML taşıyabilir; etiketler ekranda görünmesin.</summary>
    private static string? PlainText(string? text)
    {
        if (text is null || !Tag().IsMatch(text))
        {
            return text;
        }

        return WebUtility.HtmlDecode(Tag().Replace(LineBreak().Replace(text, "\n"), ""));
    }

    [GeneratedRegex(@"</?[a-zA-Z][^<>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"<br\s*/?>|</(p|div|li|ul|ol|h\d)>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreak();

    private static string? Clean(string? text)
    {
        text = text?.ReplaceLineEndings("\n").Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static IEnumerable<DateOnly> Excluded(Snapshot snapshot) =>
        (snapshot[ExcludedDates] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(ParseDate);

    private static string UntilPart(string? until, EventTiming timing, TimeZoneInfo viewer)
    {
        if (until is null)
        {
            return "";
        }

        var last = ParseDate(until);
        if (timing is not TimedSpan span)
        {
            return $";UNTIL={last.ToString(BasicDate, CultureInfo.InvariantCulture)}";
        }

        var end = LocalTime.ToUtc(last.ToDateTime(new TimeOnly(23, 59, 59)), LocalTime.Find(span.TimeZoneId, viewer));
        return $";UNTIL={end.ToString(BasicTime, CultureInfo.InvariantCulture)}Z";
    }

    private static DateTime StartOn(EventTiming timing, DateOnly date, TimeZoneInfo viewer) =>
        ((TimedSpan)Occurrences.TimingAt(timing, date, viewer)).StartUtc;

    /// <summary>"20270105", "20270105T100000" ya da "20270105T070000Z" hangi güne düşüyor?</summary>
    private static DateOnly DayOf(string value, TimeZoneInfo zone) => value.EndsWith('Z')
        ? DateOnly.FromDateTime(LocalTime.FromUtc(UtcOf(value), zone))
        : DateOnly.ParseExact(value[..8], BasicDate, CultureInfo.InvariantCulture);

    private static DateTime UtcOf(string value) => DateTime.ParseExact(
        value.TrimEnd('Z'), BasicTime, CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private static EventTiming ParseTiming(string text)
    {
        var parts = text.Split('|');
        return parts.Length == 2
            ? new AllDaySpan(ParseDate(parts[0]), ParseDate(parts[1]))
            : new TimedSpan(ParseMoment(parts[0]), ParseMoment(parts[1]), parts[2]);
    }

    private static DateTime ParseMoment(string text) =>
        DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).UtcDateTime;

    private static string Utc(DateTime utc) => utc.ToString(UtcText, CultureInfo.InvariantCulture);

    private static string Format(DateOnly date) => date.ToString(DateText, CultureInfo.InvariantCulture);

    private static DateOnly ParseDate(string text) => DateOnly.ParseExact(text, DateText, CultureInfo.InvariantCulture);
}
