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

/// <summary>Kısayol listesinin bir satırı.</summary>
public sealed record Shortcut(string Keys, string Text);

/// <summary>Kurulu uygulamanın kendini yenilemesi; yalnız Windows'ta ve kurulumla gelen kopyada vardır.</summary>
/// <param name="Install">
/// Denetlenmiş kurulum dosyasını çalıştırır ve uygulamayı kapatır; kaydedilmemiş değişiklik varsa önce sorar.
/// Başlatılamazsa false.
/// </param>
public sealed record SelfUpdate(UpdateDownload Download, Func<string, bool> Install);

/// <summary>Ayarlar sayfasının ortak bölümü: renk adları, dil, yedek, takvim dosyası, kısayollar ve sürüm.</summary>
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
    private readonly SelfUpdate? _selfUpdate;
    private readonly ErrorLog? _log;
    private Version? _found;
    private DateTimeOffset? _checkedAt;
    private double? _progress;

    /// <param name="restart">
    /// Kaydedilmemiş değişiklik varsa sorar, verilen işi yapar ve uygulamayı yeniden açar. İş false dönerse açık kalır.
    /// </param>
    public DataViewModel(
        PlannerData data, CalendarStore events, Backups backups, Preferences preferences, PromptHost prompts,
        IFilePicker files, TimeProvider clock, UpdateCheck updates, Action<Uri> openBrowser, Action<Func<bool>> restart,
        SelfUpdate? selfUpdate = null, ErrorLog? log = null, Action<string>? openFile = null)
    {
        (_selfUpdate, _log) = (selfUpdate, log);
        (_data, _events, _backups, _preferences) = (data, events, backups, preferences);
        (_prompts, _files, _clock, _updates, _restart) = (prompts, files, clock, updates, restart);

        Backup = new RelayCommand(async () => await BackupAsync());
        Restore = new RelayCommand(async () => await RestoreAsync());
        Export = new RelayCommand(async () => await ExportAsync());
        Import = new RelayCommand(async () => await ImportAsync());
        CheckForUpdates = new RelayCommand(async () => await CheckAsync());
        Update = new RelayCommand(async () =>
        {
            if (_selfUpdate is null)
            {
                openBrowser(ProjectPages.Download);
            }
            else
            {
                await UpdateAsync(_selfUpdate);
            }
        });
        OpenLog = new RelayCommand(() =>
        {
            if (_log is { HasEntries: true } entries)
            {
                openFile?.Invoke(entries.FilePath);
            }
        });
        ColorNames = EventColors.All.Select(c => new ColorNameRow(c, preferences)).ToList();
        OpenSource = new RelayCommand(() => openBrowser(ProjectPages.Source));
    }

    public static IReadOnlyList<Choice<string>> Languages { get; } = [new(L.Turkish, "Türkçe"), new(L.English, "English")];

    public ICommand Backup { get; }

    public ICommand Restore { get; }

    public ICommand Export { get; }

    public ICommand Import { get; }

    public ICommand CheckForUpdates { get; }

    /// <summary>Kurulu uygulamada indirip kurar, diğerlerinde indirme sayfasını açar.</summary>
    public ICommand Update { get; }

    public ICommand OpenLog { get; }

    public IReadOnlyList<ColorNameRow> ColorNames { get; }

    public static IReadOnlyList<Shortcut> Shortcuts { get; } = ListShortcuts(OperatingSystem.IsMacOS());

    /// <summary>Hata olmadıkça düğme görünmez.</summary>
    public bool HasLog => _log is { HasEntries: true };

    /// <summary>Günde bir kez, yalnız kullanıcı açtıysa.</summary>
    public bool ChecksForUpdates
    {
        get => _preferences.Current.ChecksForUpdates;
        set
        {
            _preferences.Update(s => s with { ChecksForUpdates = value });
            Raise();
            CheckDaily();
        }
    }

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

    public bool HasUpdate => _found is not null;

    /// <summary>Menünün altındaki satır.</summary>
    public string? UpdateTitle => _found is null ? null : L.F($"Yeni sürüm: {_found}");

    public bool IsUpdating => _progress is not null;

    public string UpdateText => _progress is { } part ? L.F($"İndiriliyor, %{(int)(part * 100)}")
        : _selfUpdate is null ? L.T("İndirme sayfasını aç")
        : L.T("Güncelle");

    public string? UpdateHint => HasUpdate && _selfUpdate is not null
        ? L.T("Yeni sürüm indirilir, denetlenir ve kurulur. Uygulama kapanıp kendiliğinden yeniden açılır; kayıtların ve ayarların kalır.")
        : null;

    /// <summary>Dakikada bir çağrılır; son denetimden bir gün geçmediyse bir şey yapmaz.</summary>
    public void CheckDaily()
    {
        Raise(nameof(HasLog));
        var now = _clock.GetUtcNow();
        if (ChecksForUpdates && !_isChecking && !HasUpdate && (_checkedAt is not { } last || now - last >= TimeSpan.FromDays(1)))
        {
            _checkedAt = now;
            _ = CheckAsync(isQuiet: true);
        }
    }

    private static IReadOnlyList<Shortcut> ListShortcuts(bool isMac)
    {
        string Key(string key) => isMac ? $"⌘{key}" : $"Ctrl + {key}";
        return
        [
            new(Key("K"), L.T("Hızlı ekle")),
            new(Key("N"), L.T("Yeni etkinlik ya da görev")),
            new(Key("F"), L.T("Ara")),
            new(Key("T"), L.T("Bugüne dön")),
            new(isMac ? "⌘← / ⌘→" : "Alt + ← / →", L.T("Önceki ve sonraki tarih")),
            new(isMac ? "⌘1 / ⌘2 / ⌘3" : "Ctrl + 1 / 2 / 3", L.T("Gün, hafta, ay")),
            new(isMac ? "⌫" : "Delete", L.T("Seçili etkinliği sil")),
            new(Key("Z"), L.T("Geri al")),
        ];
    }

    private void RaiseUpdate()
    {
        Raise(nameof(HasUpdate));
        Raise(nameof(UpdateTitle));
        Raise(nameof(IsUpdating));
        Raise(nameof(UpdateText));
        Raise(nameof(UpdateHint));
    }

    private void ShowProgress(double? part)
    {
        _progress = part;
        RaiseUpdate();
    }

    private async Task UpdateAsync(SelfUpdate self)
    {
        if (IsUpdating || _found is not { } version)
        {
            return;
        }

        Notice = null;
        ShowProgress(0);
        try
        {
            var shown = 0;
            var path = await self.Download.FetchAsync(
                version,
                new Progress<double>(part =>
                {
                    if (IsUpdating && (int)(part * 100) is var percent && percent != shown)
                    {
                        shown = percent;
                        ShowProgress(part);
                    }
                }),
                CancellationToken.None);
            if (!self.Install(path))
            {
                Notice = L.T("Kurulum başlatılamadı. Yeniden dene ya da indirme sayfasından kur.");
            }
        }
        catch (HttpRequestException)
        {
            Notice = L.T("Yeni sürüm indirilemedi. İnternet bağlantını kontrol edip yeniden dene.");
        }
        catch (InvalidDataException)
        {
            Notice = L.T("İnen dosya yayımlanan dosyayla aynı değil; kurulmadı ve silindi. Yeniden dene.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Notice = L.T("Yeni sürüm diske yazılamadı. Boş yer açıp yeniden dene.");
        }
        finally
        {
            ShowProgress(null);
        }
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

    /// <param name="isQuiet">Kendiliğinden denetim: yeni sürüm yoksa ya da internet kesikse hiçbir şey yazmaz.</param>
    private async Task CheckAsync(bool isQuiet = false)
    {
        if (_isChecking)
        {
            return;
        }

        _isChecking = true;
        if (!isQuiet)
        {
            Notice = L.T("Denetleniyor…");
        }

        try
        {
            _found = await _updates.FindNewerAsync();
            RaiseUpdate();
            if (!isQuiet)
            {
                Notice = _found is null ? L.T("En yeni sürümü kullanıyorsun.") : L.F($"Yeni sürüm var: {_found}");
            }
        }
        catch (HttpRequestException) when (isQuiet)
        {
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
