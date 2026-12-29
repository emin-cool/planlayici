using System.IO;
using System.Net;
using System.Net.Http;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

public sealed class DataViewModelTests : IDisposable
{
    private readonly TempDatabase _database = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero));
    private readonly PromptHost _prompts = new();
    private readonly FakePicker _files = new();
    private readonly PlannerData _data;
    private readonly CalendarStore _events;
    private readonly Backups _backups;
    private readonly Preferences _preferences;
    private readonly DataViewModel _model;
    private string _release = """{"tag_name":"v1.2.0"}""";
    private HttpStatusCode _status = HttpStatusCode.OK;
    private bool _restarted;

    public DataViewModelTests()
    {
        _data = _database.Open(_clock);
        _events = new CalendarStore(_data, _clock);
        _backups = new Backups(_database.Path);
        _preferences = new Preferences(new SettingsStore(Path.Combine(_database.Folder, "ayar.json")));
        _model = new DataViewModel(
            _data, _events, _backups, _preferences, _prompts, _files, _clock,
            new UpdateCheck(new HttpClient(new Reply(() => (_status, _release))), new Version(1, 1, 0, 0)),
            _ => { },
            before => _restarted = before());
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Yedek_alinir_ve_geri_yuklenir()
    {
        Add("Eski");
        _files.Path = Path.Combine(_database.Folder, "kopya.db");
        _model.Backup.Execute(null);
        Assert.Equal("Yedek kaydedildi: kopya.db", _model.Notice);

        Add("Yeni");
        _model.Restore.Execute(null);
        Assert.False(_restarted);
        Choose("Geri yükle");
        Assert.True(_restarted);
        Assert.Equal(2, _data.Events.Count); // Açık kayıtlar yeniden açılana kadar aynı.

        _database.CloseAll();
        Assert.True(_backups.ApplyRestore(_clock.Now));
        Assert.False(_backups.ApplyRestore(_clock.Now));
        Assert.Equal(["Eski"], _database.Open().Events.Select(e => e.Root.Title));
        Assert.Single(Directory.GetFiles(_backups.Folder, "geri-yukleme-oncesi-*.db"));
    }

    [Fact]
    public void Yedek_olmayan_dosya_reddedilir()
    {
        _files.Path = Path.Combine(_database.Folder, "resim.db");
        File.WriteAllText(_files.Path, "bu bir veritabanı değil");
        _model.Restore.Execute(null);
        Choose("Geri yükle");

        Assert.False(_restarted);
        Assert.Contains("yedeği değil", _model.Notice);
        _database.CloseAll();
        Assert.False(_backups.ApplyRestore(_clock.Now));
    }

    [Fact]
    public void Gunluk_yedekler_sinirli_kalir()
    {
        using var connection = PlannerDatabase.Open(Path.Combine(_database.Folder, "b", "planlayici.db"), out _);
        var backups = new Backups(Path.Combine(_database.Folder, "b", "planlayici.db"));
        for (var day = 0; day < Backups.Kept + 3; day++)
        {
            Assert.True(backups.TakeDaily(connection, new DateOnly(2026, 12, 1).AddDays(day)));
            Assert.True(backups.TakeDaily(connection, new DateOnly(2026, 12, 1).AddDays(day)));
        }

        var names = Directory.GetFiles(backups.Folder).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(Backups.Kept, names.Count);
        Assert.Equal("gunluk-2026-12-04.db", names[0]);
    }

    [Fact]
    public void Dosya_sorularak_alinir_tek_adimda_geri_alinir()
    {
        Add("Bir");
        Add("İki");
        _files.Path = Path.Combine(_database.Folder, "takvim.ics");
        _model.Export.Execute(null);
        while (_data.Undo() is not null)
        {
        }

        Assert.Empty(_data.Events);
        _model.Import.Execute(null);
        Assert.Empty(_data.Events);
        Assert.Equal("2 etkinlik eklensin mi?", _prompts.Current!.Title);
        Choose("Ekle");
        Assert.Equal(2, _data.Events.Count);

        _model.Import.Execute(null);
        Choose("Ekle");
        Assert.Equal(2, _data.Events.Count); // Aynı dosya çoğaltmaz.
        _data.Undo();
        _data.Undo();
        Assert.Empty(_data.Events);
    }

    [Fact]
    public void Dil_secimi_kaydedilir_ve_yeniden_acmayi_sorar()
    {
        Assert.Equal("tr", _model.Language);
        _model.Language = "en";
        Assert.Equal("en", new SettingsStore(Path.Combine(_database.Folder, "ayar.json")).Load().Language);
        Choose("Şimdi yeniden aç");
        Assert.True(_restarted);
    }

    [Fact]
    public void Yeni_surum_yalniz_istenince_sorulur()
    {
        _model.CheckForUpdates.Execute(null);
        Assert.Equal(("Yeni sürüm var: 1.2.0", true), (_model.Notice, _model.HasUpdate));

        _release = """{"tag_name":"v1.1.0"}""";
        _model.CheckForUpdates.Execute(null);
        Assert.Equal(("En yeni sürümü kullanıyorsun.", false), (_model.Notice, _model.HasUpdate));

        _status = HttpStatusCode.NotFound;
        _model.CheckForUpdates.Execute(null);
        Assert.StartsWith("Denetlenemedi", _model.Notice);
    }

    [Fact]
    public void Hizli_ekleme_dogru_sayfaya_yazar_ve_tanitim_bir_kez_gorunur()
    {
        var main = new MainViewModel(
            new CalendarViewModel(_events, _clock, _prompts),
            new TasksViewModel(new TaskStore(_data), _events, _clock, _prompts),
            _prompts,
            new AccountsViewModel(_prompts),
            _model,
            isDemo: false,
            _clock);
        main.Welcome(_preferences, null);
        Choose("Hızlı ekle");
        Assert.True(main.QuickAdd.IsOpen);
        main.Welcome(_preferences, null);
        Assert.True(_prompts.IsClosed);

        main.QuickAdd.Text = "süt al";
        main.QuickAdd.Submit.Execute(null);
        Assert.Equal((true, "“Süt al” eklendi."), (main.IsTasks, main.Tasks.Message));

        main.QuickAdd.Open.Execute(null);
        main.QuickAdd.Text = "15 ocak 10:00 sınav";
        main.QuickAdd.Submit.Execute(null);
        Assert.Equal((true, "“Sınav” eklendi.", new DateOnly(2027, 1, 15)), (main.IsCalendar, main.Calendar.Message, main.Calendar.Date));

        main.QuickAdd.Open.Execute(null);
        Assert.True(main.HandleEscape());
        Assert.False(main.QuickAdd.IsOpen);
    }

    private void Add(string title) => _events.Add(Guid.NewGuid(), new EventDraft
    {
        Title = title, Start = new DateTime(2026, 12, 30, 10, 0, 0), End = new DateTime(2026, 12, 30, 11, 0, 0),
    });

    private void Choose(string option) => _prompts.Current!.Options.Single(o => o.Text == option).Command.Execute(null);

    private sealed class FakePicker : IFilePicker
    {
        public string? Path { get; set; }

        public Task<string?> OpenAsync(string title, string kind, IReadOnlyList<string> extensions, string? folder = null) =>
            Task.FromResult(Path);

        public Task<string?> SaveAsync(string title, string name, string kind, string extension) => Task.FromResult(Path);
    }

    private sealed class Reply(Func<(HttpStatusCode Status, string Body)> next) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation) =>
            Task.FromResult(new HttpResponseMessage(next().Status) { Content = new StringContent(next().Body) });
    }
}
