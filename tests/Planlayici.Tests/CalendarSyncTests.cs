using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using Planlayici.Core;

namespace Planlayici.Tests;

public sealed class CalendarSyncTests : SyncTestBase
{
    [Fact]
    public async Task Ekleme_guncelleme_ve_silme_iki_yone_de_gider()
    {
        Select();
        var id = Add("Kahve", 30, 10);
        await Sync();
        var remote = Assert.Single(Google.LiveEvents);
        Assert.Equal(("Kahve", "2026-12-30T10:00:00Z", "UTC"),
            ((string)remote["summary"]!, (string)remote["start"]!["dateTime"]!, (string)remote["start"]!["timeZone"]!));

        Change(id, d => d with { Title = "Çay", Location = "Bahçe" });
        await Sync();
        Assert.Equal(("Çay", "Bahçe"), ((string)remote["summary"]!, (string)remote["location"]!));

        Later();
        Google.Edit(remote, "summary", "Bitki çayı");
        Google.AddEvent("ders", "Ders", "2026-12-31T09:00:00+03:00", "2026-12-31T10:30:00+03:00");
        await Sync();
        Assert.Equal(["Bitki çayı", "Ders"], Titles());
        Assert.Equal(new DateTime(2026, 12, 31, 6, 0, 0), Item("Ders").Start);

        Google.DeleteEvent("ders");
        Events.Delete(Item("Bitki çayı"), EditScope.Series);
        await Sync();
        Assert.Empty(Data.Events);
        Assert.Empty(Google.LiveEvents);
        Assert.Equal(0, Pending());
    }

    [Fact]
    public async Task Degisiklik_yoksa_yazma_istegi_gitmez_ve_cift_kayit_olusmaz()
    {
        Select();
        Google.AddEvent("a", "Uzak", "2026-12-30", "2026-12-31");
        Add("Yerel", 30, 10);
        await Sync();
        Google.Log.Clear();
        await Sync();
        await Sync();

        Assert.All(Google.Log, l => Assert.StartsWith("GET", l));
        Assert.Equal(2, Data.Events.Count);
        Assert.Equal(2, Google.LiveEvents.Count());
    }

    [Fact]
    public async Task Eski_yerel_kayitlar_istenmedikce_gonderilmez()
    {
        Add("Eski", 30, 10);
        Select();
        Add("Yeni", 30, 12);
        Change(Item("Eski").RootId, d => d with { Title = "Eski ama değişti" });
        await Sync();
        Assert.Equal("Yeni", (string)Assert.Single(Google.LiveEvents)["summary"]!);
        Assert.Equal(2, Data.Events.Count);
    }

    [Fact]
    public async Task Istenirse_eski_kayitlar_da_gonderilir()
    {
        Add("Eski", 30, 10);
        Select(uploadExisting: true);
        await Sync();
        Assert.Single(Google.LiveEvents);
    }

    [Fact]
    public async Task Cevrimdisi_degisiklik_yeniden_baslatmadan_sonra_da_gonderilir()
    {
        Select();
        await Sync();
        Google.IsOffline = true;
        Add("Uçakta yazıldı", 30, 10);
        Assert.Equal(SyncOutcome.Offline, await Run());
        Assert.Equal(1, Pending());

        Database.CloseAll();
        Data = Database.Open(Clock);
        Google.IsOffline = false;
        await Sync();
        Assert.Single(Google.LiveEvents);
        Assert.Equal(0, Pending());
    }

    [Fact]
    public async Task Yaniti_kaybolan_ekleme_ikinci_kayit_uretmez()
    {
        Select();
        Add("Tek", 30, 10);
        Google.LoseAnswer = r => r.Method == HttpMethod.Post;
        Assert.Equal(SyncOutcome.Offline, await Run());
        Google.LoseAnswer = null;
        await Sync();

        Assert.Single(Google.LiveEvents);
        Assert.Single(Data.Events);
        Assert.Equal(0, Pending());
    }

    [Fact]
    public async Task Farkli_alanlardaki_degisiklikler_birlesir()
    {
        var (id, remote) = await Shared("Toplantı");
        Change(id, d => d with { Location = "Oda 4" });
        Google.Edit(remote, "summary", "Ekip toplantısı");
        await Sync();

        Assert.Equal(("Ekip toplantısı", "Oda 4"), (Item("Ekip toplantısı").Title, Item("Ekip toplantısı").Location));
        Assert.Equal(("Ekip toplantısı", "Oda 4"), ((string)remote["summary"]!, (string)remote["location"]!));
        Assert.Empty(Notes(SyncServices.Calendar));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Ayni_alan_iki_yerde_degisirse_sonraki_kazanir_ve_kaybeden_yazilir(bool localIsLater)
    {
        var (id, remote) = await Shared("Toplantı");
        if (localIsLater)
        {
            Google.Edit(remote, "summary", "Uzaktaki");
            Later();
            Change(id, d => d with { Title = "Yerel" });
        }
        else
        {
            Change(id, d => d with { Title = "Yerel" });
            Later();
            Google.Edit(remote, "summary", "Uzaktaki");
        }

        await Sync();
        var (kept, lost) = localIsLater ? ("Yerel", "Uzaktaki") : ("Uzaktaki", "Yerel");
        Assert.Equal((kept, kept), (Assert.Single(Data.Events).Root.Title, (string)remote["summary"]!));
        Assert.Contains($"Diğeri: {lost}", Notes(SyncServices.Calendar));
    }

    [Fact]
    public async Task Gonderim_sirasinda_uzakta_degisen_kayit_412_ile_yeniden_birlesir()
    {
        var (id, remote) = await Shared("Toplantı");
        Change(id, d => d with { Location = "Oda 4" });
        Google.Before = r =>
        {
            if (r.Method == HttpMethod.Patch)
            {
                Google.Before = null;
                Google.Edit(remote, "summary", "Araya giren");
            }
        };
        await Sync();

        Assert.Equal(("Araya giren", "Oda 4"), ((string)remote["summary"]!, (string)remote["location"]!));
        Assert.Equal("Araya giren", Assert.Single(Data.Events).Root.Title);
        Assert.Equal(0, Pending());
    }

    [Fact]
    public async Task Gonderim_sirasinda_yapilan_yerel_degisiklik_kaybolmaz()
    {
        var (id, remote) = await Shared("Toplantı");
        Change(id, d => d with { Title = "Bir" });
        Google.Before = r =>
        {
            if (r.Method == HttpMethod.Patch)
            {
                Google.Before = null;
                Change(id, d => d with { Title = "İki" });
            }
        };
        await Sync();
        Assert.Equal("İki", Assert.Single(Data.Events).Root.Title);
        Assert.Equal(1, Pending());
        await Sync();
        Assert.Equal("İki", (string)remote["summary"]!);
    }

    [Fact]
    public async Task Duzenleme_silmeye_ustun_gelir()
    {
        var (id, remote) = await Shared("Uzakta silinecek");
        Change(id, d => d with { Note = "Önemli" });
        Google.DeleteEvent((string)remote["id"]!);
        await Sync();
        Assert.Equal("Önemli", (string)Assert.Single(Google.LiveEvents)["description"]!);

        var second = Assert.Single(Google.LiveEvents);
        Events.Delete(Item("Uzakta silinecek"), EditScope.Series);
        Later();
        Google.Edit(second, "location", "Yeni yer");
        await Sync();
        Assert.Equal("Yeni yer", Assert.Single(Data.Events).Root.Location);
        Assert.Single(Google.LiveEvents);
        Assert.Contains("geri getirildi", Notes(SyncServices.Calendar));
    }

    [Fact]
    public async Task Silinen_kaydi_geri_almak_onu_Googlea_yeniden_ekler()
    {
        await Shared("Kahve");
        Events.Delete(Item("Kahve"), EditScope.Series);
        await Sync();
        Assert.Empty(Google.LiveEvents);

        Events.Undo();
        await Sync();
        Assert.Equal("Kahve", (string)Assert.Single(Google.LiveEvents)["summary"]!);
    }

    [Fact]
    public async Task Eskiyen_isaret_410_alinca_bastan_okunur_ve_silinenler_yakalanir()
    {
        Google.PageSize = 1;
        Google.AddEvent("a", "Kalan", "2026-12-30", "2026-12-31");
        Google.AddEvent("b", "Silinen", "2026-12-30", "2026-12-31");
        Google.AddEvent("c", "Değişen", "2026-12-30", "2026-12-31");
        Select();
        await Sync();
        Assert.Equal(3, Data.Events.Count);
        var known = Item("Kalan").RootId;

        Google.Events.Remove("b");
        Google.Edit(Google.Events["c"], "summary", "Değişti");
        Google.OldestCursor = 1000;
        Google.Log.Clear();
        await Sync();

        Assert.Equal(["Değişti", "Kalan"], Titles());
        Assert.Equal(known, Item("Kalan").RootId);
        Assert.Contains(Google.Log, l => l.Contains("syncToken"));
        Assert.Contains(Google.Log, l => !l.Contains("syncToken") && l.Contains("pageToken"));
    }

    [Fact]
    public async Task Suresi_dolan_anahtar_bir_kez_yenilenir()
    {
        Select();
        var isRenewed = false;
        RenewToken = () =>
        {
            isRenewed = true;
            return Task.FromResult(Google.AccessToken);
        };
        Google.Fault = _ => isRenewed ? null : HttpStatusCode.Unauthorized;
        await Sync();
        Assert.Equal(1, Renewals);
    }

    [Fact]
    public async Task Yenilenen_anahtar_da_reddedilirse_giris_istenir_ve_kuyruk_durur()
    {
        Select();
        Add("Bekleyen", 30, 10);
        Google.Fault = _ => HttpStatusCode.Unauthorized;
        Assert.Equal(SyncOutcome.SignInNeeded, await Run());
        Assert.Equal((1, 1), (Pending(), Renewals));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "")]
    [InlineData(HttpStatusCode.Forbidden, "userRateLimitExceeded")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "backendError")]
    public async Task Yogunlukta_artan_araliklarla_yeniden_denenir(HttpStatusCode status, string reason)
    {
        Select();
        var left = 3;
        Google.ErrorReason = reason;
        Google.Fault = _ => left-- > 0 ? status : null;
        await Sync();
        Assert.Equal(3, Waits.Count);
        Assert.True(Waits[0] < Waits[1] && Waits[1] < Waits[2]);
    }

    [Fact]
    public async Task Yogunluk_gecmezse_tur_birakilir_kuyruk_kalir()
    {
        Select();
        Add("Bekleyen", 30, 10);
        Google.Fault = _ => HttpStatusCode.TooManyRequests;
        Assert.Equal(SyncOutcome.Busy, await Run());
        Assert.Equal(1, Pending());
    }

    [Fact]
    public async Task Kalici_ret_yerel_degisikligi_silmez_bir_kez_bildirir_ve_yinelemez()
    {
        var (id, _) = await Shared("Davet");
        Change(id, d => d with { Title = "Davet 2" });
        Google.ErrorReason = "forbiddenForNonOrganizer";
        Google.Fault = r => r.Method == HttpMethod.Patch ? HttpStatusCode.Forbidden : null;
        await Sync();
        Google.Log.Clear();
        await Sync();

        Assert.DoesNotContain(Google.Log, l => l.StartsWith("PATCH"));
        Assert.Equal("Davet 2", Assert.Single(Data.Events).Root.Title);
        Assert.Contains("“Davet 2” Google'a yazılamadı", Notes(SyncServices.Calendar));

        Google.Fault = null;
        Change(id, d => d with { Title = "Davet 3" });
        await Sync();
        Assert.Equal("Davet 3", (string)Assert.Single(Google.LiveEvents)["summary"]!);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "notFound", SyncOutcome.ResourceMissing)]
    [InlineData(HttpStatusCode.Forbidden, "accessNotConfigured", SyncOutcome.ApiDisabled)]
    [InlineData(HttpStatusCode.Forbidden, "insufficientPermissions", SyncOutcome.SignInNeeded)]
    public async Task Takvimin_kendisi_acilmiyorsa_nedeni_ayrilir(HttpStatusCode status, string reason, SyncOutcome expected)
    {
        Select();
        Google.ErrorReason = reason;
        Google.Fault = _ => status;
        Assert.Equal(expected, await Run());
    }

    [Fact]
    public async Task Yerel_seri_istisnalariyla_gonderilir()
    {
        Select();
        Add("Ders", 28, 10, Repeat.Weekly, until: new DateOnly(2027, 1, 25));
        Events.Delete(Occurrence(4 + 31), EditScope.Occurrence);
        var moved = Occurrence(11 + 31);
        Events.Change(moved, EventDraft.From(moved) with { Title = "Telafi", Start = moved.Start.AddHours(3), End = moved.End.AddHours(3) }, EditScope.Occurrence);
        await Sync();

        var master = Google.Events.Values.Single(e => e["recurrence"] is not null);
        Assert.Equal("RRULE:FREQ=WEEKLY;UNTIL=20270125T235959Z", (string)master["recurrence"]![0]!);
        var id = (string)master["id"]!;
        Assert.Equal("cancelled", (string)Google.Events[$"{id}_20270104T100000Z"]["status"]!);
        var changed = Google.Events[$"{id}_20270111T100000Z"];
        Assert.Equal(("Telafi", "2027-01-11T13:00:00Z"), ((string)changed["summary"]!, (string)changed["start"]!["dateTime"]!));

        Google.Log.Clear();
        await Sync();
        Assert.All(Google.Log, l => Assert.StartsWith("GET", l));
        var item = Assert.Single(Data.Events);
        Assert.Equal((1, 1), (item.Overrides.Count, item.Skipped.Count));
    }

    [Fact]
    public async Task Uzaktaki_seri_ve_tek_ornek_degisiklikleri_alinir()
    {
        Google.AddEvent("seri", "Spor", "2026-12-28T18:00:00+03:00", "2026-12-28T19:00:00+03:00", "RRULE:FREQ=WEEKLY;BYDAY=MO");
        Select();
        await Sync();
        Assert.Equal(Repeat.Weekly, Assert.Single(Data.Events).Root.Repeat);

        Google.EditInstance("seri", "2027-01-04T15:00:00Z", i => i["status"] = "cancelled");
        Google.EditInstance("seri", "2027-01-11T15:00:00Z", i => i["summary"] = "Yüzme");
        await Sync();
        var item = Assert.Single(Data.Events);
        Assert.Equal(new DateOnly(2027, 1, 4), Assert.Single(item.Skipped));
        Assert.Equal(("Yüzme", new DateOnly(2027, 1, 11)), (item.Overrides[0].Title, item.Overrides[0].OccurrenceDate!.Value));

        // Serinin adı değişince istisnalar durur.
        Google.Edit(Google.Events["seri"], "summary", "Antrenman");
        await Sync();
        item = Assert.Single(Data.Events);
        Assert.Equal(("Antrenman", 1, 1), (item.Root.Title, item.Skipped.Count, item.Overrides.Count));

        Google.DeleteEvent("seri");
        await Sync();
        Assert.Empty(Data.Events);
    }

    [Fact]
    public async Task Seri_burada_tasininca_gunu_ve_kurali_birlikte_gider()
    {
        Google.AddEvent("seri", "Spor", "2026-12-28T18:00:00+03:00", "2026-12-28T19:00:00+03:00", "RRULE:FREQ=WEEKLY;BYDAY=MO");
        Select();
        await Sync();
        Events.Delete(Occurrence(4 + 31), EditScope.Occurrence);
        await Sync();
        var item = Occurrence(28);
        Events.Change(item, EventDraft.From(item) with { Start = item.Start.AddDays(1), End = item.End.AddDays(1) }, EditScope.Series);
        await Sync();

        var master = Google.Events["seri"];
        Assert.Equal("RRULE:FREQ=WEEKLY", (string)master["recurrence"]![0]!);
        Assert.StartsWith("2026-12-29T15:00", (string)master["start"]!["dateTime"]!);
        Assert.Equal("cancelled", (string)Google.Events["seri_20270105T150000Z"]["status"]!);
        Assert.Contains(new DateOnly(2027, 1, 5), Assert.Single(Data.Events).Skipped);
        Assert.Equal(0, Pending());
    }

    [Fact]
    public async Task Kural_ici_atlanan_gun_ve_ozel_tekrar_okunur_geri_acilinca_kuraldan_cikar()
    {
        Google.AddEvent("seri", "Nöbet", "2026-12-28T09:00:00+03:00", "2026-12-28T10:00:00+03:00",
            "RRULE:FREQ=WEEKLY;BYDAY=MO,WE;UNTIL=20270201T000000Z\nEXDATE;TZID=Europe/Istanbul:20261230T090000,20270104T090000");
        Select();
        await Sync();
        var item = Assert.Single(Data.Events);
        Assert.Equal((Repeat.Custom, "FREQ=WEEKLY;BYDAY=MO,WE", new DateOnly(2027, 1, 31)),
            (item.Root.Repeat, item.Root.Rule, item.Root.RepeatUntil!.Value));
        Assert.Equal(2, item.Skipped.Count);

        Data.Commit("sınama", ChangeSet.For(item.Root.Id, item with { Skipped = [new DateOnly(2027, 1, 4)] }));
        await Sync();
        var lines = Google.Events["seri"]["recurrence"]!.AsArray().Select(l => (string)l!).ToList();
        Assert.Contains("EXDATE:20270104T060000Z", lines);
        Assert.DoesNotContain(lines, l => l.Contains("20261230"));
        Assert.Equal(new DateOnly(2027, 1, 4), Assert.Single(Assert.Single(Data.Events).Skipped));
    }

    [Fact]
    public async Task Atlanan_ornek_geri_alininca_Googleda_da_acilir()
    {
        Select();
        Add("Ders", 28, 10, Repeat.Weekly);
        Events.Delete(Occurrence(4 + 31), EditScope.Occurrence);
        await Sync();
        Events.Undo();
        await Sync();

        Assert.DoesNotContain(Google.Events.Values, e => (string?)e["status"] == "cancelled");
        Assert.Equal("Ders", Occurrence(4 + 31).Title);
    }

    [Fact]
    public async Task Desteklenmeyen_kural_atlanir_ve_bildirilir()
    {
        Google.AddEvent("tuhaf", "Tuhaf seri", "2026-12-28T09:00:00+03:00", "2026-12-28T10:00:00+03:00", "RRULE:FREQ=MONTHLY;BYDAY=MO;BYSETPOS=2");
        Google.AddEvent("a", "Normal", "2026-12-30", "2027-01-02");
        Select();
        await Sync();
        var item = Assert.Single(Data.Events).Root;
        Assert.Equal(new AllDaySpan(new(2026, 12, 30), new(2027, 1, 1)), item.Timing);
        Assert.Contains("“Tuhaf seri” gösterilemiyor", Notes(SyncServices.Calendar));
    }

    [Fact]
    public async Task Yerel_bilgiler_ve_dokunulmayan_uzak_alanlar_korunur()
    {
        var item = Google.AddEvent("a", "Görüşme", "2026-12-30T10:00:00+03:00", "2026-12-30T11:00:00+03:00");
        item["description"] = "<b>Gündem</b><br>Bütçe &amp; plan";
        item["colorId"] = "11";
        Select();
        await Sync();
        Assert.Equal(("Gündem\nBütçe & plan", EventColor.Coral), (Item("Görüşme").Note, Item("Görüşme").Color));

        Change(Item("Görüşme").RootId, d => d with { ReminderMinutes = 15 });
        await Sync();
        Assert.Equal(("<b>Gündem</b><br>Bütçe &amp; plan", "11"), ((string)item["description"]!, (string)item["colorId"]!));

        Google.Edit(item, "summary", "Görüşme 2");
        await Sync();
        Assert.Equal(15, Item("Görüşme 2").ReminderMinutes);
    }

    [Fact]
    public async Task Hatirlatma_iki_yone_de_gider()
    {
        Select();
        var id = Guid.NewGuid();
        Events.Add(id, new EventDraft { Title = "Dişçi", Start = At(30, 10), End = At(30, 11), ReminderMinutes = 5 });
        await Sync();
        var remote = Assert.Single(Google.LiveEvents);
        Assert.Equal("""{"useDefault":false,"overrides":[{"method":"popup","minutes":5}]}""", remote["reminders"]!.ToJsonString());

        Later();
        Google.Edit(remote, "reminders", Reminders(("popup", 60), ("email", 1440)));
        await Sync();
        Assert.Equal(60, Item("Dişçi").ReminderMinutes);

        // Google'da kurulan e-posta hatırlatması korunur.
        Change(id, d => d with { ReminderMinutes = 10 });
        await Sync();
        Assert.Equal(Reminders(("popup", 10), ("email", 1440)).ToJsonString(), remote["reminders"]!.ToJsonString());

        Change(id, d => d with { ReminderMinutes = null });
        await Sync();
        Assert.Equal(Reminders(("email", 1440)).ToJsonString(), remote["reminders"]!.ToJsonString());
        Assert.Null(Item("Dişçi").ReminderMinutes);
        Assert.Equal(0, Pending());
    }

    [Fact]
    public async Task Hatirlatmasi_olmayan_kayit_Googledaki_varsayilani_degistirmez()
    {
        var (id, remote) = await Shared("Kahve");
        Change(id, d => d with { Title = "Çay" });
        await Sync();
        Assert.True((bool)remote["reminders"]!["useDefault"]!);
        Assert.Null(Item("Çay").ReminderMinutes);
    }

    [Fact]
    public async Task Eski_surumde_kurulan_hatirlatma_bir_kez_gonderilir()
    {
        var (id, remote) = await Shared("Dişçi");
        Change(id, d => d with { ReminderMinutes = 5 });
        Data.ApplyRemote(new ChangeSet(), t => SyncTables.Dequeue(t, SyncServices.Calendar, id)); // 1.1.0 böyle bırakıyordu.
        await Sync();
        Assert.Equal(Reminders(("popup", 5)).ToJsonString(), remote["reminders"]!.ToJsonString());

        Google.Log.Clear();
        await Sync();
        Assert.All(Google.Log, l => Assert.StartsWith("GET", l));
    }

    [Fact]
    public async Task Serinin_hatirlatmasi_ve_degisen_ornegi_eslesir()
    {
        Select();
        var id = Add("Ders", 28, 10, Repeat.Daily);
        Change(id, d => d with { ReminderMinutes = 15 });
        await Sync();
        var series = Google.LiveEvents.Single();
        Assert.Equal(Reminders(("popup", 15)).ToJsonString(), series["reminders"]!.ToJsonString());

        Later();
        Google.EditInstance((string)series["id"]!, "2026-12-30T10:00:00Z", i => i["reminders"] = Reminders(("popup", 60)));
        await Sync();
        Assert.Equal((15, 60, 15), (Occurrence(29).ReminderMinutes, Occurrence(30).ReminderMinutes, Occurrence(31).ReminderMinutes));

        Events.Change(Occurrence(31), EventDraft.From(Occurrence(31)) with { ReminderMinutes = null }, EditScope.Occurrence);
        await Sync();
        var changed = Google.LiveEvents.Single(e => ((string)e["id"]!).EndsWith("20261231T100000Z", StringComparison.Ordinal));
        Assert.Equal(Reminders().ToJsonString(), changed["reminders"]!.ToJsonString());
        Assert.Null(Occurrence(31).ReminderMinutes);
        Assert.Equal(15, Occurrence(29).ReminderMinutes);
    }

    private static JsonObject Reminders(params (string Method, int Minutes)[] overrides) => new()
    {
        ["useDefault"] = false,
        ["overrides"] = new JsonArray(overrides
            .Select(o => (JsonNode)new JsonObject { ["method"] = o.Method, ["minutes"] = o.Minutes }).ToArray()),
    };

    [Fact]
    public async Task Baska_takvim_secilince_eski_esler_birakilir_kayitlar_silinmez()
    {
        await Shared("Eski takvimde");
        ServiceSync.Select(Data, Clock, SyncServices.Calendar, "hesap", "baska", "Başka", false);
        Assert.Single(Data.Events);
        Assert.Equal(0, Pending());
        Assert.Null(ServiceSync.StateOf(Data, SyncServices.Calendar)!.Cursor);
    }

    [Fact]
    public async Task Uzaktan_gelen_degisiklik_eski_geri_alma_adimini_dusurur()
    {
        var (id, remote) = await Shared("Toplantı");
        Change(id, d => d with { Title = "Yerel" });
        await Sync();
        Google.Edit(remote, "summary", "Uzaktaki");
        await Sync();
        Events.Undo();
        Assert.Equal("Uzaktaki", Assert.Single(Data.Events).Root.Title);
    }

    private void Select(bool uploadExisting = false) =>
        ServiceSync.Select(Data, Clock, SyncServices.Calendar, "hesap", FakeGoogle.Calendar, "Benim", uploadExisting);

    private async Task<(Guid Id, JsonObject Remote)> Shared(string title)
    {
        Select();
        var id = Add(title, 30, 10);
        await Sync();
        Later();
        return (id, Assert.Single(Google.LiveEvents));
    }

    private Task<SyncOutcome> Run() => new CalendarSync(Data, Api, Clock).RunAsync(CancellationToken.None);

    private async Task Sync() => Assert.Equal(SyncOutcome.Done, await Run());

    private int Pending() => ServiceSync.CountPending(Data, SyncServices.Calendar);

    private Guid Add(string title, int day, int hour, Repeat repeat = Repeat.None, DateOnly? until = null)
    {
        var id = Guid.NewGuid();
        Events.Add(id, new EventDraft { Title = title, Start = At(day, hour), End = At(day, hour + 1), Repeat = repeat, RepeatUntil = until });
        return id;
    }

    private void Change(Guid id, Func<EventDraft, EventDraft> change)
    {
        var item = Occurrences.First(Data.Events.Single(e => e.Root.Id == id), TimeZoneInfo.Utc)!;
        Events.Change(item, change(EventDraft.From(item)), EditScope.Series);
    }

    private CalendarEvent Occurrence(int day) =>
        Assert.Single(Events.Between(DateOnly.FromDateTime(At(day, 0)), DateOnly.FromDateTime(At(day + 1, 0))));

    private CalendarEvent Item(string title) =>
        Events.Between(new(2026, 12, 1), new(2027, 2, 1)).First(e => e.Title == title);

    private List<string> Titles() => Data.Events.Select(e => e.Root.Title).Order(StringComparer.Ordinal).ToList();
}
