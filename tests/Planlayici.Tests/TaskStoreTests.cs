using Microsoft.Data.Sqlite;
using Planlayici.Core;

namespace Planlayici.Tests;

public sealed class TaskStoreTests : IDisposable
{
    private static readonly DateOnly Monday = new(2026, 12, 28);

    private readonly TempDatabase _database = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 29, 12, 10, 0, TimeSpan.Zero));

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Gorevin_tum_alanlari_yeniden_acilinca_durur()
    {
        var (_, tasks, _) = Open();
        var id = Guid.NewGuid();
        var draft = new TaskDraft
        {
            Title = "  Quiz notları  ",
            Priority = TaskPriority.High,
            DueDate = Monday.AddDays(1),
            Note = "5. ve 6. ders",
            Subtasks = [new(Guid.NewGuid(), "Özet", true), new(Guid.NewGuid(), " ", false), new(Guid.NewGuid(), "Formül", false)],
        };
        tasks.Add(id, draft);
        _database.CloseAll();

        var task = Assert.Single(Open().Tasks.Tasks);
        Assert.Equal(
            (id, "Quiz notları", false, TaskPriority.High, Monday.AddDays(1), "5. ve 6. ders"),
            (task.Id, task.Title, task.IsDone, task.Priority, task.DueDate!.Value, task.Note));
        Assert.Equal([("Özet", true), ("Formül", false)], task.Subtasks.Select(s => (s.Title, s.IsDone)));
    }

    [Fact]
    public void Ayni_gorev_istegi_iki_gorev_uretmez_ve_yeni_gorev_en_uste_gelir()
    {
        var (_, tasks, _) = Open();
        tasks.Add(Guid.NewGuid(), new TaskDraft { Title = "Eski" });
        var id = Guid.NewGuid();
        tasks.Add(id, new TaskDraft { Title = "Yeni" });
        tasks.Add(id, new TaskDraft { Title = "Yeni" });

        Assert.Equal(["Yeni", "Eski"], Titles(tasks.Tasks));
        tasks.Undo();
        Assert.Equal(["Eski"], Titles(tasks.Tasks));
    }

    [Fact]
    public void Yirmi_dokuz_aralik_14_16_goreve_kimligiyle_bagli_ve_kalici()
    {
        var (_, tasks, calendar) = Open();
        var (taskId, _) = AddWithBlock(tasks, calendar);
        _database.CloseAll();

        var reopened = Open();
        var block = Assert.Single(reopened.Calendar.LinkedTo(taskId));
        Assert.Equal(
            (new DateTime(2026, 12, 29, 14, 0, 0), new DateTime(2026, 12, 29, 16, 0, 0), taskId),
            (block.Start, block.End, block.TaskId!.Value));
        Assert.Equal("Quiz", reopened.Calendar.TaskOf(block)!.Title);
        Assert.Equal(block, Assert.Single(Week(reopened.Calendar)));

        // Bağ başlıkla değil kimlikledir: görevin adı değişince de sürer.
        reopened.Tasks.Change(taskId, new TaskDraft { Title = "Başka ad" });
        Assert.Equal("Başka ad", reopened.Calendar.TaskOf(Assert.Single(reopened.Calendar.LinkedTo(taskId)))!.Title);
    }

    [Fact]
    public void Ayni_zaman_ayirma_istegi_iki_etkinlik_uretmez()
    {
        var (_, tasks, calendar) = Open();
        var (taskId, blockId) = AddWithBlock(tasks, calendar);
        calendar.Add(blockId, Block(taskId));
        Open().Calendar.Add(blockId, Block(taskId)); // İkinci pencereden gelse de.

        Assert.Single(Week(Open().Calendar));
        Assert.Equal("“Quiz” için zaman ayrıldı", calendar.Undo());
        Assert.Empty(Week(calendar));
        Assert.Single(tasks.Tasks);
    }

    [Fact]
    public void Tamamlamak_etkinligi_silmez_ve_geri_alinir()
    {
        var (_, tasks, calendar) = Open();
        var (taskId, _) = AddWithBlock(tasks, calendar);

        tasks.SetDone(taskId, true);

        Assert.True(Open().Tasks.Find(taskId)!.IsDone);
        Assert.Single(calendar.LinkedTo(taskId));
        Assert.Equal("“Quiz” tamamlandı", tasks.Undo());
        Assert.False(Open().Tasks.Find(taskId)!.IsDone);
        Assert.Single(calendar.LinkedTo(taskId));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void Silinen_gorev_ve_bagi_tek_adimda_geri_gelir(bool withEvents, int remainingEvents)
    {
        var (_, tasks, calendar) = Open();
        var (taskId, _) = AddWithBlock(tasks, calendar);
        Assert.Equal(1, tasks.CountLinkedEvents(taskId));

        tasks.Delete(taskId, withEvents);

        Assert.Empty(tasks.Tasks);
        Assert.Equal(remainingEvents, Week(calendar).Count);
        Assert.All(Week(calendar), e => Assert.Null(e.TaskId));

        tasks.Undo();
        var reopened = Open();
        Assert.Equal("Quiz", Assert.Single(reopened.Tasks.Tasks).Title);
        Assert.Single(reopened.Calendar.LinkedTo(taskId));
    }

    [Theory]
    [InlineData(EditScope.Occurrence)]
    [InlineData(EditScope.Series)]
    public void Etkinligi_degistirmek_gorev_bagini_koparmaz(EditScope scope)
    {
        var (_, tasks, calendar) = Open();
        var taskId = Guid.NewGuid();
        tasks.Add(taskId, new TaskDraft { Title = "Quiz" });
        calendar.Add(Guid.NewGuid(), Block(taskId) with { Repeat = Repeat.Daily });
        var second = Week(calendar)[1];

        calendar.Change(
            second,
            EventDraft.From(second) with { Start = second.Start.AddHours(2), End = second.End.AddHours(2) },
            scope);

        Assert.All(Week(Open().Calendar), e => Assert.Equal(taskId, e.TaskId));
        Assert.Equal(1, tasks.CountLinkedEvents(taskId));
    }

    [Fact]
    public void Silinmis_goreve_zaman_ayrilmaz()
    {
        var (_, tasks, calendar) = Open();
        var taskId = Guid.NewGuid();
        tasks.Add(taskId, new TaskDraft { Title = "Quiz" });
        Open().Tasks.Delete(taskId, withEvents: false);

        Assert.Throws<PlannerDataException>(() => calendar.Add(Guid.NewGuid(), Block(taskId)));
        Assert.Throws<PlannerDataException>(() => tasks.SetDone(taskId, true));
        Assert.Empty(Week(Open().Calendar));
    }

    [Fact]
    public void Birinci_surumdeki_etkinlikler_gecisten_sonra_durur()
    {
        using (var old = PlannerDatabase.Open(_database.Path, [PlannerDatabase.Migrations[0]], out _))
        {
            Run(old, """
                INSERT INTO events (id, title, color, start_utc, end_utc, time_zone, repeat)
                SELECT '11111111-1111-1111-1111-111111111111', 'Eski kayıt', 'Sage',
                    '2026-12-28T10:00:00Z', '2026-12-28T11:00:00Z', 'UTC', 'None'
                """);
        }

        using var upgraded = PlannerDatabase.Open(_database.Path, out var previousVersion);
        var data = new PlannerData(upgraded);

        Assert.Equal(1, previousVersion);
        var item = Assert.Single(data.Events).Root;
        Assert.Equal(("Eski kayıt", null), (item.Title, item.TaskId));
        Assert.Empty(data.Tasks);

        // Eski demo dosyasına yalnız görevler eklenir; etkinlikler ikinci kez yazılmaz.
        PlannerProfile.CreateDemo(WeekRange.Containing(Monday)).SeedTo(data, TimeZoneInfo.Utc, previousVersion);
        Assert.Single(data.Events);
        Assert.Equal(6, data.Tasks.Count);
        Assert.False(data.CanUndo);
    }

    [Fact]
    public void Arama_turkce_harfleri_not_ve_alt_gorevi_bilir()
    {
        PlannerTask[] tasks =
        [
            Task("ILIK su iç"),
            Task("Rapor") with { Note = "İstanbul gezisi" },
            Task("Ders") with { Subtasks = [new(Guid.NewGuid(), "Formülleri çıkar", false)] },
        ];
        string[] Find(string text) => Titles(TaskQuery.Apply(tasks, text, TaskFilter.All, TaskSort.Added, Monday));

        Assert.Equal(["ILIK su iç"], Find("ılık"));
        Assert.Equal(["Rapor"], Find("istanbul"));
        Assert.Equal(["Ders"], Find("FORMÜL"));
        Assert.Equal(["ILIK su iç"], Find("  su  ılık ")); // Kelime sırası önemsizdir.
        Assert.Empty(Find("ılık rapor"));
        Assert.Equal(3, Find("  ").Length);
    }

    [Fact]
    public void Filtre_ve_siralama_tamamlananlari_altta_tutar()
    {
        PlannerTask[] tasks =
        [
            Task("Bitti", 0) with { IsDone = true, DueDate = Monday.AddDays(-3), Priority = TaskPriority.High },
            Task("Tarihsiz", 1) with { Priority = TaskPriority.High },
            Task("Yarın", 2) with { DueDate = Monday.AddDays(1), Priority = TaskPriority.Low },
            Task("Geciken", 3) with { DueDate = Monday.AddDays(-1) },
            Task("Bugün", 4) with { DueDate = Monday },
        ];
        string[] Show(TaskFilter filter, TaskSort sort = TaskSort.Added) =>
            Titles(TaskQuery.Apply(tasks, "", filter, sort, Monday));

        Assert.Equal(["Tarihsiz", "Yarın", "Geciken", "Bugün", "Bitti"], Show(TaskFilter.All));
        Assert.Equal(["Geciken", "Bugün", "Yarın", "Tarihsiz", "Bitti"], Show(TaskFilter.All, TaskSort.DueDate));
        Assert.Equal(["Tarihsiz", "Geciken", "Bugün", "Yarın", "Bitti"], Show(TaskFilter.All, TaskSort.Priority));
        Assert.Equal(["Tarihsiz", "Yarın", "Geciken", "Bugün"], Show(TaskFilter.Open));
        Assert.Equal(["Geciken", "Bugün"], Show(TaskFilter.Due));
        Assert.Equal(["Tarihsiz"], Show(TaskFilter.HighPriority));
        Assert.Equal(["Bitti"], Show(TaskFilter.Done));
    }

    private static PlannerTask Task(string title, int position = 0) =>
        new(Guid.NewGuid(), title, false) { Position = position };

    private static string[] Titles(IEnumerable<PlannerTask> tasks) => tasks.Select(t => t.Title).ToArray();

    private static EventDraft Block(Guid taskId) => new()
    {
        Title = "Quiz",
        Start = new DateTime(2026, 12, 29, 14, 0, 0),
        End = new DateTime(2026, 12, 29, 16, 0, 0),
        TaskId = taskId,
    };

    private static (Guid TaskId, Guid BlockId) AddWithBlock(TaskStore tasks, CalendarStore calendar)
    {
        var (taskId, blockId) = (Guid.NewGuid(), Guid.NewGuid());
        tasks.Add(taskId, new TaskDraft { Title = "Quiz" });
        calendar.Add(blockId, Block(taskId));
        return (taskId, blockId);
    }

    private static IReadOnlyList<CalendarEvent> Week(CalendarStore store) => store.Between(Monday, Monday.AddDays(7));

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private (PlannerData Data, TaskStore Tasks, CalendarStore Calendar) Open()
    {
        var data = _database.Open();
        return (data, new TaskStore(data), new CalendarStore(data, _clock));
    }
}
