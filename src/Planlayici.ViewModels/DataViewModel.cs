using System.Globalization;
using System.Windows.Input;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Dosya seçme pencereleri; vazgeçilirse null.</summary>
public interface IFilePicker
{
    Task<string?> OpenAsync(string title, string kind, IReadOnlyList<string> extensions, string? folder = null);

    Task<string?> SaveAsync(string title, string name, string kind, string extension);
}

/// <summary>Ayarlar sayfasının ortak bölümü: dil, yedek, takvim dosyası ve sürüm.</summary>
public sealed class DataViewModel : ObservableObject
{
    private const long LargestFile = 20 * 1024 * 1024;

    private readonly PlannerData _data;
    private readonly CalendarStore _events;
    private readonly Backups _backups;
    private readonly Preferences _preferences;
    private readonly PromptHost _prompts;
    private readonly IFilePicker _files;
    private readonly TimeProvider _clock;
    private readonly UpdateCheck _updates;
    private readonly Action<Func<bool>> _restart;
    private string? _notice;
    private bool _isChecking;
    private bool _hasUpdate;

    /// <param name="restart">
    /// Kaydedilmemiş değişiklik varsa sorar, verilen işi yapar ve uygulamayı yeniden açar. İş false dönerse açık kalır.
    /// </param>
    public DataViewModel(
        PlannerData data, CalendarStore events, Backups backups, Preferences preferences, PromptHost prompts,
        IFilePicker files, TimeProvider clock, UpdateCheck updates, Action<Uri> openBrowser, Action<Func<bool>> restart)
    {
        (_data, _events, _backups, _preferences) = (data, events, backups, preferences);
        (_prompts, _files, _clock, _updates, _restart) = (prompts, files, clock, updates, restart);

        Backup = new RelayCommand(async () => await BackupAsync());
        Restore = new RelayCommand(async () => await RestoreAsync());
        Export = new RelayCommand(async () => await ExportAsync());
        Import = new RelayCommand(async () => await ImportAsync());
        CheckForUpdates = new RelayCommand(async () => await CheckAsync());
        OpenDownloads = new RelayCommand(() => openBrowser(ProjectPages.Download));
        OpenSource = new RelayCommand(() => openBrowser(ProjectPages.Source));
    }

    public static IReadOnlyList<Choice<string>> Languages { get; } = [new(L.Turkish, "Türkçe"), new(L.English, "English")];

    public ICommand Backup { get; }

    public ICommand Restore { get; }

    public ICommand Export { get; }

    public ICommand Import { get; }

    public ICommand CheckForUpdates { get; }

    public ICommand OpenDownloads { get; }

    public ICommand OpenSource { get; }

    public string VersionText => L.F($"Sürüm {_updates.Current}");

    public string BackupText => L.F($"Her gün kendiliğinden yedek alınır, son {Backups.Kept} gün saklanır.");

    public string Language
    {
        get => _preferences.Current.Language ?? (L.IsEnglish ? L.English : L.Turkish);
        set
        {
            if (value is null || value == Language)
            {
                return;
            }

            Notice = _preferences.Update(s => s with { Language = value })
                ? null
                : L.T("Ayar kaydedilemedi. Uygulama yeniden açılınca önceki ayar gelir.");
            Raise();
            if (Notice is null)
            {
                _prompts.Ask(
                    L.T("Dil değişti"),
                    L.T("Yeni dil uygulama yeniden açılınca görünür."),
                    L.T("Sonra"),
                    (L.T("Şimdi yeniden aç"), () => _restart(() => true)));
            }
        }
    }

    public string? Notice
    {
        get => _notice;
        private set => Set(ref _notice, value);
    }

    public bool HasUpdate
    {
        get => _hasUpdate;
        private set => Set(ref _hasUpdate, value);
    }

    private async Task BackupAsync()
    {
        var name = $"planlayici-{_clock.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.db";
        if (await _files.SaveAsync(L.T("Yedeği kaydet"), name, L.T("Planlayıcı yedeği"), "db") is { } path)
        {
            Try(() =>
            {
                _data.SaveCopy(path);
                Notice = L.F($"Yedek kaydedildi: {Path.GetFileName(path)}");
            });
        }
    }

    private async Task RestoreAsync()
    {
        if (await _files.OpenAsync(L.T("Geri yüklenecek yedeği seç"), L.T("Planlayıcı yedeği"), ["db"], _backups.Folder) is { } path)
        {
            _prompts.Ask(
                L.T("Yedek geri yüklensin mi?"),
                L.T("Şu anki kayıtların yerine yedektekiler gelir. Şu anki dosya silinmez, yedek klasöründe kalır. Uygulama yeniden açılır."),
                L.T("Vazgeç"),
                (L.T("Geri yükle"), () => _restart(() => Try(() => _backups.PrepareRestore(path)))));
        }
    }

    private async Task ExportAsync()
    {
        if (await _files.SaveAsync(L.T("Takvimi dışa aktar"), "planlayici.ics", L.T("Takvim dosyası"), "ics") is { } path)
        {
            Try(() =>
            {
                File.WriteAllText(path, _events.Export());
                Notice = L.F($"Takvim dışa aktarıldı: {Path.GetFileName(path)}");
            });
        }
    }

    private async Task ImportAsync()
    {
        if (await _files.OpenAsync(L.T("Takvim dosyası seç"), L.T("Takvim dosyası"), ["ics"]) is not { } path)
        {
            return;
        }

        Try(() =>
        {
            if (new FileInfo(path).Length > LargestFile)
            {
                throw new FormatException(L.T("Dosya çok büyük. En çok 20 MB okunabilir."));
            }

            var found = CalendarFile.Read(File.ReadAllText(path), _clock.LocalTimeZone);
            var skipped = found.Unreadable == 0 ? "" : " " + L.F($"{found.Unreadable} kayıt okunamadı ve atlanacak.");
            if (found.Events.Count == 0)
            {
                Notice = L.T("Dosyada eklenecek etkinlik bulunamadı.") + skipped;
                return;
            }

            _prompts.Ask(
                L.F($"{found.Events.Count} etkinlik eklensin mi?"),
                L.T("Geri al ile tek adımda çıkarabilirsin. Google Takvim bağlıysa oraya da gönderilir.") + skipped,
                L.T("Vazgeç"),
                (L.T("Ekle"), () => Try(() =>
                {
                    _events.Import(found.Events);
                    Notice = L.F($"{found.Events.Count} etkinlik takvime eklendi.");
                })));
        });
    }

    private async Task CheckAsync()
    {
        if (_isChecking)
        {
            return;
        }

        _isChecking = true;
        Notice = L.T("Denetleniyor…");
        try
        {
            var found = await _updates.FindNewerAsync();
            HasUpdate = found is not null;
            Notice = found is null ? L.T("En yeni sürümü kullanıyorsun.") : L.F($"Yeni sürüm var: {found}");
        }
        catch (HttpRequestException)
        {
            Notice = L.T("Denetlenemedi. İnternet bağlantını kontrol edip yeniden dene.");
        }
        finally
        {
            _isChecking = false;
        }
    }

    private bool Try(Action action)
    {
        try
        {
            Notice = null;
            action();
            return true;
        }
        catch (Exception e) when (e is PlannerDataException or FormatException)
        {
            Notice = e.Message;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Notice = L.T("Dosya okunamadı ya da kaydedilemedi. Yeniden dene.");
        }

        return false;
    }
}
