using System.IO;
using System.Security.Cryptography;
using System.Windows.Input;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Hesaplar sayfasındaki tek hizmet: Google Takvim ya da Google Tasks.</summary>
public sealed class AccountViewModel : ObservableObject
{
    private readonly GoogleConnection _connection;
    private readonly TimeProvider _clock;
    private GoogleResource? _selected;
    private bool _uploadsExisting;

    /// <param name="disconnect">Soruyu sorar ve bağlantıyı keser.</param>
    public AccountViewModel(
        string name, string resourceLabel, GoogleConnection connection, TimeProvider clock, Action<AccountViewModel> disconnect)
    {
        (Name, ResourceLabel, _connection, _clock) = (name, resourceLabel, connection, clock);
        Connect = new RelayCommand(() => _ = _connection.ConnectAsync());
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

    public string ConnectText => _connection.NeedsSignIn ? "Yeniden giriş yap" : "Bağlan";

    public bool IsSigningIn => _connection.Status == ConnectionStatus.SigningIn;

    public bool IsChoosing => _connection.Status == ConnectionStatus.ChoosingResource && !_connection.NeedsSignIn;

    public bool CanSync => _connection.Status == ConnectionStatus.Connected && !_connection.NeedsSignIn;

    public bool CanDisconnect => _connection.HasGrant && !IsSigningIn;

    public string? Problem => _connection.Problem;

    public string StatusText => _connection.Status switch
    {
        ConnectionStatus.Disconnected => "Bağlı değil",
        ConnectionStatus.SigningIn => "Tarayıcıda giriş bekleniyor…",
        ConnectionStatus.Syncing => "Eşitleniyor…",
        ConnectionStatus.ChoosingResource => "İzin verildi, seçim bekliyor",
        _ when _connection.NeedsSignIn => "Yeniden giriş gerekli",
        _ => $"Bağlı: {_connection.State!.ResourceName}",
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

            var synced = state.SyncedAt is { } moment ? $"Son eşitleme {TimeText(moment)}" : "Henüz eşitlenmedi";
            return _connection.PendingCount is > 0 and var count ? $"{synced} · {count} değişiklik bekliyor" : synced;
        }
    }

    public IReadOnlyList<string> Notes => _connection.Notes.Take(5)
        .Select(n => $"{TimeText(n.HappenedAt)}  {n.Text}").ToList();

    public bool HasNotes => Notes.Count > 0;

    public string TimeText(DateTimeOffset moment)
    {
        var local = TimeZoneInfo.ConvertTime(moment, _clock.LocalTimeZone);
        var isToday = local.Date == _clock.GetLocalNow().Date;
        return local.ToString(isToday ? "HH:mm" : "d MMM HH:mm", WeekRange.Turkish);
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
        : this(prompts, null, null, null, TimeProvider.System, () => null, _ => { })
    {
    }

    public AccountsViewModel(
        PromptHost prompts, SecretStore? secrets, GoogleConnection? calendar, GoogleConnection? tasks,
        TimeProvider clock, Func<string?> pickClient, Action<Uri> openBrowser)
    {
        _prompts = prompts;
        _secrets = secrets;
        Services = calendar is null || tasks is null
            ? []
            :
            [
                new AccountViewModel("Google Takvim", "Eşitlenecek takvim", calendar, clock, AskDisconnect),
                new AccountViewModel("Google Tasks", "Eşitlenecek liste", tasks, clock, AskDisconnect),
            ];
        _hasClient = secrets?.LoadClient() is not null;
        ChooseClient = new RelayCommand(() =>
        {
            if (pickClient() is { } path)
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
            return connected.Count == 0 ? "Google bağlı değil"
                : connected.Find(s => s.Connection.NeedsSignIn) is { } waiting ? $"{waiting.Name}: giriş gerekli"
                : string.Join(", ", connected.Select(s => s.Name)) + " bağlı";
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

            var names = string.Join(" ve ", connected.Select(s => s.Name));
            if (connected.Find(s => s.Connection.NeedsSignIn) is { } waiting)
            {
                return $"{waiting.Name}: yeniden giriş gerekli";
            }

            if (connected.Sum(s => s.Connection.PendingCount) is > 0 and var count)
            {
                return $"{names}: {count} değişiklik bekliyor";
            }

            return connected.Min(s => s.Connection.State!.SyncedAt) is { } synced
                ? $"{names}: {connected[0].TimeText(synced)} eşitlendi"
                : $"{names}: henüz eşitlenmedi";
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
            Problem = "Dosya okunamadı ya da kaydedilemedi. Yeniden dene.";
        }

        Raise("");
    }

    private void AskDisconnect(AccountViewModel service) => _prompts.Ask(
        $"{service.Name} bağlantısı kesilsin mi?",
        "Eşitleme durur. Kayıtların hem burada hem Google'da kalır; yeniden bağlanınca kaldığı yerden sürer.",
        "Vazgeç",
        ("Bağlantıyı kes", () => _ = service.Connection.DisconnectAsync(
            revokeAtGoogle: Services.All(s => s == service || !s.Connection.HasGrant))));
}
