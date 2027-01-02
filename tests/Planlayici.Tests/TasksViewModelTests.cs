using System.IO;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

public sealed class TasksViewModelTests : IDisposable
{
    private readonly TempDatabase _database = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 29, 12, 10, 0, TimeSpan.Zero));

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Satira_tiklamak_tamamlamaz_kutu_da_ayrinti_acmaz()
    {
        var tasks = OpenWith("A", "B").Tasks;

        Row(tasks, "A").Open.Execute(null);
        Assert.Equal("A", tasks.Editor!.Title);
        Assert.All(tasks.Rows, r => Assert.False(r.IsDone));
        Assert.False(tasks.CanUndo);

        Row(tasks, "B").IsDone = true;
        Assert.Equal("A", tasks.Editor!.Title);
        Assert.Equal(["A"], tasks.Rows.Where(r => r.IsSelected).Select(r => r.Title));
        Assert.Equal("“B” tamamlandı.", tasks.Message);

        Row(tasks, "A").IsDone = true;
        tasks.Undo.Execute(null);
        Assert.False(Row(tasks, "A").IsDone);
        Assert.True(Row(tasks, "B").IsDone);
        Assert.Equal("Geri alındı: “A” tamamlandı.", tasks.Message);
    }

    [Fact]
    public void Tamamlanan_gorev_alta_iner_satirlar_yeniden_kurulmaz()
    {
        var tasks = OpenWith("A", "B", "C").Tasks;
        var rows = tasks.Rows.ToList();

        rows[0].IsDone = true;

        Assert.Equal([rows[1], rows[2], rows[0]], tasks.Rows);
    }

    [Fact]
    public void Yirmi_dokuz_aralik_14_16_ekrandan_ayrilir_ve_yeniden_acilinca_durur()
    {
        var app = OpenWith("Quiz");
        app.Tasks.Rows[0].Open.Execute(null);
        app.Tasks.PlanTime.Execute(null);

        var block = app.Tasks.Editor!.TimeBlock!;
        Assert.Equal((new DateOnly(2026, 12, 29), "12:30", "Zamanı ayır"), (block.Date, block.StartTime, app.Tasks.Editor.SaveText));
        block.StartTime = "14";
        block.Length = TimeSpan.FromHours(2);
        Assert.Equal("29 Aralık Salı, 14:00–16:00", block.Summary);
        app.Tasks.Save.Execute(null);
        app.Tasks.Save.Execute(null); // Çift tıklama

        Assert.Equal("“Quiz” için 29 Aralık Salı, 14:00–16:00 ayrıldı.", app.Tasks.Message);
        _database.CloseAll();
        var reopened = Open();
        var item = Assert.Single(reopened.Calendar.Events);
        Assert.Equal((new DateTime(2026, 12, 29, 14, 0, 0), new DateTime(2026, 12, 29, 16, 0, 0)), (item.Start, item.End));
        Assert.Contains("Takvimde 29 Ara 14:00", Row(reopened.Tasks, "Quiz").Detail);

        // Bağ iki yönde de açılır.
        reopened.Main.IsTasks = true;
        reopened.Tasks.Rows[0].Open.Execute(null);
        Assert.Single(reopened.Tasks.Editor!.LinkedEvents).Open.Execute(null);
        Assert.True(reopened.Main.IsCalendar);
        Assert.Equal("Görev: Quiz", reopened.Calendar.Editor!.TaskText);
        reopened.Calendar.OpenTask.Execute(null);
        Assert.True(reopened.Main.IsTasks);
        Assert.Equal("Quiz", reopened.Tasks.Editor!.Title);
    }

    [Fact]
    public void Yeni_gorev_ve_zamani_birlikte_kaydedilir_panel_acik_kalir()
    {
        var app = Open();
        app.Tasks.NewTask.Execute(null);
        app.Tasks.Editor!.Title = "Sunum";
        app.Tasks.Editor.HasDueDate = true;
        app.Tasks.Editor.DueDate = new DateOnly(2026, 12, 31);
        app.Tasks.PlanTime.Execute(null);
        Assert.Equal(
            (new DateOnly(2026, 12, 31), "09:00"),
            (app.Tasks.Editor.TimeBlock!.Date, app.Tasks.Editor.TimeBlock.StartTime));

        app.Tasks.Save.Execute(null);

        Assert.Equal("Sunum", app.Tasks.Editor!.Item!.Title);
        Assert.False(app.Tasks.Editor.IsPlanning);
        Assert.Equal("31 Aralık Perşembe, 09:00–10:00", Assert.Single(app.Tasks.Editor.LinkedEvents).Text);
        app.Tasks.Undo.Execute(null);
        Assert.Empty(app.Calendar.Events);
        Assert.Empty(app.Tasks.Editor!.LinkedEvents);
        app.Tasks.Undo.Execute(null);
        Assert.Empty(app.Tasks.Rows);
        Assert.Null(app.Tasks.Editor);
    }

    [Fact]
    public void Gecersiz_saat_hicbir_sey_kaydetmez_cakisma_ise_yalniz_uyarir()
    {
        var app = OpenWith("A", "B");
        Plan(app, "A", "14:00");
        app.Tasks.Rows.Single(r => r.Title == "B").Open.Execute(null);
        app.Tasks.Editor!.Note = "not";
        app.Tasks.PlanTime.Execute(null);
        var block = app.Tasks.Editor.TimeBlock!;

        block.StartTime = "25:00";
        app.Tasks.Save.Execute(null);
        Assert.NotNull(block.Error);
        Assert.Null(block.Summary);
        Assert.Null(new TaskStore(_database.Open()).Tasks.Single(t => t.Title == "B").Note);

        block.StartTime = "14:30";
        Assert.Contains("çakışıyor", block.OverlapText);
        app.Tasks.Save.Execute(null);
        Assert.Contains("çakışıyor", app.Tasks.Message);
        Assert.Equal(2, app.Calendar.Events.Count);
    }

    [Fact]
    public void Bagli_etkinlikli_gorev_silinmeden_once_sorulur()
    {
        var app = OpenWith("A");
        Plan(app, "A", "14:00");

        app.Tasks.Delete.Execute(null);
        app.Choose("Vazgeç");
        Assert.Single(app.Tasks.Rows);

        app.Tasks.Delete.Execute(null);
        app.Choose("Yalnız görevi sil");
        Assert.Empty(app.Tasks.Rows);
        Assert.Single(app.Calendar.Events);

        app.Tasks.Undo.Execute(null);
        Assert.Single(app.Tasks.Rows);
        app.Tasks.Rows[0].Open.Execute(null);
        app.Tasks.Delete.Execute(null);
        app.Choose("Görevi ve zamanı sil");
        Assert.Empty(app.Calendar.Events);

        app.Calendar.Undo.Execute(null); // Geçmiş ortaktır; takvimden de geri alınır.
        Assert.Single(app.Calendar.Events);
        Assert.Single(app.Tasks.Rows);
    }

    [Fact]
    public void Kaydedilmemis_degisiklik_sorulur()
    {
        var app = OpenWith("A", "B");
        Row(app.Tasks, "A").Open.Execute(null);
        app.Tasks.Editor!.Title = "A2";

        Row(app.Tasks, "B").Open.Execute(null);
        app.Choose("Düzenlemeye dön");
        Assert.Equal("A2", app.Tasks.Editor.Title);

        Row(app.Tasks, "B").Open.Execute(null);
        app.Choose("Kaydet");
        Assert.Equal("B", app.Tasks.Editor!.Title);
        Assert.Equal(["A2", "B"], app.Tasks.Rows.Select(r => r.Title));

        // Zaman ayırma alanı da yarım kalmış sayılır; kapanmadan önce sorulur.
        app.Tasks.PlanTime.Execute(null);
        Assert.False(app.Tasks.HasUnsavedChanges);
        app.Tasks.Editor.TimeBlock!.StartTime = "15:00";
        app.Main.IsCalendar = true;
        var closed = false;
        Assert.False(app.Main.CanLeave(() => closed = true));
        Assert.True(app.Main.IsTasks);
        app.Choose("Değişiklikleri at");
        Assert.True(closed);
        Assert.True(app.Main.CanLeave(() => { }));
        Assert.Empty(app.Calendar.Events);
    }

    [Fact]
    public void Alt_gorev_eklenir_isaretlenir_ve_silinir()
    {
        var tasks = OpenWith("A").Tasks;
        tasks.Rows[0].Open.Execute(null);
        tasks.Editor!.NewSubtask = "Bir";
        tasks.Editor.AddSubtask.Execute(null);
        tasks.Editor.NewSubtask = "İki"; // Eklenmeden kaydedilse de kaybolmaz.
        tasks.Save.Execute(null);
        Assert.Contains("0/2 alt görev", tasks.Rows[0].Detail);

        tasks.Rows[0].Open.Execute(null);
        tasks.Editor!.Subtasks[0].IsDone = true;
        Assert.False(tasks.HasUnsavedChanges);
        Assert.Contains("1/2 alt görev", tasks.Rows[0].Detail);
        Assert.False(tasks.Rows[0].IsDone);

        tasks.Undo.Execute(null);
        Assert.False(tasks.Editor!.Subtasks[0].IsDone);

        tasks.Editor.Subtasks[0].Remove.Execute(null);
        Assert.True(tasks.HasUnsavedChanges);
        tasks.Save.Execute(null);
        Assert.Equal("İki", Assert.Single(Assert.Single(new TaskStore(_database.Open()).Tasks).Subtasks).Title);
    }

    [Fact]
    public void Arama_ve_filtre_listeyi_daraltir_yeni_gorev_gizli_kalmaz()
    {
        var tasks = OpenWith("Fizik", "Kitap").Tasks;
        tasks.SearchText = "FİZ";
        Assert.Equal(["Fizik"], tasks.Rows.Select(r => r.Title));
        tasks.SearchText = "yok";
        Assert.Equal("Aramaya uyan görev yok", tasks.EmptyText);

        tasks.Filter = TaskFilter.Done;
        tasks.NewTask.Execute(null);
        tasks.Save.Execute(null);
        Assert.Equal("Başlık yaz.", tasks.Editor!.Error);
        tasks.Editor.Title = "Yeni";
        tasks.Save.Execute(null);

        Assert.Equal((TaskFilter.All, ""), (tasks.Filter, tasks.SearchText));
        Assert.Equal(["Yeni", "Fizik", "Kitap"], tasks.Rows.Select(r => r.Title));
    }

    [Fact]
    public void Gorevler_gunune_gore_baslikla_ayrilir()
    {
        var store = new TaskStore(_database.Open());
        void Add(string title, DateOnly? due = null, DateOnly? planned = null, bool done = false)
        {
            var id = Guid.NewGuid();
            store.Add(id, new TaskDraft { Title = title, DueDate = due, PlannedDate = planned });
            if (done)
            {
                store.SetDone(id, true);
            }
        }

        Add("Ocak", new(2027, 1, 20));
        Add("Günsüz");
        Add("Pazar", new(2027, 1, 3));
        Add("Plan", new(2027, 2, 1), new(2026, 12, 28)); // Planı kaçan görev bugünündür.
        Add("Bugün", new(2026, 12, 29));
        Add("Geç", new(2026, 12, 28));
        Add("Bitti", new(2026, 12, 1), done: true);

        var tasks = Open().Tasks;
        Assert.Equal(
            [("Geç", "Gecikti", "1"), ("Bugün", "Bugün", "2"), ("Plan", null, ""), ("Pazar", "Bu hafta", "1"), ("Ocak", "Daha sonra", "1"),
                ("Günsüz", "Tarihsiz", "1"), ("Bitti", "Tamamlananlar", "1")],
            tasks.Rows.Select(r => (r.Title, r.GroupTitle, r.GroupCount)));
        Assert.Equal([new TaskFact(TaskFactKind.Date, "28 Ara Pzt", IsLate: true)], Row(tasks, "Geç").Facts);
        Assert.Equal(["Yapılacak: 28 Ara Pzt", "1 Şub 2027"], Row(tasks, "Plan").Facts.Select(f => f.Text));

        Row(tasks, "Geç").IsDone = true;
        Assert.Equal(("Bugün", "Bugün"), (tasks.Rows[0].Title, tasks.Rows[0].GroupTitle));
        Assert.Equal("2", tasks.Rows.Last(r => r.GroupTitle is not null).GroupCount);

        tasks.Sort = TaskSort.Priority;
        Assert.Equal(TaskGroup.Done, tasks.Rows[^1].Group);
        tasks.IsGrouped = false; // Masaüstü paneli düz liste gösterir.
        Assert.All(tasks.Rows, r => Assert.Null(r.GroupTitle));
    }

    [Fact]
    public void Bos_profilde_neden_bos_oldugu_yazar()
    {
        var tasks = Open().Tasks;

        Assert.Equal("Henüz görev yok", tasks.EmptyText);
        Assert.False(tasks.CanUndo);
    }

    [Fact]
    public void Kayit_yazilamazsa_kutu_eski_haline_doner()
    {
        var tasks = OpenWith("A").Tasks;
        var row = tasks.Rows[0];
        new TaskStore(_database.Open()).Delete(row.Id, withEvents: false);

        row.IsDone = true;

        Assert.False(row.IsDone);
        Assert.Contains("artık yok", tasks.Message);
        tasks.Reload();
        Assert.Empty(tasks.Rows);
    }

    [Fact]
    public void Gun_degisince_geciken_gorunur()
    {
        var app = Open();
        app.Tasks.NewTask.Execute(null);
        app.Tasks.Editor!.Title = "A";
        app.Tasks.Editor.HasDueDate = true;
        app.Tasks.Save.Execute(null);
        Assert.Equal(("Bugün", false), (app.Tasks.Rows[0].Detail, app.Tasks.Rows[0].IsOverdue));

        _clock.Now = _clock.Now.AddDays(1);
        app.Main.RefreshToday();

        Assert.Equal(("Gecikti: 29 Ara Sal", true), (app.Tasks.Rows[0].Detail, app.Tasks.Rows[0].IsOverdue));
    }

    [Fact]
    public void Kisayollar_acik_sayfada_calisir_soru_acikken_yeni_kayit_acilmaz()
    {
        var app = OpenWith("A");
        app.Main.IsTasks = true;
        app.Main.New.Execute(null);
        Assert.Null(app.Calendar.Editor);
        app.Tasks.Editor!.Title = "Yarım";

        app.Main.New.Execute(null);
        Assert.True(app.Main.Prompts.IsOpen);
        app.Main.New.Execute(null);
        Assert.True(app.Main.HandleEscape()); // Önce soru kapanır.
        Assert.Equal("Yarım", app.Tasks.Editor!.Title);

        app.Tasks.Editor.Title = "";
        app.Tasks.PlanTime.Execute(null);
        Assert.True(app.Main.HandleEscape()); // Sonra zaman ayırma.
        Assert.NotNull(app.Tasks.Editor);
        Assert.True(app.Main.HandleEscape()); // Sonra panel.
        Assert.Null(app.Tasks.Editor);
        app.Tasks.SearchText = "x";
        Assert.True(app.Main.HandleEscape());
        Assert.False(app.Main.HandleEscape());
    }

    private static TaskRowViewModel Row(TasksViewModel tasks, string title) => tasks.Rows.Single(r => r.Title == title);

    private static void Plan(TestApp app, string title, string start)
    {
        Row(app.Tasks, title).Open.Execute(null);
        app.Tasks.PlanTime.Execute(null);
        app.Tasks.Editor!.TimeBlock!.StartTime = start;
        app.Tasks.Save.Execute(null);
    }

    private TestApp OpenWith(params string[] titles)
    {
        var store = new TaskStore(_database.Open());
        foreach (var title in titles.Reverse())
        {
            store.Add(Guid.NewGuid(), new TaskDraft { Title = title });
        }

        return Open();
    }

    private TestApp Open()
    {
        var data = _database.Open();
        var events = new CalendarStore(data, _clock);
        var prompts = new PromptHost();
        return new TestApp(new MainViewModel(
            new CalendarViewModel(events, _clock, prompts),
            new TasksViewModel(new TaskStore(data), events, _clock, prompts),
            prompts,
            new AccountsViewModel(prompts),
            prompts, // Ayar sayfası bu testlerde kullanılmaz.
            isDemo: false));
    }

    private sealed record TestApp(MainViewModel Main)
    {
        public CalendarViewModel Calendar => Main.Calendar;

        public TasksViewModel Tasks => Main.Tasks;

        public void Choose(string option) =>
            Main.Prompts.Current!.Options.Single(o => o.Text == option).Command.Execute(null);
    }
}
