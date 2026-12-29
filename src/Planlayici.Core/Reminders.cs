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
        if (data.Events.All(e => e.Root.ReminderMinutes is null && e.Overrides.All(o => o.ReminderMinutes is null)))
        {
            return [];
        }

        var zone = clock.LocalTimeZone;
        var now = clock.GetLocalNow().DateTime;
        var today = DateOnly.FromDateTime(now);
        var due = Occurrences.Between(data.Events, today, today.AddDays(LongestDays), zone)
            .Where(e => e.ReminderMinutes is { } minutes && RemindAt(e, minutes) <= now && e.End > now)
            .ToList();
        if (due.Count == 0)
        {
            return [];
        }

        var fresh = new List<CalendarEvent>();
        data.ApplyRemote(new ChangeSet(), transaction =>
        {
            foreach (var item in due)
            {
                var values = new (string, object?)[]
                {
                    ("$key", $"{Sql.Key(item.Id)}|{Sql.Text(item.OccurrenceDate)}"),
                    ("$start", item.Start.ToString("s", CultureInfo.InvariantCulture)),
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
                ("$old", now.AddDays(-400).ToString("s", CultureInfo.InvariantCulture)));
        });
        return fresh;
    }

    private static DateTime RemindAt(CalendarEvent item, int minutes) =>
        (item.IsAllDay ? item.Start.AddHours(AllDayHour) : item.Start).AddMinutes(-minutes);
}
