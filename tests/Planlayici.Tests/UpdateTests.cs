using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

/// <summary>Uygulamanın kendini yenilemesi ve hata kaydı. Ağa çıkmaz, hiçbir dosya çalıştırılmaz.</summary>
public sealed class UpdateTests : IDisposable
{
    private readonly TempDatabase _database = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero));
    private readonly List<string> _requests = [];
    private readonly List<string> _installed = [];
    private readonly List<Uri> _opened = [];
    private readonly byte[] _installer = RandomNumberGenerator.GetBytes(300_000);
    private string? _sum;
    private bool _isOffline;
    private bool _installs = true;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Yeni_surum_indirilir_denetlenir_ve_kurulur()
    {
        var model = Create();
        model.CheckForUpdates.Execute(null);
        Assert.Equal(("Yeni sürüm: 1.5.0", "Güncelle"), (model.UpdateTitle, model.UpdateText));

        model.Update.Execute(null);
        await Finish(model);
        var path = Assert.Single(_installed);
        Assert.Equal(_installer, File.ReadAllBytes(path));
        Assert.Contains("/emin-cool/planlayici/releases/download/v1.5.0/Planlayici-Windows.exe", _requests);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public async Task Ozeti_tutmayan_dosya_calistirilmaz_ve_silinir()
    {
        _sum = new string('a', 64);
        var model = Create();
        model.CheckForUpdates.Execute(null);
        model.Update.Execute(null);
        await Finish(model);

        Assert.Empty(_installed);
        Assert.Contains("kurulmadı ve silindi", model.Notice);
        Assert.Empty(Directory.GetFiles(Folder));
        Assert.True(model.HasUpdate); // Yeniden denenebilir.
    }

    [Fact]
    public async Task Baglanti_kesilirse_ve_kurulum_baslamazsa_nedeni_yazilir()
    {
        var model = Create();
        model.CheckForUpdates.Execute(null);
        _isOffline = true;
        model.Update.Execute(null);
        await Finish(model);
        Assert.StartsWith("Yeni sürüm indirilemedi", model.Notice);

        (_isOffline, _installs) = (false, false);
        model.Update.Execute(null);
        await Finish(model);
        Assert.StartsWith("Kurulum başlatılamadı", model.Notice);
    }

    [Fact]
    public void Kurulu_olmayan_kopya_indirme_sayfasini_acar()
    {
        var model = Create(isInstalled: false);
        model.CheckForUpdates.Execute(null);
        Assert.Equal(("İndirme sayfasını aç", null), (model.UpdateText, model.UpdateHint));
        model.Update.Execute(null);
        Assert.Equal([ProjectPages.Download], _opened);
    }

    [Fact]
    public void Kendiliginden_denetim_istenmedikce_calismaz_gunde_bir_sorar_ve_sessizdir()
    {
        var model = Create();
        model.CheckDaily();
        Assert.Empty(_requests);

        _isOffline = true;
        model.ChecksForUpdates = true;
        Assert.Single(_requests);
        Assert.Null(model.Notice);
        model.CheckDaily();
        Assert.Single(_requests);

        _isOffline = false;
        _clock.Now = _clock.Now.AddDays(1);
        model.CheckDaily();
        Assert.Equal((2, true, null), (_requests.Count, model.HasUpdate, model.Notice));
    }

    [Fact]
    public void Hata_kaydi_metin_tasimaz_ve_sinirli_kalir()
    {
        var log = new ErrorLog(Folder, new Version(1, 4, 0), _clock);
        Assert.False(log.HasEntries);
        log.Write(new InvalidOperationException("Gizli toplantı", new IOException(@"C:\Kisi\dosya")), "arayüz");

        var text = File.ReadAllText(log.FilePath);
        Assert.Contains("2026-12-29 09:00:00", text);
        Assert.Contains("System.InvalidOperationException", text);
        Assert.Contains("System.IO.IOException", text);
        Assert.DoesNotContain("Gizli", text);
        Assert.DoesNotContain("Kisi", text);

        File.WriteAllText(log.FilePath, new string('x', 600 * 1024));
        log.Write(new InvalidOperationException(), "arka plan");
        Assert.True(new FileInfo(log.FilePath).Length < 10_000);
        Assert.Equal(2, Directory.GetFiles(Folder).Length);
    }

    private string Folder => Path.Combine(_database.Folder, "guncelleme");

    private static async Task Finish(DataViewModel model)
    {
        for (var i = 0; model.IsUpdating && i < 200; i++)
        {
            await Task.Delay(20);
        }

        Assert.False(model.IsUpdating);
    }

    private DataViewModel Create(bool isInstalled = true)
    {
        var data = _database.Open(_clock);
        var http = new HttpClient(new Site(this));
        return new DataViewModel(
            data, new CalendarStore(data, _clock), new Backups(_database.Path),
            new Preferences(new SettingsStore(Path.Combine(_database.Folder, "ayar.json"))), new PromptHost(), new NoFiles(), _clock,
            new UpdateCheck(http, new Version(1, 4, 0, 0)), _opened.Add, _ => { },
            isInstalled ? new SelfUpdate(new UpdateDownload(http, Folder), Install) : null);
    }

    private bool Install(string path)
    {
        _installed.Add(path);
        return _installs;
    }

    private sealed class Site(UpdateTests test) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var path = request.RequestUri!.AbsolutePath;
            test._requests.Add(path);
            if (test._isOffline)
            {
                throw new HttpRequestException("çevrimdışı");
            }

            HttpContent content = path.EndsWith("/latest") ? new StringContent("""{"tag_name":"v1.5.0"}""")
                : path.EndsWith("SHA256SUMS.txt") ? new StringContent(
                    $"{new string('0', 64)}  Planlayici-Mac.dmg\n{test._sum ?? Convert.ToHexString(SHA256.HashData(test._installer)).ToLowerInvariant()}  Planlayici-Windows.exe\n",
                    Encoding.UTF8)
                : new ByteArrayContent(test._installer);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    private sealed class NoFiles : IFilePicker
    {
        public Task<string?> OpenAsync(string title, string kind, IReadOnlyList<string> extensions, string? folder = null) => Task.FromResult<string?>(null);

        public Task<string?> SaveAsync(string title, string name, string kind, string extension) => Task.FromResult<string?>(null);
    }
}
