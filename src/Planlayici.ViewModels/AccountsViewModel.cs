using System.IO;
using System.Security.Cryptography;
using System.Windows.Input;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Ana takvimin yanında eşitlenebilecek takvim.</summary>
public sealed class ExtraCalendarRow(string name, bool isOn, Action<bool> change) : ObservableObject
{
    public string Name { get; } = name;

    public bool IsOn
    {
        get => isOn;
        set
        {
            if (value != isOn)
            {
                change(value);
                Raise(); // Kaldırma önce sorulur; vazgeçilirse anahtar eski yerine döner.
            }
        }
    }
}

/// <summary>Hesaplar sayfasındaki tek hizmet: Google Takvim ya da Google Tasks.</summary>
public sealed class AccountViewModel : ObservableObject
{
    private readonly GoogleConnection _connection;
    private readonly TimeProvider _clock;
    private GoogleResource? _selected;
    private bool _uploadsExisting;
    private readonly Action<AccountViewModel, SyncState>? _removeCalendar;

    /// <param name="disconnect">Soruyu sorar ve bağlantıyı keser.</param>
    /// <param name="removeCalendar">Soruyu sorar ve ek takvimi kaldırır.</param>
    public AccountViewModel(
        string name, string resourceLabel, GoogleConnection connection, TimeProvider clock, Action<AccountViewModel> disconnect,
        Action<AccountViewModel, SyncState>? removeCalendar = null)
    {
        (Name, ResourceLabel, _connection, _clock) = (name, resourceLabel, connection, clock);
        Connect = new RelayCommand(() => _ = _connection.ConnectAsync());
        _removeCalendar = removeCalendar;
        ShowCalendars = new RelayCommand(() => _ = connection.LoadCalendarsAsync());
        Cancel = new RelayCommand(_connection.Cancel);
        Sync = new RelayCommand(() => _ = _connection.SyncAsync());
        ChooseAgain = new RelayCommand(() => _ = _connection.ChooseAgainAsync());
        Disconnect = new RelayCommand(() => disconnect(this));
        UseSelected = new RelayCommand(() =>
        {
            if (Selected is { } resource)
            {
                _ = _connection.SelectAsync(resource, UploadsExisting);
            }
        });
        _connection.Changed += () =>
        {
            Selected = Resources.FirstOrDefault(r => r.Id == (Selected?.Id ?? _connection.State?.Resource)) ?? Resources.FirstOrDefault();
            Raise("");
        };
    }

    public string Name { get; }

    public string ResourceLabel { get; }

    public GoogleConnection Connection => _connection;

    public ICommand Connect { get; }

    public ICommand Cancel { get; }

    public ICommand Sync { get; }

    public ICommand ChooseAgain { get; }

    public ICommand Disconnect { get; }

    public ICommand UseSelected { get; }

    /// <summary>Hesaptaki takvimleri okur; seçenekler ancak ondan sonra bilinir.</summary>
    public ICommand ShowCalendars { get; }

    /// <summary>Eşitlenen ek takvimler ve okunduysa hesaptaki diğerleri.</summary>
    public IReadOnlyList<ExtraCalendarRow> ExtraRows
    {
        get
        {
            var extras = _connection.Extras;
            return extras.Select(e => new ExtraCalendarRow(e.ResourceName, true, _ => _removeCalendar?.Invoke(this, e)))
                .Concat(Resources.Where(r => r.Id != _connection.State?.Resource && extras.All(e => e.Resource != r.Id))
                    .Select(r => new ExtraCalendarRow(r.Name, false, _ => _connection.AddCalendarAsync(r))))
                .OrderBy(r => r.Name, StringComparer.Create(L.Culture, ignoreCase: true)).ToList();
        }
    }

    public bool HasExtraRows => ShowsExtras && ExtraRows.Count > 0;

    public bool ShowsExtras => _removeCalendar is not null && IsConnected;

    public bool CanShowCalendars => ShowsExtras && CanSync && Resources.Count == 0;

    /// <summary>Hesapta başka takvim yoksa neden boş olduğu.</summary>
    public string? ExtrasHint => ShowsExtras && Resources.Count > 0 && ExtraRows.Count == 0
        ? L.T("Bu hesapta sana ait başka takvim yok. Google Takvim'de yeni bir takvim açarsan burada görünür.")
        : null;

    public IReadOnlyList<GoogleResource> Resources => _connection.Resources;

    public GoogleResource? Selected
    {
        get => _selected;
        set => Set(ref _selected, value);
    }

    /// <summary>Kapalıysa yalnız bundan sonra eklenenler Google'a gider.</summary>
    public bool UploadsExisting
    {
        get => _uploadsExisting;
        set => Set(ref _uploadsExisting, value);
    }

    public bool IsConnected => _connection.HasGrant && _connection.State is not null && !IsChoosing;

    public bool CanConnect => !_connection.IsBusy && (!_connection.HasGrant || _connection.NeedsSignIn);

    public string ConnectText => _connection.NeedsSignIn ? L.T("Yeniden giriş yap") : L.T("Bağlan");

    public bool IsSigningIn => _connection.Status == ConnectionStatus.SigningIn;

    public bool IsChoosing => _connection.Status == ConnectionStatus.ChoosingResource && !_connection.NeedsSignIn;

    public bool CanSync => _connection.Status == ConnectionStatus.Connected && !_connection.NeedsSignIn;

    public bool CanDisconnect => _connection.HasGrant && !IsSigningIn;

    public string? Problem => _connection.Problem;

    public string StatusText => _connection.Status switch
    {
        ConnectionStatus.Disconnected => L.T("Bağlı değil"),
        ConnectionStatus.SigningIn => L.T("Tarayıcıda giriş bekleniyor…"),
        ConnectionStatus.Syncing => L.T("Eşitleniyor…"),
        ConnectionStatus.ChoosingResource => L.T("İzin verildi, seçim bekliyor"),
        _ when _connection.NeedsSignIn => L.T("Yeniden giriş gerekli"),
        _ when _connection.Extras.Count is > 0 and var count => L.F($"Bağlı: {_connection.State!.ResourceName} ve {count} takvim daha"),
        _ => L.F($"Bağlı: {_connection.State!.ResourceName}"),
    };

    /// <summary>"Son eşitleme 12:40 · 2 değişiklik bekliyor"</summary>
    public string DetailText
    {
        get
        {
            if (_connection.State is not { } state)
            {
                return "";
            }

            var synced = state.SyncedAt is { } moment ? L.F($"Son eşitleme {TimeText(moment)}") : L.T("Henüz eşitlenmedi");
            return _connection.PendingCount is > 0 and var count ? L.F($"{synced} · {count} değişiklik bekliyor") : synced;
        }
    }

    public IReadOnlyList<string> Notes => _connection.Notes.Take(5)
        .Select(n => $"{TimeText(n.HappenedAt)}  {n.Text}").ToList();

    public bool HasNotes => Notes.Count > 0;

    public string TimeText(DateTimeOffset moment)
    {
        var local = TimeZoneInfo.ConvertTime(moment, _clock.LocalTimeZone);
        var isToday = local.Date == _clock.GetLocalNow().Date;
        return local.ToString(isToday ? "HH:mm" : "d MMM HH:mm", L.Culture);
    }

    /// <summary>Kuyruk ya da saat değişmiş olabilir.</summary>
    public void Refresh() => Raise("");
}

/// <summary>Google istemci dosyası ve iki hizmetin bağlantısı.</summary>
public sealed class AccountsViewModel : ObservableObject
{
    private static readonly Uri ConsolePage = new("https://console.cloud.google.com/");

    private readonly SecretStore? _secrets;
    private readonly PromptHost _prompts;
    private string? _problem;
    private bool _hasClient;

    /// <summary>Demo profilinde hesap bağlanamaz.</summary>
    public AccountsViewModel(PromptHost prompts)
        : this(prompts, null, null, null, TimeProvider.System, () => Task.FromResult<string?>(null), _ => { })
    {
    }

    public AccountsViewModel(
        PromptHost prompts, SecretStore? secrets, GoogleConnection? calendar, GoogleConnection? tasks,
        TimeProvider clock, Func<Task<string?>> pickClient, Action<Uri> openBrowser)
    {
        _prompts = prompts;
        _secrets = secrets;
        Services = calendar is null || tasks is null
            ? []
            :
            [
                new AccountViewModel(L.T("Google Takvim"), L.T("Eşitlenecek takvim"), calendar, clock, AskDisconnect, AskRemoveCalendar),
                new AccountViewModel("Google Tasks", L.T("Eşitlenecek liste"), tasks, clock, AskDisconnect),
            ];
        _hasClient = secrets?.LoadClient() is not null;
        ChooseClient = new RelayCommand(async () =>
        {
            if (await pickClient() is { } path)
            {
                ReadClient(path);
            }
        });
        OpenConsole = new RelayCommand(() => openBrowser(ConsolePage));
        foreach (var service in Services)
        {
            service.Connection.Changed += () => Raise("");
        }
    }

    public IReadOnlyList<AccountViewModel> Services { get; }

    public bool IsAvailable => Services.Count > 0;

    public bool IsDemo => !IsAvailable;

    public ICommand ChooseClient { get; }

    public ICommand OpenConsole { get; }

    public bool HasClient => _hasClient;

    public bool NeedsClient => IsAvailable && !_hasClient;

    /// <summary>İzinler istemciye bağlıdır; bağlıyken değiştirmek ikisini de geçersiz kılardı.</summary>
    public bool CanChangeClient => _hasClient && Services.All(s => !s.Connection.HasGrant && !s.Connection.IsBusy);

    public string? Problem
    {
        get => _problem;
        private set => Set(ref _problem, value);
    }

    /// <summary>Menüdeki kısa durum.</summary>
    public string Summary
    {
        get
        {
            var connected = Services.Where(s => s.Connection.HasGrant).ToList();
            return connected.Count == 0 ? L.T("Google bağlı değil")
                : connected.Find(s => s.Connection.NeedsSignIn) is { } waiting ? L.F($"{waiting.Name}: giriş gerekli")
                : string.Join(", ", connected.Select(s => s.Name)) + L.T(" bağlı");
        }
    }

    /// <summary>Panelin alt satırı; yalnız gerçekten bağlı hizmetleri anlatır.</summary>
    public string? PanelText
    {
        get
        {
            var connected = Services.Where(s => s.IsConnected).ToList();
            if (connected.Count == 0)
            {
                return null;
            }

            var names = string.Join(L.T(" ve "), connected.Select(s => s.Name));
            if (connected.Find(s => s.Connection.NeedsSignIn) is { } waiting)
            {
                return L.F($"{waiting.Name}: yeniden giriş gerekli");
            }

            if (connected.Sum(s => s.Connection.PendingCount) is > 0 and var count)
            {
                return L.F($"{names}: {count} değişiklik bekliyor");
            }

            return connected.Min(s => s.Connection.State!.SyncedAt) is { } synced
                ? L.F($"{names}: {connected[0].TimeText(synced)} eşitlendi")
                : L.F($"{names}: henüz eşitlenmedi");
        }
    }

    public void Refresh()
    {
        foreach (var service in Services)
        {
            service.Refresh();
        }

        Raise("");
    }

    private void ReadClient(string path)
    {
        try
        {
            _secrets!.SaveClient(OAuthClient.Parse(File.ReadAllText(path)));
            _hasClient = true;
            Problem = null;
        }
        catch (FormatException e)
        {
            Problem = e.Message;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            Problem = L.T("Dosya okunamadı ya da kaydedilemedi. Yeniden dene.");
        }

        Raise("");
    }

    private void AskRemoveCalendar(AccountViewModel service, SyncState calendar) => _prompts.Ask(
        L.F($"“{calendar.ResourceName}” kaldırılsın mı?"),
        L.T("Etkinlikleri bu uygulamadan kalkar, Google'da olduğu gibi durur. Takvimi yeniden açınca geri gelirler."),
        L.T("Vazgeç"),
        (L.T("Kaldır"), () => _ = service.Connection.RemoveCalendarAsync(calendar.Resource)));

    private void AskDisconnect(AccountViewModel service) => _prompts.Ask(
        L.F($"{service.Name} bağlantısı kesilsin mi?"),
        L.T("Eşitleme durur. Kayıtların hem burada hem Google'da kalır; yeniden bağlanınca kaldığı yerden sürer."),
        L.T("Vazgeç"),
        (L.T("Bağlantıyı kes"), () => _ = service.Connection.DisconnectAsync(
            revokeAtGoogle: Services.All(s => s == service || !s.Connection.HasGrant))));
}
