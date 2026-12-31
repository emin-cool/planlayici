using System.Globalization;

namespace Planlayici.Core;

/// <summary>
/// Zamanı gelen hatırlatmaları bir kez verir. Verildiği, gösterilmeden önce diske yazılır; uyku, yeniden
/// başlatma ya da ikinci denetim aynı hatırlatmayı tekrarlamaz.
/// </summary>
public sealed class Reminders(PlannerData data, TimeProvider clock)
{
    /// <summary>Tam gün kaydının hatırlatması sabah bu saate göre hesaplanır.</summary>
    private const int AllDayHour = 9;

    private const int LongestDays = 8;

    /// <summary>
    /// Vakti gelmiş ve henüz bitmemiş etkinlikler. Bilgisayar uyurken başlayıp biten etkinlik için sonradan
    /// bildirim çıkmaz.
    /// </summary>
    public IReadOnlyList<CalendarEvent> TakeDue()
    {
        var zone = clock.LocalTimeZone;
        var now = clock.GetLocalNow().DateTime;
        var today = DateOnly.FromDateTime(now);
        var snoozed = TakeSnoozed(now, today);
        if (data.Events.All(e => e.Root.ReminderMinutes is null && e.Overrides.All(o => o.ReminderMinutes is null)))
        {
            return snoozed;
        }

        var due = Occurrences.Between(data.Events, today, today.AddDays(LongestDays), zone)
            .Where(e => e.ReminderMinutes is { } minutes && RemindAt(e, minutes) <= now && e.End > now)
            .ToList();
        if (due.Count == 0)
        {
            return snoozed;
        }

        var fresh = new List<CalendarEvent>();
        data.ApplyRemote(new ChangeSet(), transaction =>
        {
            foreach (var item in due)
            {
                var values = new (string, object?)[]
                {
                    ("$key", KeyOf(item)),
                    ("$start", Text(item.Start)),
                };
                using var command = transaction.Command(
                    "INSERT OR IGNORE INTO sent_reminders (event_key, start) VALUES ($key, $start)", values);
                if (command.ExecuteNonQuery() > 0)
                {
                    fresh.Add(item);
                }
            }

            transaction.Run(
                "DELETE FROM sent_reminders WHERE start < $old",
                ("$old", Text(now.AddDays(-400))));
        });
        return [.. snoozed, .. fresh.Where(f => !snoozed.Any(f.IsSameAs))];
    }

    /// <summary>Hatırlatmayı şu andan bu kadar sonra yeniden verir; uygulama kapanıp açılsa da unutulmaz.</summary>
    public void Snooze(CalendarEvent item, int minutes)
    {
        var until = clock.GetLocalNow().DateTime.AddMinutes(minutes);
        data.ApplyRemote(new ChangeSet(), t => t.Run(
            "INSERT OR REPLACE INTO snoozed_reminders (event_key, start, until) VALUES ($key, $start, $until)",
            ("$key", KeyOf(item)), ("$start", Text(item.Start)), ("$until", Text(until))));
    }

    /// <summary>Ertelenen etkinlik bu arada silindiyse ya da taşındıysa bildirimi çıkmaz.</summary>
    private List<CalendarEvent> TakeSnoozed(DateTime now, DateOnly today)
    {
        var ready = data.Read(t => t.Rows(
            "SELECT event_key, start FROM snoozed_reminders WHERE until <= $now",
            r => (r.GetString(0), r.GetString(1)), ("$now", Text(now)))).ToHashSet();
        if (ready.Count == 0)
        {
            return [];
        }

        data.ApplyRemote(new ChangeSet(), t => t.Run("DELETE FROM snoozed_reminders WHERE until <= $now", ("$now", Text(now))));
        return Occurrences.Between(data.Events, today.AddDays(-1), today.AddDays(LongestDays), clock.LocalTimeZone)
            .Where(e => ready.Contains((KeyOf(e), Text(e.Start)))).ToList();
    }

    private static string KeyOf(CalendarEvent item) => $"{Sql.Key(item.Id)}|{Sql.Text(item.OccurrenceDate)}";

    private static string Text(DateTime moment) => moment.ToString("s", CultureInfo.InvariantCulture);

    private static DateTime RemindAt(CalendarEvent item, int minutes) =>
        (item.IsAllDay ? item.Start.AddHours(AllDayHour) : item.Start).AddMinutes(-minutes);
}
