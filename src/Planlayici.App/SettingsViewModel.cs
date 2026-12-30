using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>
/// Ayarlar sayfası. Anahtarlar hemen geçerli olur; panelin zemini önce önizlenir, "Uygula" ile kaydedilir.
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly Preferences _preferences;
    private readonly IStartupEntry? _startup;
    private readonly Func<DesktopViewModel> _createPreview;
    private readonly Func<KeyCombination, bool> _tryHotkey;
    private AppearanceSettings _draft;
    private DesktopViewModel? _preview;
    private bool _isCapturingHotkey;
    private string? _hotkeyNotice;
    private string? _notice;

    /// <param name="startup">Demo profilinde boş: Windows ile yalnız gerçek takvim başlar.</param>
    /// <param name="tryHotkey">Kısayolu sistemden ister; başka uygulamadaysa false.</param>
    /// <param name="pickImage">Dosya seçme penceresi; vazgeçilirse null.</param>
    public SettingsViewModel(
        Preferences preferences,
        ThemePicker themes,
        IStartupEntry? startup,
        Func<DesktopViewModel> createPreview,
        Func<KeyCombination, bool> tryHotkey,
        Func<string?> pickImage,
        IReadOnlyList<Choice<string?>> monitors,
        DataViewModel? data = null)
    {
        _preferences = preferences;
        _startup = startup;
        _createPreview = createPreview;
        _tryHotkey = tryHotkey;
        _draft = preferences.Current;
        Themes = themes;
        Monitors = monitors;
        Data = data;

        Apply = new RelayCommand(() => Save(ApplyDraft));
        CaptureHotkey = new RelayCommand(() =>
        {
            HotkeyNotice = null;
            IsCapturingHotkey = !IsCapturingHotkey;
        });
        ChooseImage = new RelayCommand(() =>
        {
            if (pickImage() is { } path)
            {
                ChangeDraft(d => d with { ImagePath = path, Background = PanelBackground.CustomImage });
            }
        });
        UseDefaultImage = new RelayCommand(() => ChangeDraft(d => d with { ImagePath = null }));
        preferences.Changed += () =>
        {
            RefreshPreview();
            RaiseAll();
        };
    }

    public ThemePicker Themes { get; }

    /// <summary>Dil, yedek ve takvim dosyası.</summary>
    public DataViewModel? Data { get; }

    public ICommand Apply { get; }

    public ICommand CaptureHotkey { get; }

    public ICommand ChooseImage { get; }

    public ICommand UseDefaultImage { get; }

    public bool CanStartWithWindows => _startup is not null;

    public bool StartsWithWindows
    {
        get => _startup is { IsEnabled: true };
        set
        {
            Notice = _startup?.TrySet(value) == false ? L.T("Windows bu ayarın değişmesine izin vermedi.") : null;
            Raise();
        }
    }

    public bool ShowPanel
    {
        get => _preferences.Current.ShowPanel;
        set => Save(s => s with { ShowPanel = value });
    }

    public bool TicksWhenLocked
    {
        get => _preferences.Current.TicksWhenLocked;
        set => Save(s => s with { TicksWhenLocked = value });
    }

    public bool HidesPastDays
    {
        get => _preferences.Current.HidesPastDays;
        set => Save(s => s with { HidesPastDays = value });
    }

    public bool HidesDetails
    {
        get => _preferences.Current.HidesDetails;
        set => Save(s => s with { HidesDetails = value });
    }

    public IReadOnlyList<Choice<string?>> Monitors { get; }

    public bool HasMonitorChoice => Monitors.Count > 1;

    public string? Monitor
    {
        get => Monitors.Any(m => m.Value == _preferences.Current.Monitor) ? _preferences.Current.Monitor : null;
        set
        {
            if (value != Monitor)
            {
                // Eski yer başka ekranın ölçülerine göreydi.
                Save(s => s with { Monitor = value, Panel = null });
            }
        }
    }

    public string HotkeyText => IsCapturingHotkey
        ? L.T("Yeni kısayola bas…")
        : _preferences.Current.Hotkey.Replace("+", " + ");

    /// <summary>Açıkken basılan tuşlar yeni kısayol olur.</summary>
    public bool IsCapturingHotkey
    {
        get => _isCapturingHotkey;
        private set
        {
            if (Set(ref _isCapturingHotkey, value))
            {
                Raise(nameof(HotkeyText));
            }
        }
    }

    public string? HotkeyNotice
    {
        get => _hotkeyNotice;
        set => Set(ref _hotkeyNotice, value);
    }

    public string? Notice
    {
        get => _notice;
        private set => Set(ref _notice, value);
    }

    public PanelBackground Background
    {
        get => _draft.Background;
        set => ChangeDraft(d => d with { Background = value });
    }

    public bool UsesImage => Background == PanelBackground.CustomImage;

    public string ImageName => _draft.ImagePath is { } path ? Path.GetFileName(path) : L.T("Uygulamanın görseli");

    public bool HasOwnImage => _draft.ImagePath is not null;

    public double Transparency
    {
        get => _draft.Transparency;
        set => ChangeDraft(d => d with { Transparency = Math.Round(value) });
    }

    public double Blur
    {
        get => _draft.Blur;
        set => ChangeDraft(d => d with { Blur = Math.Round(value) });
    }

    /// <summary>Yüzde; diğer sürgülerden farklı olarak hemen masaüstüne geçer.</summary>
    public double TextSize
    {
        get => _preferences.Current.TextSize;
        set
        {
            var next = Math.Round(value);
            if (next != TextSize)
            {
                Save(s => s with { TextSize = next });
            }
        }
    }

    public string TextSizeText => L.F($"%{(int)TextSize}");

    public string TransparencyText => L.F($"%{(int)Transparency}");

    public string BlurText => L.F($"%{(int)Blur}");

    public bool IsDirty => ApplyDraft(_preferences.Current) != _preferences.Current;

    /// <summary>Gerçek takvim ve listeyle çalışan panel; ilk istendiğinde kurulur.</summary>
    public DesktopViewModel Preview
    {
        get
        {
            if (_preview is null)
            {
                _preview = _createPreview();
                RefreshPreview();
            }

            return _preview;
        }
    }

    /// <summary>Windows arka planı seçiliyken önizlemenin arkasında duran duvar kâğıdı.</summary>
    public ImageSource? PreviewWallpaper => UsesImage ? null : ReadWallpaper();

    /// <summary>Kısayol yakalanırken basılan tuş. Esc vazgeçer.</summary>
    public void PressHotkey(ModifierKeys modifiers, Key key)
    {
        if (key == Key.Escape)
        {
            IsCapturingHotkey = false;
            return;
        }

        var next = new KeyCombination(modifiers, key);
        if (!next.IsUsable)
        {
            HotkeyNotice = L.T("Ctrl, Alt ya da Win ile birlikte bir harf, rakam veya F tuşu seç.");
        }
        else if (!_tryHotkey(next))
        {
            HotkeyNotice = L.F($"{next.ToString().Replace("+", " + ")} başka bir uygulamada kullanılıyor. Başka bir kısayol dene.");
        }
        else
        {
            HotkeyNotice = null;
            IsCapturingHotkey = false;
            Save(s => s with { Hotkey = next.ToString() });
        }
    }

    public void CancelCapture() => IsCapturingHotkey = false;

    private AppearanceSettings ApplyDraft(AppearanceSettings settings) => settings with
    {
        Background = _draft.Background,
        ImagePath = _draft.ImagePath,
        Transparency = _draft.Transparency,
        Blur = _draft.Blur,
    };

    private void ChangeDraft(Func<AppearanceSettings, AppearanceSettings> change)
    {
        var next = change(_draft);
        if (next != _draft)
        {
            _draft = next;
            RefreshPreview();
            RaiseAll();
        }
    }

    private void Save(Func<AppearanceSettings, AppearanceSettings> change) =>
        Notice = _preferences.Update(change)
            ? null
            : L.T("Ayar kaydedilemedi. Uygulama yeniden açılınca önceki ayar gelir.");

    private void RefreshPreview()
    {
        if (_preview is not null)
        {
            _preview.Settings = ApplyDraft(_preferences.Current);
        }
    }

    private void RaiseAll() => Raise(string.Empty); // Boş ad: bütün özellikler.

    private static BitmapImage? ReadWallpaper()
    {
        try
        {
            if (NativeMethods.WallpaperPath() is not { Length: > 0 } path || !File.Exists(path))
            {
                return null;
            }

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 900;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException
                                      or FileFormatException or UriFormatException or ArgumentException
                                      or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
