using System.Text.Json.Nodes;

namespace Planlayici.Core;

/// <summary>Bağlanınca seçilebilen takvim ya da görev listesi.</summary>
/// <param name="Color">Takvimin Google'daki rengine en yakın renk; listelerde anlamı yoktur.</param>
public sealed record GoogleResource(string Id, string Name, EventColor Color = EventColor.Sage)
{
    /// <summary>Seçim kutusu ve ekran okuyucu yalnız adı söyler.</summary>
    public override string ToString() => Name;
}

public enum ConnectionStatus
{
    Disconnected,
    SigningIn,

    /// <summary>İzin var, takvim ya da liste seçilmedi.</summary>
    ChoosingResource,
    Connected,
    Syncing,
}

/// <summary>
/// Bir hizmetin bağlantısı: giriş, takvim ya da liste seçimi, eşitleme ve bağlantıyı kesme. Takvim ile
/// Görevler ayrı izin taşır; birini kesmek ötekini etkilemez.
/// </summary>
public sealed class GoogleConnection
{
    private static readonly TimeSpan SignInLimit = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RefreshBefore = TimeSpan.FromMinutes(2);

    private readonly PlannerData _data;
    private readonly SecretStore _secrets;
    private readonly GoogleOAuth _oauth;
    private readonly GoogleApi _api;
    private readonly TimeProvider _clock;
    private readonly string _service;
    private readonly ServiceSync _sync;
    private GoogleGrant? _grant;
    private CancellationTokenSource? _work;
    private string _account = "";

    /// <param name="openBrowser">Giriş sayfasını kullanıcının tarayıcısında açar.</param>
    /// <param name="delay">Yeniden denemeler arası bekleme; sınamalar beklemez.</param>
    public GoogleConnection(
        string service, PlannerData data, SecretStore secrets, HttpClient http, Action<Uri> openBrowser,
        TimeProvider clock, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        (_service, _data, _secrets, _clock) = (service, data, secrets, clock);
        _oauth = new GoogleOAuth(http, openBrowser, clock);
        _api = new GoogleApi(http, TokenAsync, delay);
        _sync = service == SyncServices.Calendar
            ? new CalendarSync(data, _api, clock)
            : new TasksSync(data, _api, clock);
        _grant = secrets.LoadGrant(service);
        Status = Settle();
    }

    public event Action? Changed;

    public ConnectionStatus Status { get; private set; }

    /// <summary>Son işin sonucu; henüz bir şey yapılmadıysa ya da sorun yoksa boş.</summary>
    public string? Problem { get; private set; }

    /// <summary>Yeniden giriş yapılmadan eşitlenemez.</summary>
    public bool NeedsSignIn { get; private set; }

    public IReadOnlyList<GoogleResource> Resources { get; private set; } = [];

    public SyncState? State => ServiceSync.StateOf(_data, _service);

    /// <summary>Ana takvimin yanında eşitlenen takvimler; görevlerde hep boş.</summary>
    public IReadOnlyList<SyncState> Extras => _service == SyncServices.Calendar ? ServiceSync.ExtraCalendars(_data) : [];

    public int PendingCount => Services.Sum(s => ServiceSync.CountPending(_data, s));

    public IReadOnlyList<SyncNote> Notes => Services.SelectMany(s => ServiceSync.NotesOf(_data, s))
        .OrderByDescending(n => n.HappenedAt).ToList();

    public bool IsBusy => _work is not null;

    private IEnumerable<string> Services => Extras.Select(e => e.Service).Prepend(_service);

    private IReadOnlyList<string> Scopes => _service == SyncServices.Calendar
        ?
        [
            "https://www.googleapis.com/auth/calendar.events.owned",
            "https://www.googleapis.com/auth/calendar.calendarlist.readonly",
        ]
        : ["https://www.googleapis.com/auth/tasks"];

    /// <summary>Tarayıcıda girişi başlatır. Daha önce seçilmiş takvim ya da liste duruyorsa onunla sürer.</summary>
    public Task ConnectAsync() => RunAsync(ConnectionStatus.SigningIn, async cancel =>
    {
        var client = _secrets.LoadClient() ?? throw new GoogleSignInException(L.T("Önce Google istemci dosyasını seç."));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(SignInLimit);
        GoogleGrant grant;
        try
        {
            grant = await _oauth.SignInAsync(client, Scopes, limit.Token);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new GoogleSignInException(L.T("Giriş beş dakika içinde tamamlanmadı. Yeniden dene."));
        }

        SaveGrant(grant);
        NeedsSignIn = false;
        await LoadResourcesAsync(cancel);
        if (State is { } state)
        {
            if (state.Account == _account && Resources.Any(r => r.Id == state.Resource))
            {
                Report(await SyncAllAsync(cancel));
            }
            else
            {
                Problem = L.F($"Daha önce seçilen “{state.ResourceName}” bu hesapta yok. Yeni bir seçim yap.");
                IsChoosing = true;
            }
        }
    });

    /// <summary>Başka bir takvim ya da liste seçmek için güncel listeyi getirir.</summary>
    public Task ChooseAgainAsync() => RunAsync(ConnectionStatus.Syncing, async cancel =>
    {
        await LoadResourcesAsync(cancel);
        IsChoosing = true;
    });

    /// <param name="uploadExisting">Eldeki kayıtlar da Google'a gönderilsin mi?</param>
    public Task SelectAsync(GoogleResource resource, bool uploadExisting) => RunAsync(ConnectionStatus.Syncing, async cancel =>
    {
        ServiceSync.Select(_data, _clock, _service, _account, resource.Id, resource.Name, uploadExisting);
        IsChoosing = false;
        Report(await SyncAllAsync(cancel));
    });

    /// <summary>Ek takvim olarak açılabilecekleri göstermek için hesaptaki takvimleri okur.</summary>
    public Task LoadCalendarsAsync() => RunAsync(ConnectionStatus.Syncing, LoadResourcesAsync);

    public Task AddCalendarAsync(GoogleResource calendar) => RunAsync(ConnectionStatus.Syncing, async cancel =>
    {
        if (State is { } main && main.Resource != calendar.Id && Extras.All(e => e.Resource != calendar.Id))
        {
            CalendarSync.Add(_data, main.Account, calendar);
            Report(await SyncAllAsync(cancel));
        }
    });

    /// <summary>
    /// Takvimi buradan kaldırır; etkinlikleri Google'da kalır. Henüz gitmemiş değişiklik varsa önce gönderir,
    /// gönderilemezse kaldırmaz.
    /// </summary>
    public Task RemoveCalendarAsync(string calendar) => RunAsync(ConnectionStatus.Syncing, async cancel =>
    {
        var service = SyncServices.CalendarService(calendar);
        if (ServiceSync.CountPending(_data, service) > 0)
        {
            var outcome = await new CalendarSync(_data, _api, _clock, calendar).RunAsync(cancel);
            if (ServiceSync.CountPending(_data, service) > 0)
            {
                Report(outcome);
                Problem = L.T("Bu takvimde Google'a gitmemiş değişiklik var; kaybolmasın diye takvim kaldırılmadı.");
                return;
            }
        }

        CalendarSync.Remove(_data, calendar, keepsEvents: false);
    });

    public Task SyncAsync() => _grant is null || State is null || IsChoosing || NeedsSignIn
        ? Task.CompletedTask
        : RunAsync(ConnectionStatus.Syncing, async cancel => Report(await SyncAllAsync(cancel)));

    public void Cancel() => _work?.Cancel();

    /// <summary>
    /// İzni bu bilgisayardan siler. Google'daki izin iki hizmette ortaktır; öteki hizmet bağlı değilse o da
    /// geri alınır. Yerel kayıtlar ve bekleyen değişiklikler durur.
    /// </summary>
    public async Task DisconnectAsync(bool revokeAtGoogle)
    {
        _work?.Cancel();
        var grant = _grant;
        _grant = null;
        _secrets.DeleteGrant(_service);
        (Problem, NeedsSignIn, IsChoosing, Resources) = (null, false, false, []);
        Show(Settle());
        if (grant is not null && revokeAtGoogle)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try
            {
                await _oauth.RevokeAsync(grant, limit.Token);
            }
            catch (Exception e) when (e is GoogleUnavailableException or GoogleSignInException or OperationCanceledException)
            {
                Problem = L.T("Bu bilgisayardaki izin silindi. Google'daki izni myaccount.google.com/permissions adresinden kaldırabilirsin.");
                Changed?.Invoke();
            }
        }
    }

    public bool HasGrant => _grant is not null;

    private bool IsChoosing { get; set; }

    private ConnectionStatus Settle() =>
        _grant is null ? ConnectionStatus.Disconnected
        : State is null || IsChoosing ? ConnectionStatus.ChoosingResource
        : ConnectionStatus.Connected;

    private async Task RunAsync(ConnectionStatus status, Func<CancellationToken, Task> work)
    {
        if (_work is not null)
        {
            return;
        }

        using var source = _work = new CancellationTokenSource();
        Problem = null;
        Show(status);
        try
        {
            await work(source.Token);
        }
        catch (OperationCanceledException)
        {
            // Kullanıcı vazgeçti; durum eski haline döner.
        }
        catch (GoogleSignInException e)
        {
            Problem = e.Message;
            NeedsSignIn = _grant is not null;
        }
        catch (GoogleUnavailableException e)
        {
            Report(e.IsOffline ? SyncOutcome.Offline : SyncOutcome.Busy);
        }
        catch (GoogleApiException e)
        {
            Report(ServiceSync.OutcomeOf(e));
        }
        catch (Exception e) when (e is PlannerDataException or IOException or UnauthorizedAccessException)
        {
            Report(SyncOutcome.StorageFailed);
        }
        finally
        {
            _work = null;
            Show(Settle());
        }
    }

    /// <summary>Önce ana takvim, sonra ekler. Google'da silinmiş bir ek takvim ötekileri durdurmaz.</summary>
    private async Task<SyncOutcome> SyncAllAsync(CancellationToken cancel)
    {
        var outcome = await _sync.RunAsync(cancel);
        foreach (var extra in Extras)
        {
            if (outcome != SyncOutcome.Done)
            {
                break;
            }

            outcome = await new CalendarSync(_data, _api, _clock, extra.Resource).RunAsync(cancel);
            if (outcome == SyncOutcome.ResourceMissing)
            {
                CalendarSync.Remove(_data, extra.Resource, keepsEvents: true);
                _data.ApplyRemote(new ChangeSet(), t => SyncTables.AddNote(t, _service, _clock.GetUtcNow(), L.F(
                    $"“{extra.ResourceName}” takvimi Google'da bulunamadı; etkinlikleri yalnız bu bilgisayarda kaldı.")));
                outcome = SyncOutcome.Done;
            }
        }

        return outcome;
    }

    private void Report(SyncOutcome outcome)
    {
        NeedsSignIn = outcome == SyncOutcome.SignInNeeded;
        IsChoosing |= outcome == SyncOutcome.ResourceMissing;
        Problem = outcome switch
        {
            SyncOutcome.Done => null,
            SyncOutcome.Offline => L.T("İnternet yok. Değişiklikler bekliyor, bağlantı gelince gönderilecek."),
            SyncOutcome.Busy => L.T("Google şu an yanıt veremiyor. Birazdan yeniden denenecek."),
            SyncOutcome.SignInNeeded => L.T("Google izni sona ermiş ya da geri alınmış. Yeniden giriş yap."),
            SyncOutcome.ApiDisabled => _service == SyncServices.Calendar
                ? L.T("Google Cloud projesinde Google Calendar API açık değil. Açtıktan sonra yeniden dene.")
                : L.T("Google Cloud projesinde Google Tasks API açık değil. Açtıktan sonra yeniden dene."),
            SyncOutcome.ResourceMissing => _service == SyncServices.Calendar
                ? L.T("Seçilen takvim Google'da bulunamadı. Başka bir takvim seç.")
                : L.T("Seçilen liste Google'da bulunamadı. Başka bir liste seç."),
            _ => L.T("Kayıt dosyasına erişilemedi. Eşitleme yarım kaldı, sonra yeniden denenecek."),
        };
    }

    private void Show(ConnectionStatus status)
    {
        Status = status;
        Changed?.Invoke();
    }

    private void SaveGrant(GoogleGrant grant)
    {
        _grant = grant;
        _secrets.SaveGrant(_service, grant);
    }

    private async Task<string> TokenAsync(bool renew, CancellationToken cancel)
    {
        var grant = _grant ?? throw new GoogleSignInException(L.T("Google bağlantısı yok."));
        if (renew || grant.ExpiresAt - RefreshBefore <= _clock.GetUtcNow())
        {
            var client = _secrets.LoadClient() ?? throw new GoogleSignInException(L.T("Google istemci dosyasını yeniden seç."));
            var next = await _oauth.RefreshAsync(client, grant, cancel);
            cancel.ThrowIfCancellationRequested(); // Bu sırada bağlantı kesildiyse izin geri yazılmasın.
            SaveGrant(next);
            return next.AccessToken;
        }

        return grant.AccessToken;
    }

    private async Task LoadResourcesAsync(CancellationToken cancel)
    {
        if (_service == SyncServices.Tasks)
        {
            var (lists, _) = await _api.ListAsync($"{TasksSync.Root}/users/@me/lists?maxResults=100", cancel);
            Resources = lists.Select(l => Named(l, l.Text("title"))).ToList();
            return;
        }

        var (calendars, _) = await _api.ListAsync($"{CalendarSync.Root}/users/me/calendarList?minAccessRole=owner&maxResults=250", cancel);
        _account = calendars.Find(c => c.Flag("primary"))?.Text("id") ?? "";
        Resources = calendars.Where(c => c.Text("accessRole") == "owner")
            .OrderByDescending(c => c.Flag("primary"))
            .Select(c => Named(c, c.Text("summaryOverride") ?? c.Text("summary")) with
            {
                Color = EventMapping.NearestColor(c.Text("backgroundColor")),
            }).ToList();

        static GoogleResource Named(JsonObject item, string? name) =>
            new(item.Text("id") ?? "", string.IsNullOrWhiteSpace(name) ? EventMapping.UntitledText : name);
    }
}
