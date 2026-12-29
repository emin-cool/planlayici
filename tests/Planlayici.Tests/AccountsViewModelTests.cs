using System.IO;
using System.Net.Http;
using System.Web;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

public sealed class AccountsViewModelTests : SyncTestBase
{
    private readonly PromptHost _prompts = new();
    private string? _picked;

    [Fact]
    public void Demo_profilinde_baglanti_sunulmaz()
    {
        var accounts = new AccountsViewModel(_prompts);
        Assert.True(accounts.IsDemo);
        Assert.False(accounts.NeedsClient);
        Assert.Empty(accounts.Services);
        Assert.Null(accounts.PanelText);
    }

    [Fact]
    public void Yanlis_istemci_dosyasi_soylenir_dogrusu_kabul_edilir()
    {
        var accounts = Create();
        Assert.True(accounts.NeedsClient);
        accounts.ChooseClient.Execute(null);
        Assert.Null(accounts.Problem);

        _picked = Path.Combine(Database.Folder, "istemci.json");
        File.WriteAllText(_picked, """{"web":{"client_id":"a","client_secret":"b"}}""");
        accounts.ChooseClient.Execute(null);
        Assert.Contains("Desktop app", accounts.Problem);
        Assert.True(accounts.NeedsClient);

        File.WriteAllText(_picked, """{"installed":{"client_id":"a","client_secret":"b"}}""");
        accounts.ChooseClient.Execute(null);
        Assert.Null(accounts.Problem);
        Assert.True(accounts.HasClient);
        Assert.True(Create().HasClient);
    }

    [Fact]
    public async Task Panel_yalniz_gercek_baglantiyi_yazar_ve_kesmeden_once_sorulur()
    {
        new SecretStore(Folder, new WindowsSecretProtector()).SaveClient(new OAuthClient("a", "b"));
        Google.GrantedScopes = "https://www.googleapis.com/auth/tasks";
        var accounts = Create();
        var tasks = accounts.Services[1];
        Assert.Equal("Google bağlı değil", accounts.Summary);

        await tasks.Connection.ConnectAsync();
        Assert.True(tasks.IsChoosing);
        Assert.Null(accounts.PanelText);
        Assert.Equal("Görevlerim", tasks.Selected!.ToString());
        Assert.False(accounts.CanChangeClient);

        await tasks.Connection.SelectAsync(tasks.Selected, tasks.UploadsExisting);
        Assert.Equal("Google Tasks bağlı", accounts.Summary);
        Assert.StartsWith("Google Tasks: ", accounts.PanelText);
        Assert.EndsWith("eşitlendi", accounts.PanelText);

        Tasks.Add(Guid.NewGuid(), new TaskDraft { Title = "Yeni" });
        accounts.Refresh();
        Assert.Equal("Google Tasks: 1 değişiklik bekliyor", accounts.PanelText);
        Assert.EndsWith("1 değişiklik bekliyor", tasks.DetailText);

        tasks.Disconnect.Execute(null);
        Assert.True(tasks.Connection.HasGrant);
        _prompts.Dismiss();
        Assert.True(tasks.Connection.HasGrant);
        tasks.Disconnect.Execute(null);
        _prompts.Current!.Options[0].Command.Execute(null);
        for (var i = 0; tasks.Connection.HasGrant && i < 100; i++)
        {
            await Task.Delay(20);
        }

        Assert.False(tasks.Connection.HasGrant);
        Assert.Null(accounts.PanelText);
        Assert.Single(Data.Tasks);
    }

    private string Folder => Path.Combine(Database.Folder, "google");

    private AccountsViewModel Create()
    {
        var secrets = new SecretStore(Folder, new WindowsSecretProtector());
        GoogleConnection Connect(string service) => new(service, Data, secrets, new HttpClient(Google), url => _ = Task.Run(async () =>
        {
            var query = HttpUtility.ParseQueryString(url.Query);
            using var client = new HttpClient();
            using var _ = await client.GetAsync($"{query["redirect_uri"]}/?state={query["state"]}&code=kod");
        }), Clock, (_, _) => Task.CompletedTask);
        return new AccountsViewModel(
            _prompts, secrets, Connect(SyncServices.Calendar), Connect(SyncServices.Tasks), Clock, () => Task.FromResult(_picked), _ => { });
    }
}
