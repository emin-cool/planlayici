using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

/// <summary>Giriş akışı: tarayıcının yerine sınama, yerel adrese gerçek bir HTTP isteği gönderir.</summary>
public sealed class GoogleConnectionTests : SyncTestBase
{
    private const string AllScopes =
        "https://www.googleapis.com/auth/calendar.events.owned https://www.googleapis.com/auth/calendar.calendarlist.readonly "
        + "https://www.googleapis.com/auth/tasks";

    private readonly List<Uri> _opened = [];
    private Func<Uri, Task> _browser;
    private string? _page;
    private Task _visit = Task.CompletedTask;

    public GoogleConnectionTests()
    {
        Google.GrantedScopes = AllScopes;
        _browser = url => VisitAsync(url, "code=kod");
        Secrets.SaveClient(new OAuthClient("kimlik", "gizli"));
    }

    private string SecretFolder => Path.Combine(Database.Folder, "google");

    private SecretStore Secrets => new(SecretFolder, TestSecrets.Protector());

    [Fact]
    public async Task Giris_PKCE_ve_yerel_adresle_yapilir_sonra_takvim_secilir()
    {
        var connection = Connect(SyncServices.Calendar);
        await connection.ConnectAsync();

        Assert.Null(connection.Problem);
        Assert.Equal(ConnectionStatus.ChoosingResource, connection.Status);
        Assert.Equal(["Benim", "Dersler"], connection.Resources.Select(r => r.Name));

        var query = HttpUtility.ParseQueryString(Assert.Single(_opened).Query);
        Assert.Equal(("https", "accounts.google.com"), (_opened[0].Scheme, _opened[0].Host));
        Assert.Matches(@"^http://127\.0\.0\.1:\d+$", query["redirect_uri"]!);
        Assert.Equal("S256", query["code_challenge_method"]);
        var challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(Google.LastForm["code_verifier"])))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(challenge, query["code_challenge"]);
        Assert.DoesNotContain("gizli", _opened[0].ToString());
        await _visit; // Giriş, tarayıcı sayfayı okumayı bitirmeden tamamlanabilir.
        Assert.Contains("Giriş alındı", _page);

        Google.AddEvent("a", "Uzak", "2026-12-30", "2026-12-31");
        await connection.SelectAsync(connection.Resources[0], uploadExisting: false);
        Assert.Equal((ConnectionStatus.Connected, "Benim"), (connection.Status, connection.State!.ResourceName));
        Assert.Single(Data.Events);
    }

    [Fact]
    public async Task Iki_hizmet_ayri_izin_ister_ve_ayri_kesilir()
    {
        var (calendar, tasks) = (Connect(SyncServices.Calendar), Connect(SyncServices.Tasks));
        await calendar.ConnectAsync();
        await calendar.SelectAsync(calendar.Resources[0], false);
        Assert.Equal(ConnectionStatus.Disconnected, tasks.Status);
        await tasks.ConnectAsync();
        await tasks.SelectAsync(tasks.Resources[0], false);
        Assert.Equal("https://www.googleapis.com/auth/tasks", HttpUtility.ParseQueryString(_opened[1].Query)["scope"]);

        await tasks.DisconnectAsync(revokeAtGoogle: false);
        Assert.DoesNotContain(Google.Log, l => l.Contains("/revoke"));
        await calendar.SyncAsync();
        Assert.Equal((ConnectionStatus.Connected, null), (calendar.Status, calendar.Problem));

        await calendar.DisconnectAsync(revokeAtGoogle: true);
        Assert.Contains(Google.Log, l => l.Contains("/revoke"));
        Assert.Equal("yenileme", Google.LastForm["token"]);
        Assert.False(Connect(SyncServices.Calendar).HasGrant);
    }

    [Fact]
    public async Task Kesik_baglantida_yazilanlar_yeniden_girince_gonderilir()
    {
        var connection = Connect(SyncServices.Tasks);
        await connection.ConnectAsync();
        await connection.SelectAsync(connection.Resources[0], false);
        await connection.DisconnectAsync(true);

        Tasks.Add(Guid.NewGuid(), new TaskDraft { Title = "Kesikken" });
        await connection.SyncAsync();
        Assert.Empty(Google.LiveTasks);
        Assert.Equal(1, connection.PendingCount);

        await connection.ConnectAsync();
        Assert.Equal(ConnectionStatus.Connected, connection.Status);
        Assert.Single(Google.LiveTasks);
    }

    [Fact]
    public async Task Izin_reddi_eksik_izin_ve_yabanci_istek_baglamaz()
    {
        var connection = Connect(SyncServices.Calendar);
        _browser = url => VisitAsync(url, "error=access_denied");
        await connection.ConnectAsync();
        Assert.Equal((ConnectionStatus.Disconnected, "Google'da izin verilmedi."), (connection.Status, connection.Problem));

        Google.GrantedScopes = "https://www.googleapis.com/auth/calendar.events.owned";
        _browser = async url =>
        {
            await VisitAsync(url, "code=sahte", state: "yanlis");
            Assert.Contains("kullanılmıyor", _page);
            await VisitAsync(url, "code=kod");
        };
        await connection.ConnectAsync();
        Assert.Equal("kod", Google.LastForm["code"]);
        Assert.Equal(ConnectionStatus.Disconnected, connection.Status);
        Assert.Contains("izin kutularının tümünü", connection.Problem);
    }

    [Fact]
    public async Task Giris_uygulamadan_iptal_edilebilir_ve_dinleme_biter()
    {
        var connection = Connect(SyncServices.Calendar);
        _browser = _ => Task.CompletedTask;
        var work = connection.ConnectAsync();
        Assert.Equal(ConnectionStatus.SigningIn, connection.Status);
        connection.Cancel();
        await work;

        Assert.Equal((ConnectionStatus.Disconnected, null), (connection.Status, connection.Problem));
        var port = new Uri(HttpUtility.ParseQueryString(_opened[0].Query)["redirect_uri"]!).Port;
        using var client = new TcpClient();
        await Assert.ThrowsAnyAsync<SocketException>(() => client.ConnectAsync(IPAddress.Loopback, port));
    }

    [Fact]
    public async Task Yeniden_baslatinca_bagli_kalir_eski_anahtari_yeniler_geri_alinan_izinde_giris_ister()
    {
        var first = Connect(SyncServices.Tasks);
        await first.ConnectAsync();
        await first.SelectAsync(first.Resources[0], false);

        Later(120);
        var second = Connect(SyncServices.Tasks);
        Assert.Equal(ConnectionStatus.Connected, second.Status);
        await second.SyncAsync();
        Assert.Null(second.Problem);
        Assert.Equal("refresh_token", Google.LastForm["grant_type"]);

        Later(120);
        Google.RefreshError = "invalid_grant";
        await second.SyncAsync();
        Assert.True(second.NeedsSignIn);
        Assert.Contains("Yeniden giriş yap", second.Problem);
        var before = Google.Log.Count;
        await second.SyncAsync();
        Assert.Equal(before, Google.Log.Count);

        Google.RefreshError = null;
        await second.ConnectAsync();
        Assert.Equal((false, null), (second.NeedsSignIn, second.Problem));
    }

    [Fact]
    public async Task Izinler_diskte_okunur_durmaz_bozulursa_yeniden_giris_istenir()
    {
        await Connect(SyncServices.Tasks).ConnectAsync();
        foreach (var file in Directory.GetFiles(SecretFolder))
        {
            var text = Encoding.UTF8.GetString(File.ReadAllBytes(file));
            Assert.DoesNotContain("yenileme", text);
            Assert.DoesNotContain("gizli", text);
        }

        File.WriteAllText(Path.Combine(SecretFolder, "tasks.bin"), "bozuk");
        Assert.Equal(ConnectionStatus.Disconnected, Connect(SyncServices.Tasks).Status);
    }

    [Fact]
    public async Task Istemci_dosyasi_yoksa_tarayici_acilmaz()
    {
        Directory.Delete(SecretFolder, recursive: true);
        var connection = Connect(SyncServices.Tasks);
        await connection.ConnectAsync();
        Assert.Empty(_opened);
        Assert.Contains("istemci dosyasını seç", connection.Problem);
    }

    [Theory]
    [InlineData("""{"installed":{"client_id":"a","client_secret":"b","token_uri":"https://kotu.example"}}""", true)]
    [InlineData("""{"web":{"client_id":"a","client_secret":"b"}}""", false)]
    [InlineData("""{"installed":{"client_id":"a"}}""", false)]
    [InlineData("""{"type":"service_account"}""", false)]
    [InlineData("[]", false)]
    [InlineData("metin", false)]
    public void Istemci_dosyasi_turu_denetlenir(string json, bool isValid)
    {
        if (isValid)
        {
            Assert.Equal(new OAuthClient("a", "b"), OAuthClient.Parse(json));
        }
        else
        {
            Assert.Throws<FormatException>(() => OAuthClient.Parse(json));
        }
    }

    private GoogleConnection Connect(string service) => new(
        service, Data, Secrets, new HttpClient(Google),
        url =>
        {
            _opened.Add(url);
            _visit = Task.Run(() => _browser(url));
        },
        Clock, (_, _) => Task.CompletedTask);

    private async Task VisitAsync(Uri url, string answer, string? state = null)
    {
        var query = HttpUtility.ParseQueryString(url.Query);
        using var client = new HttpClient();
        using var response = await client.GetAsync($"{query["redirect_uri"]}/?state={state ?? query["state"]}&{answer}");
        _page = await response.Content.ReadAsStringAsync();
    }
}
