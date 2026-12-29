namespace Planlayici.Core;

/// <summary>Uygulamanın açıldığı veri kümesi. Varsayılan profil boştur; örnek kayıt yalnız demoda bulunur.</summary>
public sealed record PlannerProfile(
    bool IsDemo,
    IReadOnlyList<CalendarEvent> Events,
    IReadOnlyList<PlannerTask> Tasks)
{
    public const string DemoArgument = "--demo";

    public static PlannerProfile Empty { get; } = new(false, [], []);

    public static PlannerProfile FromArguments(IEnumerable<string> arguments, DateOnly today) =>
        arguments.Contains(DemoArgument, StringComparer.OrdinalIgnoreCase)
            ? CreateDemo(WeekRange.Containing(today))
            : Empty;

    /// <summary>Demo veritabanını örnek kayıtlarla doldurur; biri haftalık tekrarlar, biri tam gündür.</summary>
    /// <param name="previousVersion">Dosyanın açılmadan önceki şema sürümü; var olan kayıtlar yeniden yazılmaz.</param>
    public void SeedTo(PlannerData data, TimeZoneInfo zone, int previousVersion)
    {
        const int tasksAdded = 2;
        data.Write(new ChangeSet
        {
            Events = previousVersion == 0 ? SeedEvents(zone) : new Dictionary<Guid, EventAggregate?>(),
            Tasks = previousVersion < tasksAdded
                ? Tasks.ToDictionary(t => t.Id, PlannerTask? (t) => t)
                : new Dictionary<Guid, PlannerTask?>(),
        });
        data.Reload();
    }

    private Dictionary<Guid, EventAggregate?> SeedEvents(TimeZoneInfo zone)
    {
        var seeded = Events.ToDictionary(
            item => item.Id,
            EventAggregate? (item) => EventEditing.Create(
                EventDraft.From(item) with { Repeat = item.Title == "Fizik" ? Repeat.Weekly : Repeat.None },
                item.Id,
                zone));

        var sunday = Events.Max(e => e.Start).Date;
        var trip = new EventDraft
        {
            Title = "Hafta sonu gezisi",
            Start = sunday.AddDays(-1),
            End = sunday.AddDays(1),
            IsAllDay = true,
            Color = EventColor.Sand,
        };
        var id = Guid.NewGuid();
        seeded[id] = EventEditing.Create(trip, id, zone);
        return seeded;
    }

    /// <summary>Verilen haftaya yerleşen sentetik kayıtlar. Tarihler sabit değildir.</summary>
    public static PlannerProfile CreateDemo(WeekRange week)
    {
        CalendarEvent At(int day, string from, string to, string title, EventColor color, string? location = null)
        {
            var date = week.Monday.AddDays(day);
            return new CalendarEvent(
                Guid.NewGuid(),
                title,
                date.ToDateTime(TimeOnly.ParseExact(from, "HH:mm")),
                date.ToDateTime(TimeOnly.ParseExact(to, "HH:mm")),
                color,
                location);
        }

        Subtask Step(string title, bool done = false) => new(Guid.NewGuid(), title, done);

        PlannerTask Task(int position, string title, bool done = false) =>
            new(Guid.NewGuid(), title, done) { Position = position };

        return new PlannerProfile(
            true,
            [
                At(0, "10:00", "11:00", "Analiz", EventColor.Sage),
                At(0, "18:00", "19:00", "Spor", EventColor.Sage),
                At(1, "14:00", "15:00", "Kütüphane", EventColor.Ice),
                At(2, "10:00", "11:00", "Fizik", EventColor.Ice),
                At(2, "16:00", "17:00", "Kulüp toplantısı", EventColor.Sage, "Örnek salon"),
                At(3, "07:00", "07:45", "Sabah yürüyüşü", EventColor.Sage),
                At(3, "12:00", "13:00", "Proje", EventColor.Sand),
                At(3, "12:30", "13:30", "Danışman görüşmesi", EventColor.Ice),
                At(5, "10:00", "11:00", "Koçluk", EventColor.Sage),
                At(6, "18:00", "19:00", "Haftalık plan", EventColor.Sand),
            ],
            [
                Task(0, "Quiz notlarını düzenle") with
                {
                    Priority = TaskPriority.High,
                    DueDate = week.Monday.AddDays(1),
                    Note = "5. ve 6. ders",
                    Subtasks = [Step("5. dersi özetle", done: true), Step("6. dersi özetle"), Step("Formülleri çıkar")],
                },
                Task(1, "Sponsor e-postasını gönder") with { DueDate = week.Monday.AddDays(3) },
                Task(2, "Uğrak taslağını çiz"),
                Task(3, "Ders programına bak") with { Priority = TaskPriority.Low },
                Task(4, "Kitabı iade et", done: true),
                Task(5, "Sunumu paylaş", done: true),
            ]);
    }
}
