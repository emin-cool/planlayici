using System.IO;
using System.Net;
using System.Net.Http;
using System.Web;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

/// <summary>Aynı Google hesabındaki birden çok takvim.</summary>
public sealed class ExtraCalendarsTests : SyncTestBase
{
    private readonly PromptHost _prompts = new();

    [Fact]
    public async Task Ikinci_takvim_eklenir_kendi_yerine_yazar_ve_ana_takvime_karismaz()
    {
        Google.AddEvent("a", "Dişçi", "2026-12-30T10:00:00+03:00", "2026-12-30T11:00:00+03:00");
        Google.Second.AddEvent("b", "Matematik", "2026-12-30T13:00:00+03:00", "2026-12-30T14:00:00+03:00");
        var calendar = await Connect();
        Assert.Equal(["Dişçi"], Titles());

        calendar.ShowCalendars.Execute(null);
        await Finish(calendar);
        var row = Assert.Single(calendar.ExtraRows);
        Assert.Equal(("Dersler", false), (row.Name, row.IsOn));
        row.IsOn = true;
        await Finish(calendar);
        Assert.Equal(["Dişçi", "Matematik"], Titles());
        Assert.True(Assert.Single(calendar.ExtraRows).IsOn);
        Assert.Equal("Bağlı: Benim ve 1 takvim daha", calendar.StatusText);
        Assert.Equal([(null, "Benim"), (FakeGoogle.Lessons, "Dersler")], Events.Calendars.Select(c => (c.Id, c.Name)));

        Events.Add(Guid.NewGuid(), Draft("Fizik", 14) with { Calendar = FakeGoogle.Lessons });
        Events.Add(Guid.NewGuid(), Draft("Market", 16));
        await calendar.Connection.SyncAsync();
        Assert.Equal(["Fizik", "Matematik"], Remote(Google.Second));
        Assert.Equal(["Dişçi", "Market"], Remote(Google));
        Assert.Equal(0, calendar.Connection.PendingCount);
    }

    [Fact]
    public async Task Etkinlik_takvim_degistirince_Googleda_tasinir_kopyasi_kalmaz()
    {
        var calendar = await ConnectBoth();
        var id = Guid.NewGuid();
        Events.Add(id, Draft("Kulüp", 14));
        await calendar.Connection.SyncAsync();

        Move(id, FakeGoogle.Lessons);
        await calendar.Connection.SyncAsync();
        Assert.Equal(["Kulüp"], Remote(Google.Second));
        Assert.Empty(Remote(Google));
        Assert.Contains(Google.Log, l => l.Contains("/move?destination=ders"));
        Assert.Single(Data.Events);

        // Gidiş geliş sonrası her iki takvimde de tek kayıt ve bekleyen iş yok.
        Later();
        Move(id, null);
        await calendar.Connection.SyncAsync();
        await calendar.Connection.SyncAsync();
        Assert.Empty(Remote(Google.Second));
        Assert.Equal(["Kulüp"], Remote(Google));
        Assert.Equal((1, 0), (Data.Events.Count, calendar.Connection.PendingCount));
    }

    [Fact]
    public async Task Baska_cihazda_takvim_degistiren_etkinlik_silinmez()
    {
        Google.AddEvent("a", "Kulüp", "2026-12-30T10:00:00+03:00", "2026-12-30T11:00:00+03:00");
        var calendar = await ConnectBoth();

        Google.Second.Events["a"] = (System.Text.Json.Nodes.JsonObject)Google.Events["a"].DeepClone();
        Google.Second.Edit(Google.Second.Events["a"], "summary", "Kulüp 2");
        Google.DeleteEvent("a");
        Later();
        await calendar.Connection.SyncAsync();
        await calendar.Connection.SyncAsync();

        var item = Assert.Single(Data.Events).Root;
        Assert.Equal(("Kulüp 2", FakeGoogle.Lessons), (item.Title, item.Calendar));
        Assert.Equal(["Kulüp 2"], Remote(Google.Second));
    }

    [Fact]
    public async Task Kapatilan_takvim_sorar_yerelden_kalkar_Googleda_durur()
    {
        Google.Second.AddEvent("b", "Matematik", "2026-12-30T13:00:00+03:00", "2026-12-30T14:00:00+03:00");
        var calendar = await ConnectBoth();
        Assert.Equal(["Matematik"], Titles());

        calendar.ExtraRows[0].IsOn = false;
        Assert.Equal("“Dersler” kaldırılsın mı?", _prompts.Current!.Title);
        _prompts.Dismiss();
        Assert.True(calendar.ExtraRows[0].IsOn);

        calendar.ExtraRows[0].IsOn = false;
        Choose("Kaldır");
        await Finish(calendar);
        Assert.Empty(Titles());
        Assert.False(Assert.Single(calendar.ExtraRows).IsOn);
        Assert.Equal(["Matematik"], Remote(Google.Second));
    }

    [Fact]
    public async Task Gonderilmemis_degisiklik_varken_takvim_kaldirilmaz()
    {
        var calendar = await ConnectBoth();
        Events.Add(Guid.NewGuid(), Draft("Fizik", 14) with { Calendar = FakeGoogle.Lessons });
        Google.Fault = r => r.Method == HttpMethod.Post && r.RequestUri!.AbsolutePath.Contains("/ders/") ? HttpStatusCode.BadRequest : null;
        calendar.ExtraRows[0].IsOn = false;
        Choose("Kaldır");
        await Finish(calendar);

        Assert.Equal(["Fizik"], Titles());
        Assert.True(calendar.ExtraRows[0].IsOn);
    }

    [Fact]
    public async Task Gorunurluk_listesi_yalniz_iki_takvimde_cikar_ve_ayara_yazilir()
    {
        var preferences = new Preferences(new SettingsStore(Path.Combine(Database.Folder, "ayar.json")));
        var list = new CalendarListViewModel(Events, preferences);
        Assert.False(list.IsUseful);
        await ConnectBoth();
        list.Refresh();
        Assert.Equal(["Benim", "Dersler"], list.Rows.Select(r => r.Name));

        list.Rows[1].IsShown = false;
        Assert.Equal([FakeGoogle.Lessons], preferences.Current.HiddenCalendars);
        list.Rows[1].IsShown = true;
        Assert.Null(preferences.Current.HiddenCalendars);
    }

    private static List<string> Remote(FakeGoogle calendar) =>
        calendar.LiveEvents.Select(e => FakeGoogle.Text(e, "summary")!).Order(StringComparer.Ordinal).ToList();

    private static EventDraft Draft(string title, int hour) => new() { Title = title, Start = At(30, hour), End = At(30, hour + 1) };

    private static async Task Finish(AccountViewModel service)
    {
        for (var i = 0; service.Connection.IsBusy && i < 200; i++)
        {
            await Task.Delay(20);
        }

        Assert.False(service.Connection.IsBusy);
    }

    private List<string> Titles() => Data.Events.Select(e => e.Root.Title).Order(StringComparer.Ordinal).ToList();

    private void Move(Guid id, string? calendar)
    {
        var item = Occurrences.First(Data.Events.Single(e => e.Root.Id == id), TimeZoneInfo.Utc)!;
        Events.Change(item, EventDraft.From(item) with { Calendar = calendar }, EditScope.Series);
    }

    private void Choose(string option) => _prompts.Current!.Options.Single(o => o.Text == option).Command.Execute(null);

    private async Task<AccountViewModel> ConnectBoth()
    {
        var calendar = await Connect();
        await calendar.Connection.AddCalendarAsync(new GoogleResource(FakeGoogle.Lessons, "Dersler"));
        Assert.Single(calendar.Connection.Extras);
        return calendar;
    }

    private async Task<AccountViewModel> Connect()
    {
        var secrets = new SecretStore(Path.Combine(Database.Folder, "google"), TestSecrets.Protector());
        secrets.SaveClient(new OAuthClient("a", "b"));
        Google.GrantedScopes = "https://www.googleapis.com/auth/calendar.events.owned https://www.googleapis.com/auth/calendar.calendarlist.readonly https://www.googleapis.com/auth/tasks";
        GoogleConnection Create(string service) => new(service, Data, secrets, new HttpClient(Google), url => _ = Task.Run(async () =>
        {
            var query = HttpUtility.ParseQueryString(url.Query);
            using var client = new HttpClient();
            using var _ = await client.GetAsync($"{query["redirect_uri"]}/?state={query["state"]}&code=kod");
        }), Clock, (_, _) => Task.CompletedTask);
        var accounts = new AccountsViewModel(
            _prompts, secrets, Create(SyncServices.Calendar), Create(SyncServices.Tasks), Clock, () => Task.FromResult<string?>(null), _ => { });
        var calendar = accounts.Services[0];
        await calendar.Connection.ConnectAsync();
        await calendar.Connection.SelectAsync(new GoogleResource(FakeGoogle.Calendar, "Benim"), uploadExisting: false);
        Assert.Null(calendar.Problem);

        // Uygulama yeniden açılınca hesaptaki takvim listesi elde olmaz.
        return calendar;
    }
}
