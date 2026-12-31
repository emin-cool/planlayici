using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using Microsoft.Data.Sqlite;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Mac;

/// <summary>Tek sürecin tamamı: veri, pencere, menü çubuğu simgesi, eşitleme ve hatırlatmalar.</summary>
internal sealed class AppShell : IDisposable
{
    private readonly TimeProvider _clock = TimeProvider.System;
    private readonly IClassicDesktopStyleApplicationLifetime _desktop;
    private readonly SqliteConnection _connection;
    private readonly PlannerData _data;
    private readonly Preferences _preferences;
    private readonly ReminderCards _reminders;
    private readonly DataViewModel _dataSection;
    private readonly FilePicker _files;
    private readonly MainViewModel _main;
    private readonly MainWindow _window;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly SyncSchedule _schedule;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(20) };
    private readonly TrayIcon _tray;

    /// <exception cref="PlannerDataException">Veri dosyası açılamıyor.</exception>
    public AppShell(
        Application application, IClassicDesktopStyleApplicationLifetime desktop, PlannerProfile profile, string dataFile, SettingsStore settings, ErrorLog log)
    {
        _desktop = desktop;
        _files = new FilePicker(() => _window!);
        var backups = new Backups(dataFile);
        backups.ApplyRestore(_clock.GetUtcNow());
        _connection = PlannerDatabase.Open(dataFile, out var previousVersion);
        _data = new PlannerData(_connection, _clock);
        if (profile.IsDemo)
        {
            profile.SeedTo(_data, _clock.LocalTimeZone, previousVersion);
        }
        else
        {
            backups.TakeDaily(_connection, DateOnly.FromDateTime(_clock.GetLocalNow().DateTime));
        }

        var events = new CalendarStore(_data, _clock);
        var tasks = new TaskStore(_data);
        _preferences = new Preferences(settings);
        _reminders = new ReminderCards(new Reminders(_data, _clock), _clock, () => _preferences.Current.HidesDetails, OpenReminded);
        _reminders.Cards.CollectionChanged += (_, e) =>
        {
            foreach (var card in e.NewItems?.OfType<ReminderCard>() ?? [])
            {
                Notify(card.Title, card.When + (card.Place is null ? "" : $"\n{card.Place}"));
            }
        };
        var calendars = new CalendarListViewModel(events, _preferences);
        _data.Changed += calendars.Refresh;
        var prompts = new PromptHost();
        var accounts = CreateAccounts(prompts, profile.IsDemo, Path.Combine(Path.GetDirectoryName(dataFile)!, "google"));
        _dataSection = new DataViewModel(
            _data, events, backups, _preferences, prompts, _files, _clock,
            new UpdateCheck(_http, typeof(AppShell).Assembly.GetName().Version!), OpenBrowser, Restart, log: log, openFile: OpenFile);
        _main = new MainViewModel(
            new CalendarViewModel(events, _clock, prompts),
            new TasksViewModel(tasks, events, _clock, prompts),
            prompts,
            accounts,
            new MacSettingsViewModel(_preferences, new ThemePicker(settings), _dataSection),
            profile.IsDemo,
            _clock,
            new SummaryViewModel(events, tasks, _clock),
            calendars,
            _dataSection);
        _window = new MainWindow(_main) { Reminders = _reminders };
        _schedule = new SyncSchedule(_data, accounts.Services.Select(s => s.Connection).ToList());
        _tray = CreateTray(application, accounts);
        _preferences.Changed += ApplyPreferences;
        ApplyPreferences();
        _timer.Tick += (_, _) => OnMinute();

        // ⌘Q ve oturum kapatma: kaydedilmemiş değişiklik varsa önce sorulur.
        desktop.ShutdownRequested += (_, e) =>
        {
            if (!_window.IsExiting && !_main.CanLeave(Exit))
            {
                e.Cancel = true;
                ShowWindow();
            }
            else
            {
                _window.IsExiting = true;
            }
        };

        // Pencere kapalıyken Dock simgesine tıklamak onu geri getirir.
        if (application.TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
        {
            activatable.Activated += (_, e) =>
            {
                if (e.Kind == ActivationKind.Reopen)
                {
                    ShowWindow();
                }
            };
        }
    }

    /// <summary>Kapanınca aynı seçeneklerle yeniden açılsın.</summary>
    public bool WantsRestart { get; private set; }

    internal MainWindow Window => _window;

    internal MainViewModel Main => _main;

    public void Start()
    {
        ShowWindow();
        _main.Welcome(_preferences, null);
        _timer.Start();
        OnMinute();
    }

    public void Dispose()
    {
        _timer.Stop();
        _schedule.Dispose();
        _tray.Dispose();
        _connection.Dispose();
        _http.Dispose();
    }

    private AccountsViewModel CreateAccounts(PromptHost prompts, bool isDemo, string folder)
    {
        // Geliştirirken Windows'ta açılan kopyada güvenli saklama yok; Google bölümü demo gibi kapalıdır.
        if (isDemo || !OperatingSystem.IsMacOS())
        {
            return new AccountsViewModel(prompts);
        }

        var secrets = new SecretStore(folder, new KeychainSecretProtector());
        GoogleConnection Connect(string service) => new(service, _data, secrets, _http, OpenBrowser, _clock);
        var accounts = new AccountsViewModel(
            prompts, secrets, Connect(SyncServices.Calendar), Connect(SyncServices.Tasks), _clock, PickClientFile, OpenBrowser);
        _data.Changed += accounts.Refresh;
        return accounts;
    }

    private TrayIcon CreateTray(Application application, AccountsViewModel accounts)
    {
        var open = new NativeMenuItem(L.T("Aç"));
        open.Click += (_, _) => ShowWindow();
        var add = new NativeMenuItem(L.T("Hızlı ekle"));
        add.Click += (_, _) =>
        {
            ShowWindow();
            _main.QuickAdd.Open.Execute(null);
        };
        var sync = new NativeMenuItem(L.T("Eşitle"));
        sync.Click += (_, _) => _schedule.SyncNow();
        void ShowSync() => sync.IsVisible = accounts.Services.Any(s => s.CanSync);
        accounts.PropertyChanged += (_, _) => ShowSync();
        ShowSync();
        var exit = new NativeMenuItem(L.T("Çıkış"));
        exit.Click += (_, _) => Exit();

        using var image = AssetLoader.Open(new Uri("avares://Planlayici/Simge.png"));
        var tray = new TrayIcon
        {
            Icon = new WindowIcon(image),
            ToolTipText = _main.WindowTitle,
            Menu = new NativeMenu { Items = { open, add, sync, new NativeMenuItemSeparator(), exit } },
        };
        TrayIcon.SetIcons(application, [tray]);
        return tray;
    }

    /// <summary>Yalnız uygulamanın kendi kurduğu https adresleri açılır.</summary>
    private static void OpenBrowser(Uri page) =>
        Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true })?.Dispose();

    private Task<string?> PickClientFile() =>
        _files.OpenAsync(L.T("Google istemci dosyasını seç"), L.T("JSON dosyası"), ["json"]);

    private void ShowWindow()
    {
        _window.Show();
        if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        _window.Activate();
    }

    /// <summary>Kaydedilmemiş değişiklik varsa önce pencerede sorar.</summary>
    private void Exit()
    {
        if (!_main.CanLeave(Exit))
        {
            ShowWindow();
            return;
        }

        _window.IsExiting = true;
        _desktop.Shutdown();
    }

    private void Restart(Func<bool> before)
    {
        if (!_main.CanLeave(() => Restart(before)))
        {
            ShowWindow();
        }
        else if (before())
        {
            WantsRestart = true;
            Exit();
        }
    }

    private void ApplyPreferences()
    {
        var settings = _preferences.Current;
        _main.Calendar.HidesDetails = _main.Tasks.HidesDetails = _main.Summary!.HidesDetails = settings.HidesDetails;
        _main.Calendar.HiddenCalendars = _main.Summary.HiddenCalendars = settings.HiddenCalendars;
    }

    private void OpenReminded(CalendarEvent item)
    {
        ShowWindow();
        _main.IsCalendar = true;
        _main.Calendar.Reveal(item);
    }

    /// <summary>Uygulamanın kendi yazdığı hata kaydı; varsayılan metin düzenleyicide açılır.</summary>
    private static void OpenFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Açacak program yoksa dosya yerinde durur.
        }
    }

    private void OnMinute()
    {
        _main.RefreshToday();
        _dataSection.CheckDaily();
        try
        {
            _reminders.Tick(canShow: true);
        }
        catch (PlannerDataException)
        {
            // Dosya o an kullanılamıyor; sıradaki denetim yeniden bakar.
        }
    }

    /// <summary>Metinler betiğe değişken olarak geçer; başlıktaki tırnaklar komut olamaz.</summary>
    private static void Notify(string title, string text)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var start = new ProcessStartInfo("/usr/bin/osascript") { UseShellExecute = false };
        foreach (var argument in new[]
        {
            "-e", "on run argv",
            "-e", "display notification (item 2 of argv) with title (item 1 of argv) sound name \"default\"",
            "-e", "end run",
            "--", title, text,
        })
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            Process.Start(start)?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Bildirim gösterilemese de uygulama çalışmaya devam eder.
        }
    }
}
