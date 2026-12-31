using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Data.Sqlite;
using Microsoft.Win32;
using Planlayici.Core;
using Screen = System.Windows.Forms.Screen;

namespace Planlayici.App;

/// <summary>
/// Tek sürecin tamamı: ortak veri, uygulama penceresi, masaüstü paneli, tepsi simgesi, kısayol ve hatırlatmalar.
/// </summary>
internal sealed class AppShell : IDisposable
{
    /// <summary>Uygulama penceresini açmadan panel ve tepsiyle başlar.</summary>
    public const string TrayArgument = "--tepside";

    /// <summary>Çalışan uygulamayı kapatır; kaldırma ve sınama betikleri kullanır.</summary>
    public const string ExitArgument = "--kapat";

    /// <summary>Masaüstü katmanını atlar ve normal pencere yedeğini dener.</summary>
    public const string NormalWindowArgument = "--normal-pencere";

    private const int DesktopAttempts = 20;

    private readonly TimeProvider _clock = TimeProvider.System;
    private readonly bool _forceNormalWindow;
    private readonly bool _isDemo;
    private readonly SqliteConnection _connection;
    private readonly PlannerData _data;
    private readonly CalendarStore _events;
    private readonly TaskStore _tasks;
    private readonly Preferences _preferences;
    private readonly ReminderWindow _reminders;
    private readonly DataViewModel _dataSection;
    private readonly CalendarListViewModel _calendars;
    private readonly MainViewModel _main;
    private readonly SettingsViewModel _settings;
    private readonly MainWindow _window;
    private readonly DesktopViewModel _desktop;
    private readonly TrayIcon _tray;
    private readonly HwndSource _messages;
    private readonly GlobalHotkey _hotkey;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>Kurulum dosyası büyüktür; yavaş bağlantıda da inebilsin.</summary>
    private readonly HttpClient _downloads = new() { Timeout = TimeSpan.FromMinutes(30) };
    private readonly SyncSchedule _schedule;
    private readonly int _taskbarCreated;
    private readonly DispatcherTimer _minuteTimer = new() { Interval = TimeSpan.FromSeconds(20) };
    private readonly DispatcherTimer _desktopTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly FilePicker _files;
    private DesktopWindow? _panel;
    private DesktopViewModel? _preview;
    private int _attemptsLeft;

    /// <exception cref="PlannerDataException">Veri dosyası açılamıyor.</exception>
    public AppShell(IReadOnlyList<string> arguments, string dataFile, PlannerProfile profile, SettingsStore settings, ErrorLog log)
    {
        _isDemo = profile.IsDemo;
        _forceNormalWindow = Has(arguments, NormalWindowArgument);
        _files = new FilePicker(() => _window!);
        var backups = new Backups(dataFile);
        backups.ApplyRestore(_clock.GetUtcNow());
        _connection = PlannerDatabase.Open(dataFile, out var previousVersion);
        _data = new PlannerData(_connection, _clock);
        if (_isDemo)
        {
            profile.SeedTo(_data, _clock.LocalTimeZone, previousVersion);
        }
        else
        {
            backups.TakeDaily(_connection, DateOnly.FromDateTime(_clock.GetLocalNow().DateTime));
        }

        _events = new CalendarStore(_data, _clock);
        _tasks = new TaskStore(_data);
        _preferences = new Preferences(settings);
        _reminders = new ReminderWindow(new ReminderCards(
            new Reminders(_data, _clock), _clock, () => _preferences.Current.HidesDetails, OpenReminded));
        _calendars = new CalendarListViewModel(_events, _preferences);
        _data.Changed += _calendars.Refresh;
        var themes = new ThemePicker(settings);

        _desktop = CreateDesktop(themes);
        _desktop.SettingsRequested += () =>
        {
            _main!.IsSettings = true;
            ShowWindow();
        };
        _desktop.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DesktopViewModel.IsLocked))
            {
                ShowTrayState();
            }
        };

        // Üst düzey ama görünmez pencere: kısayol ve Explorer'ın yayın iletisi buraya gelir.
        _messages = new HwndSource(new HwndSourceParameters("PlanlayiciKomut")
        {
            WindowStyle = unchecked((int)0x80000000),
            ExtendedWindowStyle = NativeMethods.ToolWindowStyle | NativeMethods.NoActivateStyle,
            Width = 0,
            Height = 0,
        });
        _taskbarCreated = NativeMethods.RegisterWindowMessage("TaskbarCreated");
        _messages.AddHook(OnMessage);
        _hotkey = new GlobalHotkey(_messages, ToggleEditing);

        var prompts = new PromptHost();
        var accounts = _isDemo
            ? new AccountsViewModel(prompts)
            : CreateAccounts(prompts, Path.Combine(Path.GetDirectoryName(dataFile)!, "google"));
        accounts.PropertyChanged += (_, _) => ShowSyncState();
        var version = typeof(AppShell).Assembly.GetName().Version!;
        _dataSection = new DataViewModel(
            _data, _events, backups, _preferences, prompts, _files, _clock,
            new UpdateCheck(_http, version), OpenBrowser, Restart,
            CanUpdateItself ? new SelfUpdate(new UpdateDownload(_downloads, Path.Combine(Path.GetDirectoryName(dataFile)!, "guncelleme")), Install) : null,
            log, OpenFile);
        _settings = new SettingsViewModel(
            _preferences,
            themes,
            _isDemo ? null : new RunKeyStartup(Environment.ProcessPath!),
            () => _preview = CreateDesktop(themes),
            TryUseHotkey,
            PickImage,
            ListMonitors(),
            _dataSection);
        _main = new MainViewModel(
            new CalendarViewModel(_events, _clock, prompts),
            new TasksViewModel(_tasks, _events, _clock, prompts),
            prompts,
            accounts,
            _settings,
            _isDemo,
            _clock,
            new SummaryViewModel(_events, _tasks, _clock),
            _calendars,
            _dataSection);
        _window = new MainWindow(_main);
        _window.HiddenToTray += ShowTrayHint;
        _schedule = new SyncSchedule(_data, accounts.Services.Select(s => s.Connection).ToList());
        _tray = new TrayIcon(_main.WindowTitle, ShowWindow, ToggleEditing, _schedule.SyncNow, Exit);
        ShowSyncState();

        _preferences.Changed += ApplyPreferences;
        ApplyPreferences();
        UseSavedHotkey();

        _minuteTimer.Tick += (_, _) => OnMinute();
        _minuteTimer.Start();
        _desktopTimer.Tick += (_, _) => RetryDesktop();
        SystemEvents.PowerModeChanged += OnPowerChanged;
        OnMinute();

        if (!Has(arguments, TrayArgument))
        {
            ShowWindow();
            _main.Welcome(_preferences, L.F($"Masaüstündeki paneli {_preferences.Current.Hotkey} ile düzenlersin; istemezsen Ayarlar'dan kapat."));
        }
    }

    /// <summary>Kapanınca aynı seçeneklerle yeniden açılsın.</summary>
    public bool WantsRestart { get; private set; }

    public static bool Has(IEnumerable<string> arguments, string name) =>
        arguments.Contains(name, StringComparer.OrdinalIgnoreCase);

    public void Receive(InstanceCommand command)
    {
        if (command == InstanceCommand.Exit)
        {
            Exit();
        }
        else
        {
            ShowWindow();
        }
    }

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= OnPowerChanged;
        _minuteTimer.Stop();
        _desktopTimer.Stop();
        _schedule.Dispose();
        _hotkey.Dispose();
        _tray.Dispose();
        _messages.Dispose();
        _connection.Dispose();
        _http.Dispose();
        _downloads.Dispose();
    }

    private AccountsViewModel CreateAccounts(PromptHost prompts, string folder)
    {
        var secrets = new SecretStore(folder, new WindowsSecretProtector());
        GoogleConnection Connect(string service) => new(service, _data, secrets, _http, OpenBrowser, _clock);
        var accounts = new AccountsViewModel(
            prompts, secrets, Connect(SyncServices.Calendar), Connect(SyncServices.Tasks), _clock, PickClientFile, OpenBrowser);

        // Bekleyen değişiklik sayısı her yerel kayıtla değişir.
        _data.Changed += accounts.Refresh;
        return accounts;
    }

    /// <summary>Yalnız uygulamanın kendi kurduğu https adresleri açılır.</summary>
    private static void OpenBrowser(Uri page) =>
        Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true })?.Dispose();

    private Task<string?> PickClientFile() =>
        _files.OpenAsync(L.T("Google istemci dosyasını seç"), L.T("JSON dosyası"), ["json"]);

    private void ShowSyncState()
    {
        if (_main is not null)
        {
            _desktop.SyncText = _main.Accounts.PanelText;
            ShowTrayState();
        }
    }

    private DesktopViewModel CreateDesktop(ThemePicker themes)
    {
        var prompts = new PromptHost();
        return new DesktopViewModel(
            new CalendarViewModel(_events, _clock, prompts),
            new TasksViewModel(_tasks, _events, _clock, prompts),
            prompts,
            themes,
            _preferences.Current);
    }

    private void ShowWindow()
    {
        _window.Show();
        if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        _window.Activate();
    }

    /// <summary>Kaydedilmemiş değişiklik varsa önce ilgili pencerede sorar.</summary>
    private void Exit()
    {
        if (!_main.CanLeave(Exit))
        {
            ShowWindow();
        }
        else if (_desktop.CanLeave(Exit))
        {
            _window.IsExiting = true;
            Application.Current.Shutdown();
        }
    }

    private void Restart(Func<bool> before)
    {
        if (!_main.CanLeave(() => Restart(before)))
        {
            ShowWindow();
        }
        else if (_desktop.CanLeave(() => Restart(before)) && before())
        {
            WantsRestart = true;
            Exit();
        }
    }

    private void ToggleEditing()
    {
        if (_panel is null)
        {
            ShowWindow(); // Panel ayarlardan kapatılmış; kısayol yine de takvimi açar.
        }
        else
        {
            _desktop.ToggleLock();
        }
    }

    private void ApplyPreferences()
    {
        var settings = _preferences.Current;
        _desktop.Settings = settings;
        _main.Calendar.HidesDetails = _main.Tasks.HidesDetails = _main.Summary!.HidesDetails = settings.HidesDetails;
        _main.Calendar.HiddenCalendars = _main.Summary.HiddenCalendars = settings.HiddenCalendars;

        if (settings.ShowPanel && _panel is null)
        {
            _panel = new DesktopWindow(_desktop, _preferences, _forceNormalWindow);
            _panel.Closed += (_, _) => _panel = null;
            _panel.Show();
            StartDesktopRetries();
        }
        else if (!settings.ShowPanel && _panel is { } panel && _desktop.CanLeave(ApplyPreferences))
        {
            if (_desktop.IsEditing)
            {
                _desktop.ToggleLock();
            }

            panel.Close();
        }
        else
        {
            _panel?.ApplyPlacement();
        }

        ShowTrayState();
    }

    private void ShowTrayState() => _tray?.ShowState(_panel is null ? null : _desktop.IsLocked, _main.Accounts.Services.Any(s => s.CanSync));

    private bool TryUseHotkey(KeyCombination next)
    {
        var used = _hotkey.TryUse(next);
        if (used)
        {
            _desktop.Notice = null;
        }

        return used;
    }

    private void UseSavedHotkey()
    {
        var saved = _preferences.Current.Hotkey;
        var combination = KeyCombination.TryParse(saved) ?? KeyCombination.TryParse(AppearanceSettings.DefaultHotkey)!.Value;
        if (!TryUseHotkey(combination))
        {
            var text = L.F($"{combination} başka bir uygulamada kullanılıyor.");
            _desktop.Notice = L.F($"{text} Kilit simgesine tıkla ya da Ayarlar'dan başka bir kısayol seç.");
            _settings.HotkeyNotice = L.F($"{text} Başka bir kısayol seç.");
        }
    }

    private void OnMinute()
    {
        _main.RefreshToday();
        RefreshDay(_desktop);
        if (_preview is not null)
        {
            RefreshDay(_preview);
        }

        _dataSection.CheckDaily();
        try
        {
            _reminders.Tick();
        }
        catch (PlannerDataException)
        {
            // Dosya o an kullanılamıyor; sıradaki denetim yeniden bakar.
        }
    }

    private void OpenReminded(CalendarEvent item)
    {
        ShowWindow();
        _main.IsCalendar = true;
        _main.Calendar.Reveal(item);
    }

    /// <summary>Yalnız kurulumla gelen kopya; ZIP'ten açılan ya da geliştirirken çalışan kendini değiştirmez.</summary>
    private bool CanUpdateItself => !_isDemo && File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    /// <summary>
    /// Denetlenmiş kurulumu sessizce başlatır ve çıkar; kurulum bitince uygulamayı kendisi yeniden açar.
    /// </summary>
    private bool Install(string installer)
    {
        if (!_main.CanLeave(() => Install(installer)))
        {
            ShowWindow();
            return true;
        }

        if (!_desktop.CanLeave(() => Install(installer)))
        {
            return true;
        }

        try
        {
            var start = new ProcessStartInfo(installer) { UseShellExecute = true };
            foreach (var argument in new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/YENIDENAC=1" })
            {
                start.ArgumentList.Add(argument);
            }

            Process.Start(start)?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            return false;
        }

        Exit();
        return true;
    }

    /// <summary>Uygulamanın kendi yazdığı hata kaydı; Not Defteri gibi varsayılan programda açılır.</summary>
    private static void OpenFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // .txt dosyalarını açan bir program yoksa klasörü gösterilir.
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select," + path } })?.Dispose();
        }
    }

    private static void RefreshDay(DesktopViewModel desktop)
    {
        var before = desktop.Calendar.Today;
        desktop.Calendar.RefreshToday();
        desktop.Tasks.Refresh();
        if (desktop.Calendar.Today != before && desktop.IsLocked)
        {
            desktop.Calendar.GoToToday.Execute(null);
        }
    }

    private void OnPowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            Application.Current.Dispatcher.BeginInvoke(OnMinute);
        }
    }

    private IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == _taskbarCreated)
        {
            // Explorer yeniden başladı; masaüstü birkaç saniye geç gelebilir.
            StartDesktopRetries();
        }

        return IntPtr.Zero;
    }

    private void StartDesktopRetries()
    {
        _attemptsLeft = DesktopAttempts;
        RetryDesktop();
    }

    private void RetryDesktop()
    {
        if (_panel is null || _panel.ConnectToDesktop() || --_attemptsLeft <= 0)
        {
            _desktopTimer.Stop();
        }
        else
        {
            _desktopTimer.Start();
        }
    }

    private void ShowTrayHint()
    {
        if (!_preferences.Current.TrayHintShown)
        {
            _preferences.Update(s => s with { TrayHintShown = true });
            _tray.Notify(
                L.T("Planlayıcı çalışmaya devam ediyor"),
                L.T("Açmak için tepsideki simgeye tıkla. Kapatmak için simgeye sağ tıklayıp Çıkış'ı seç."),
                ShowWindow);
        }
    }

    private string? PickImage()
    {
        var dialog = new OpenFileDialog
        {
            Title = L.T("Panel için görsel seç"),
            Filter = L.T("Görseller|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp|Tüm dosyalar|*.*"),
        };
        return dialog.ShowDialog(_window) == true ? dialog.FileName : null;
    }

    private static IReadOnlyList<Choice<string?>> ListMonitors()
    {
        var others = Screen.AllScreens.Where(s => !s.Primary).ToList();
        return
        [
            new(null, L.T("Ana ekran")),
            .. others.Select((s, i) => new Choice<string?>(s.DeviceName, L.F($"{i + 2}. ekran ({s.Bounds.Width}×{s.Bounds.Height})"))),
        ];
    }
}
