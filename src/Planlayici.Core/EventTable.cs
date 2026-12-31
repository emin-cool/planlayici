using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Planlayici.Core;

/// <summary>Etkinliklerin SQLite karşılığı. İşlemi (transaction) her zaman <see cref="PlannerData"/> açar.</summary>
internal static class EventTable
{
    private const string UtcFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    public static IReadOnlyList<EventAggregate> Load(SqliteTransaction transaction)
    {
        var roots = new List<EventRecord>();
        var overrides = new List<(Guid Series, EventRecord Record)>();
        using (var command = transaction.Command("""
            SELECT id, title, color, location, note, start_utc, end_utc, time_zone,
                   start_date, end_date, repeat, repeat_until, series_id, occurrence_date, task_id,
                   rule, reminder_minutes, calendar
            FROM events
            """))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                var record = Read(reader);
                if (reader.IsDBNull(12))
                {
                    roots.Add(record);
                }
                else
                {
                    overrides.Add((reader.Id(12), record));
                }
            }
        }

        var skipped = new List<(Guid Series, DateOnly Date)>();
        using (var command = transaction.Command("SELECT series_id, occurrence_date FROM skipped_occurrences"))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                skipped.Add((reader.Id(0), Sql.ParseDate(reader.GetString(1))));
            }
        }

        var overridesBySeries = overrides.ToLookup(o => o.Series, o => o.Record);
        var skippedBySeries = skipped.ToLookup(s => s.Series, s => s.Date);
        return roots
            .Select(root => new EventAggregate(root)
            {
                Overrides = overridesBySeries[root.Id].ToList(),
                Skipped = skippedBySeries[root.Id].ToList(),
            })
            .ToList();
    }

    /// <summary>
    /// Kaydın yerine yenisini koyar; null silmek demektir. Aynı kimlikle yinelenen kayıt ikinci bir etkinlik
    /// üretmez.
    /// </summary>
    public static void Replace(SqliteTransaction transaction, Guid rootId, EventAggregate? next)
    {
        transaction.Run("DELETE FROM events WHERE id = $id", ("$id", Sql.Key(rootId))); // Bağlı satırlar da silinir.
        if (next is null)
        {
            return;
        }

        Insert(transaction, next.Root, seriesId: null);
        foreach (var changed in next.Overrides)
        {
            Insert(transaction, changed, rootId);
        }

        foreach (var date in next.Skipped)
        {
            transaction.Run(
                "INSERT INTO skipped_occurrences (series_id, occurrence_date) VALUES ($id, $date)",
                ("$id", Sql.Key(rootId)),
                ("$date", Sql.Text(date)));
        }
    }

    private static void Insert(SqliteTransaction transaction, EventRecord record, Guid? seriesId)
    {
        var timed = record.Timing as TimedSpan;
        var days = record.Timing as AllDaySpan;

        // Görev bu arada başka bir pencerede silindiyse etkinlik bağsız kaydolur, kaybolmaz.
        transaction.Run(
            """
            INSERT INTO events (id, title, color, location, note, start_utc, end_utc, time_zone,
                                start_date, end_date, repeat, repeat_until, series_id, occurrence_date,
                                rule, reminder_minutes, calendar, task_id)
            VALUES ($id, $title, $color, $location, $note, $startUtc, $endUtc, $timeZone,
                    $startDate, $endDate, $repeat, $repeatUntil, $seriesId, $occurrenceDate,
                    $rule, $reminder, $calendar,
                    (SELECT id FROM tasks WHERE id = $taskId))
            """,
            ("$id", Sql.Key(record.Id)),
            ("$title", record.Title),
            ("$color", record.Color.ToString()),
            ("$location", record.Location),
            ("$note", record.Note),
            ("$startUtc", timed?.StartUtc.ToString(UtcFormat, CultureInfo.InvariantCulture)),
            ("$endUtc", timed?.EndUtc.ToString(UtcFormat, CultureInfo.InvariantCulture)),
            ("$timeZone", timed?.TimeZoneId),
            ("$startDate", Sql.Text(days?.First)),
            ("$endDate", Sql.Text(days?.Last)),
            ("$repeat", record.Repeat.ToString()),
            ("$repeatUntil", Sql.Text(record.RepeatUntil)),
            ("$seriesId", seriesId is { } series ? Sql.Key(series) : null),
            ("$occurrenceDate", Sql.Text(record.OccurrenceDate)),
            ("$rule", record.Rule),
            ("$reminder", record.ReminderMinutes),
            ("$calendar", record.Calendar),
            ("$taskId", record.TaskId is { } task ? Sql.Key(task) : null));
    }

    private static EventRecord Read(SqliteDataReader reader) => new()
    {
        Id = reader.Id(0),
        Title = reader.GetString(1),
        Color = Enum.TryParse<EventColor>(reader.GetString(2), out var color) ? color : EventColor.Sage,
        Location = reader.TextOrNull(3),
        Note = reader.TextOrNull(4),
        Timing = reader.IsDBNull(5)
            ? new AllDaySpan(Sql.ParseDate(reader.GetString(8)), Sql.ParseDate(reader.GetString(9)))
            : new TimedSpan(ParseUtc(reader.GetString(5)), ParseUtc(reader.GetString(6)), reader.GetString(7)),
        Repeat = Enum.Parse<Repeat>(reader.GetString(10)),
        RepeatUntil = reader.DateOrNull(11),
        OccurrenceDate = reader.DateOrNull(13),
        TaskId = reader.IsDBNull(14) ? null : reader.Id(14),
        Rule = reader.TextOrNull(15),
        ReminderMinutes = reader.IsDBNull(16) ? null : reader.GetInt32(16),
        Calendar = reader.TextOrNull(17),
    };

    private static DateTime ParseUtc(string text) => DateTime.ParseExact(
        text, UtcFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
