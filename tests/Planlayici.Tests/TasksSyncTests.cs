using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using Planlayici.Core;

namespace Planlayici.Tests;

public sealed class TasksSyncTests : SyncTestBase
{
    [Fact]
    public async Task Gorev_alt_gorev_tarih_ve_tamamlama_Googlea_gider()
    {
        Select();
        var id = Add("Rapor", d => d with
        {
            Note = "Taslak",
            PlannedDate = new(2026, 12, 31),
            DueDate = new(2027, 1, 5),
            Priority = TaskPriority.High,
            Subtasks = [new(Guid.NewGuid(), "Veri", false), new(Guid.NewGuid(), "Grafik", false)],
        });
        await Sync();

        var remote = Remote("Rapor");
        Assert.Equal(("Taslak", "2026-12-31T00:00:00.000Z"), ((string)remote["notes"]!, (string)remote["due"]!));
        Assert.Equal("""{"date":{"year":2027,"month":1,"day":5}}""", remote["deadline"]!.ToJsonString());
        Assert.Equal((string)remote["id"]!, (string)Remote("Grafik")["parent"]!);
        Assert.True(string.CompareOrdinal((string)Remote("Veri")["position"]!, (string)Remote("Grafik")["position"]!) < 0);
        Assert.DoesNotContain(remote, p => p.Key == "priority");

        var task = Assert.Single(Data.Tasks);
        Tasks.SetDone(id, true);
        Tasks.SetSubtaskDone(id, task.Subtasks[0].Id, true);
        await Sync();
        Assert.Equal(("completed", "completed", "needsAction"), (Status("Rapor"), Status("Veri"), Status("Grafik")));

        Tasks.SetDone(id, false);
        Change(id, d => d with { DueDate = null, PlannedDate = null, Subtasks = [d.Subtasks[1]] });
        await Sync();
        Assert.Equal((null, null, "needsAction"), (remote["due"], remote["deadline"], Status("Rapor")));
        Assert.Equal(2, Google.LiveTasks.Count());

        Tasks.Delete(id, withEvents: false);
        await Sync();
        Assert.Empty(Google.LiveTasks);
        Assert.Equal(0, Pending());
    }

    [Fact]
    public async Task Uzaktaki_gorevler_sayfa_sayfa_ve_sirasiyla_gelir()
    {
        Google.PageSize = 2;
        var first = Google.AddTask("a", "Birinci", due: "2027-01-05");
        first["deadline"] = JsonNode.Parse("""{"date":{"year":2027,"month":2,"day":3}}""");
        Google.AddTask("a1", "Alt", parent: "a");
        Google.AddTask("b", "İkinci");
        Google.AddTask("c", "Üçüncü", status: "completed");
        Tasks.Add(Guid.NewGuid(), new TaskDraft { Title = "Yerel" });
        Select();
        await Sync();

        Assert.Equal(["Birinci", "İkinci", "Üçüncü", "Yerel"], Data.Tasks.Select(t => t.Title));
        var task = Data.Tasks[0];
        Assert.Equal((new DateOnly(2027, 1, 5), new DateOnly(2027, 2, 3), "Alt"),
            (task.PlannedDate!.Value, task.DueDate!.Value, Assert.Single(task.Subtasks).Title));
        Assert.True(Data.Tasks[2].IsDone);
        Assert.Equal(4, Google.LiveTasks.Count());
    }

    [Fact]
    public async Task Uzaktaki_degisiklik_tamamlama_ve_silme_gelir()
    {
        Google.AddTask("a", "Görev");
        Google.AddTask("a1", "Alt", parent: "a");
        Select();
        await Sync();
        Tasks.Change(Data.Tasks[0].Id, Draft(Data.Tasks[0]) with { Priority = TaskPriority.High });
        await Sync();
        Later();

        // Google'ın kendi uygulamasında tamamlanan görev "hidden" olur; silinmiş sayılmamalı.
        Google.Edit(Google.Tasks["a"], "status", "completed");
        Google.Edit(Google.Tasks["a"], "hidden", true);
        Google.Edit(Google.Tasks["a1"], "title", "Alt 2");
        await Sync();
        var task = Assert.Single(Data.Tasks);
        Assert.Equal((true, TaskPriority.High, "Alt 2"), (task.IsDone, task.Priority, task.Subtasks[0].Title));

        Later();
        Google.Edit(Google.Tasks["a1"], "deleted", true);
        await Sync();
        Assert.Empty(Assert.Single(Data.Tasks).Subtasks);

        Google.Edit(Google.Tasks["a"], "deleted", true);
        await Sync();
        Assert.Empty(Data.Tasks);
    }

    [Fact]
    public async Task Eskiden_gizlenmis_tamamlananlar_listeyi_doldurmaz()
    {
        var old = Google.AddTask("eski", "Geçen yılki", status: "completed");
        old["hidden"] = true;
        Google.AddTask("eskialt", "Altı", parent: "eski", status: "completed");
        Google.AddTask("yeni", "Yeni");
        Select();
        await Sync();
        Assert.Equal("Yeni", Assert.Single(Data.Tasks).Title);
    }

    [Fact]
    public async Task Izsiz_kaybolan_gorev_gunluk_tam_okumada_yakalanir()
    {
        Google.AddTask("a", "Kalan");
        Google.AddTask("b", "Kaybolan");
        Select();
        await Sync();
        Google.Tasks.Remove("b");
        Later(60 * 25);
        await Sync();
        Assert.Equal("Kalan", Assert.Single(Data.Tasks).Title);
        Assert.DoesNotContain(Google.Log[^1], "updatedMin");
    }

    [Fact]
    public async Task Degisiklik_yoksa_yazma_istegi_gitmez()
    {
        Google.AddTask("a", "Uzak", due: "2027-01-05");
        Select();
        Add("Yerel");
        await Sync();
        Google.Log.Clear();
        await Sync();
        Assert.StartsWith("GET", Assert.Single(Google.Log));
        Assert.Contains("updatedMin", Google.Log[0]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Yaniti_kaybolan_ekleme_ikinci_gorev_uretmez(bool wasProcessed)
    {
        Select();
        await Sync();
        Add("Tek", d => d with { Subtasks = [new(Guid.NewGuid(), "Alt", false)] });
        var isFirst = true;
        bool First(HttpRequestMessage r) => r.Method == HttpMethod.Post && isFirst && !(isFirst = false);
        if (wasProcessed)
        {
            Google.LoseAnswer = First;
            Assert.Equal(SyncOutcome.Offline, await Run());
        }
        else
        {
            Google.Fault = r => First(r) ? HttpStatusCode.InternalServerError : null;
            Assert.Equal(SyncOutcome.Busy, await Run());
        }

        await Sync();
        Assert.Equal(["Alt", "Tek"], Google.LiveTasks.Select(t => (string)t["title"]!).Order());
        Assert.Equal("Alt", Assert.Single(Assert.Single(Data.Tasks).Subtasks).Title);
        Assert.Equal(0, Pending());
    }

    [Fact]
    public async Task Farkli_alanlar_birlesir_ayni_alanda_sonraki_kazanir()
    {
        var (id, remote) = await Shared("Görev");
        Change(id, d => d with { Note = "Yerel not", Title = "Yerel başlık" });
        Later();
        Google.Edit(remote, "title", "Uzak başlık");
        Google.Edit(remote, "status", "completed");
        await Sync();

        var task = Assert.Single(Data.Tasks);
        Assert.Equal(("Uzak başlık", "Yerel not", true), (task.Title, task.Note, task.IsDone));
        Assert.Equal(("Uzak başlık", "Yerel not"), ((string)remote["title"]!, (string)remote["notes"]!));
        Assert.Contains("Diğeri: Yerel başlık", Notes(SyncServices.Tasks));
    }

    [Fact]
    public async Task Duzenleme_silmeye_ustun_gelir()
    {
        var (id, remote) = await Shared("Görev");
        Change(id, d => d with { Note = "Önemli" });
        Google.Edit(remote, "deleted", true);
        await Sync();
        Assert.Equal("Önemli", (string)Assert.Single(Google.LiveTasks)["notes"]!);
        Later();

        Google.AddTask("alt", "Alt", parent: (string)Assert.Single(Google.LiveTasks)["id"]!);
        await Sync();
        Tasks.Delete(id, withEvents: false);
        Later();
        Google.Edit(Google.LiveTasks.Single(t => t["parent"] is null), "title", "Uzakta değişti");
        await Sync();
        var task = Assert.Single(Data.Tasks);
        Assert.Equal(("Uzakta değişti", "Alt"), (task.Title, Assert.Single(task.Subtasks).Title));
        Assert.Equal(2, Google.LiveTasks.Count());
        Assert.Contains("geri getirildi", Notes(SyncServices.Tasks));
    }

    [Fact]
    public async Task Uzakta_alt_goreve_donusen_gorev_tasinir()
    {
        Google.AddTask("a", "Ana");
        Google.AddTask("b", "Diğer");
        Select();
        await Sync();
        Google.Edit(Google.Tasks["b"], "parent", "a");
        await Sync();
        Assert.Equal("Diğer", Assert.Single(Assert.Single(Data.Tasks).Subtasks).Title);

        Google.Tasks["b"].Remove("parent");
        Google.Edit(Google.Tasks["b"], "title", "Diğer");
        await Sync();
        Assert.Equal(["Ana", "Diğer"], Data.Tasks.Select(t => t.Title).Order());
        Assert.Equal(2, Google.LiveTasks.Count());
    }

    [Fact]
    public async Task Zaman_blogu_ayri_takvim_etkinligi_olarak_kalir()
    {
        var (id, _) = await Shared("Görev");
        ServiceSync.Select(Data, Clock, SyncServices.Calendar, "hesap", FakeGoogle.Calendar, "Benim", false);
        Events.Add(Guid.NewGuid(), new EventDraft { Title = "Görev", Start = At(30, 14), End = At(30, 16), TaskId = id });
        await Sync();
        Assert.Equal(SyncOutcome.Done, await new CalendarSync(Data, Api, Clock).RunAsync(CancellationToken.None));

        Assert.Single(Google.LiveEvents);
        Assert.Null(Assert.Single(Google.LiveTasks)["due"]);
        Google.Edit(Assert.Single(Google.LiveEvents), "summary", "Görev zamanı");
        await new CalendarSync(Data, Api, Clock).RunAsync(CancellationToken.None);
        Assert.Equal(("Görev zamanı", id), (Data.Events[0].Root.Title, Data.Events[0].Root.TaskId!.Value));
    }

    [Fact]
    public async Task Kalici_ret_yerel_gorevi_silmez()
    {
        var (id, remote) = await Shared("Görev");
        Change(id, d => d with { Title = new string('x', 1100) });
        await Sync();
        Assert.Equal(1100, Assert.Single(Data.Tasks).Title.Length);
        Assert.Contains("yazılamadı", Notes(SyncServices.Tasks));
        Assert.Equal(1, Pending());
        Assert.NotNull(remote);
    }

    [Fact]
    public async Task Yogunlukta_beklenir_401_yenilenir()
    {
        Select();
        Add("Görev");
        var left = 2;
        Google.Fault = r => r.Method == HttpMethod.Post && left-- > 0 ? HttpStatusCode.TooManyRequests : null;
        await Sync();
        Assert.Equal(2, Waits.Count);
        Assert.Single(Google.LiveTasks);

        var isRenewed = false;
        RenewToken = () =>
        {
            isRenewed = true;
            return Task.FromResult("");
        };
        Google.Fault = _ => isRenewed ? null : HttpStatusCode.Unauthorized;
        await Sync();
        Assert.Equal(1, Renewals);
    }

    private void Select() => ServiceSync.Select(Data, Clock, SyncServices.Tasks, "", FakeGoogle.List, "Görevlerim", false);

    private async Task<(Guid Id, JsonObject Remote)> Shared(string title)
    {
        Select();
        var id = Add(title);
        await Sync();
        Later();
        return (id, Remote(title));
    }

    private Task<SyncOutcome> Run() => new TasksSync(Data, Api, Clock).RunAsync(CancellationToken.None);

    private async Task Sync() => Assert.Equal(SyncOutcome.Done, await Run());

    private int Pending() => ServiceSync.CountPending(Data, SyncServices.Tasks);

    private JsonObject Remote(string title) => Google.LiveTasks.Single(t => (string)t["title"]! == title);

    private string Status(string title) => (string)Remote(title)["status"]!;

    private Guid Add(string title, Func<TaskDraft, TaskDraft>? also = null)
    {
        var id = Guid.NewGuid();
        var draft = new TaskDraft { Title = title };
        Tasks.Add(id, also is null ? draft : also(draft));
        return id;
    }

    private void Change(Guid id, Func<TaskDraft, TaskDraft> change) =>
        Tasks.Change(id, change(Draft(Data.Tasks.Single(t => t.Id == id))));

    private static TaskDraft Draft(PlannerTask task) => new()
    {
        Title = task.Title,
        Priority = task.Priority,
        PlannedDate = task.PlannedDate,
        DueDate = task.DueDate,
        Note = task.Note,
        Subtasks = task.Subtasks,
    };
}
