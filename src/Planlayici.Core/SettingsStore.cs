using System.Text.Json;
using System.Text.Json.Serialization;

namespace Planlayici.Core;

public enum PanelBackground
{
    /// <summary>Panel kendi görselini çizer; sistemin duvar kâğıdı değişmez.</summary>
    CustomImage,

    /// <summary>Panel yarı saydamdır, arkasında o anki Windows arka planı görünür.</summary>
    Windows,

    /// <summary>Panel camdır: film tamamen kalkabilir, yazılar arkalarındaki haleyle okunur.</summary>
    Glass,
}

public enum GlassTone
{
    White,
    Dark,
}

/// <summary>Panel boşsa varsayılan yerleşim, ImagePath boşsa uygulamayla gelen görsel kullanılır.</summary>
public sealed record AppearanceSettings(string? Theme = null, PanelBounds? Panel = null)
{
    public const string DefaultHotkey = "Ctrl+Alt+C";
    public const double SmallestText = 80;
    public const double LargestText = 150;

    public bool ShowPanel { get; init; } = true;

    public bool TicksWhenLocked { get; init; } = true;

    /// <summary>Panelde içinde bulunulan haftanın geçen günleri boş görünür.</summary>
    public bool HidesPastDays { get; init; }

    /// <summary>Yapılan görev panelden kalkar; uygulamadaki Tamamlananlar'da durur.</summary>
    public bool HidesDone { get; init; } = true;

    public string Hotkey { get; init; } = DefaultHotkey;

    public PanelBackground Background { get; init; } = PanelBackground.CustomImage;

    public string? ImagePath { get; init; }

    /// <summary>0–100. En yüksek değer bile metni okunur bırakır; gerçek saydamlık temaya göre hesaplanır. Camda 100, filmsizdir.</summary>
    public double Transparency { get; init; } = 70;

    /// <summary>Cam panelin filmi.</summary>
    public GlassTone Glass { get; init; } = GlassTone.White;

    /// <summary>Cam paneldeki yazıların rengi, "#RRGGBB"; boşsa camın tonuna göre seçilir.</summary>
    public string? GlassText { get; init; }

    /// <summary>0–100; yalnız özel görselde.</summary>
    public double Blur { get; init; } = 24;

    /// <summary>Paneldeki takvim ve görev yazılarının yüzde olarak boyutu.</summary>
    public double TextSize { get; init; } = 100;

    /// <summary>Etkinlik ve görev metinlerini gizler.</summary>
    public bool HidesDetails { get; init; }

    /// <summary>Panelin ekranı; boşsa ya da o ekran takılı değilse ana ekran.</summary>
    public string? Monitor { get; init; }

    /// <summary>"tr" ya da "en"; boşsa sistem diline göre.</summary>
    public string? Language { get; init; }

    /// <summary>Kullanıcının renklere verdiği adlar, <see cref="EventColor"/> adıyla. Adı olmayan renk burada yoktur.</summary>
    public IReadOnlyDictionary<string, string>? ColorNames { get; init; }

    /// <summary>Etkinlikleri gizlenen takvimler: ek takvimde Google kimliği, ana takvimde "". Eşitleme ve hatırlatma sürer.</summary>
    public IReadOnlyList<string>? HiddenCalendars { get; init; }

    /// <summary>Günde bir kez yeni sürüme bakılsın mı? İstenmedikçe uygulama kendiliğinden hiçbir yere sormaz.</summary>
    public bool ChecksForUpdates { get; init; }

    /// <summary>İlk açılıştaki kısa tanıtım bir kez gösterilir.</summary>
    public bool WelcomeShown { get; init; }

    /// <summary>"Uygulama tepside çalışmaya devam ediyor" bilgisi bir kez verilir.</summary>
    public bool TrayHintShown { get; init; }
}

/// <summary>
/// Görünüm tercihleri. Takvim verisi içermez; bu yüzden demo ve normal açılış aynı dosyayı kullanır.
/// </summary>
public sealed class SettingsStore(string path)
{
    /// <summary>Testlerin kullanıcının tercihlerine dokunmaması için başka bir dosya gösterir.</summary>
    public const string PathArgument = "--ayar-dosyasi";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static SettingsStore FromArguments(IReadOnlyList<string> arguments)
    {
        for (var i = 0; i < arguments.Count - 1; i++)
        {
            if (string.Equals(arguments[i], PathArgument, StringComparison.OrdinalIgnoreCase))
            {
                return new SettingsStore(arguments[i + 1]);
            }
        }

        return new SettingsStore(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Planlayici", "gorunum.json"));
    }

    /// <summary>Dosya yoksa ya da bozuksa varsayılanlarla açılır; uygulama bu yüzden durmaz.</summary>
    public AppearanceSettings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<AppearanceSettings>(File.ReadAllText(path), Options);
            return settings is null ? new AppearanceSettings() : settings with
            {
                Hotkey = settings.Hotkey ?? AppearanceSettings.DefaultHotkey,
                Transparency = Math.Clamp(settings.Transparency, 0, 100),
                Blur = Math.Clamp(settings.Blur, 0, 100),
                TextSize = Math.Clamp(settings.TextSize, AppearanceSettings.SmallestText, AppearanceSettings.LargestText),
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppearanceSettings();
        }
    }

    /// <summary>
    /// Yalnız verilen alanı değiştirir; diğer uygulamanın yazdığı tercih korunur.
    /// Kaydedilemezse false döner.
    /// </summary>
    public bool Update(Func<AppearanceSettings, AppearanceSettings> change)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var temporary = path + ".yeni";
            File.WriteAllText(temporary, JsonSerializer.Serialize(change(Load()), Options));
            File.Move(temporary, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
