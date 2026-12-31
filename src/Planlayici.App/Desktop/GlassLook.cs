using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>
/// Cam panelin renkleri. Film tamamen kalkabildiği için yazılar zemine değil, arkalarındaki yumuşak haleye
/// güvenir; etkinlik kutuları ise her zeminde okunacak kadar doludur.
/// </summary>
internal static class GlassLook
{
    public const string HaloKey = "TextHalo";
    public const string GroupHaloKey = "GroupHalo";
    public const string HaloBrushKey = "TextHaloBrush";

    /// <summary>Saydamlık sıfırken bile cam, düz renk değildir.</summary>
    private const double ThickestFilm = 0.9;
    private const double SecondaryOpacity = 0.95;
    private const double RequiredContrast = 4.5;

    private static readonly Color DarkFilm = Color.FromRgb(0x0B, 0x12, 0x20);
    private static readonly Color DarkText = Color.FromRgb(0x10, 0x1A, 0x2A);

    public static double FilmOpacity(double transparency) => ThickestFilm * (1 - (Math.Clamp(transparency, 0, 100) / 100));

    public static Color Film(AppearanceSettings settings) => settings.Glass == GlassTone.White ? Colors.White : DarkFilm;

    /// <summary>Seçilen yazı rengi; seçilmediyse camın tonuna göre.</summary>
    public static Color Text(AppearanceSettings settings) => Parse(settings.GlassText)
        ?? (settings.Glass == GlassTone.White ? DarkText : Colors.White);

    /// <summary>Düğme, vurgu ve düzenleme renkleri yazının açık ya da koyu olmasına göre bir temadan gelir.</summary>
    public static Theme Palette(AppearanceSettings settings, Theme current)
    {
        var needsLight = IsDark(Text(settings));
        return current.IsLight == needsLight ? current : Themes.Find(needsLight ? "acik" : "gece");
    }

    /// <summary>Panelin kendi kaynakları; düzenlerken palet olduğu gibi kullanılır.</summary>
    public static ResourceDictionary Resources(AppearanceSettings settings, Theme current, bool isEditing)
    {
        var palette = Palette(settings, current);
        var resources = new ResourceDictionary();
        foreach (var key in palette.Colors.Keys)
        {
            resources[key] = Brush(palette.Color(key));
        }

        if (isEditing)
        {
            return resources;
        }

        var text = Text(settings);
        var halo = IsDark(text) ? Colors.White : Colors.Black;
        resources["TextPrimary"] = Brush(text);
        resources["TextSecondary"] = Brush(WithOpacity(text, SecondaryOpacity));
        resources["GridLine"] = Brush(WithOpacity(text, 0.3));
        resources["ControlBorder"] = Brush(WithOpacity(text, 0.55));
        resources["BlockCorner"] = new CornerRadius(8);
        foreach (var color in Enum.GetNames<EventColor>())
        {
            resources[$"{color}Fill"] = Brush(BlockFill(palette.Color($"{color}Fill"), text));
        }

        // İnce harfte tek gölge soluk kalır: yazının kendi halesi, içinde durduğu satırınkiyle güçlenir.
        resources[HaloKey] = Halo(halo, 3);
        resources[GroupHaloKey] = Halo(halo, 7);
        resources[HaloBrushKey] = Brush(WithOpacity(halo, 0.3));
        return resources;
    }

    /// <summary>Yazıyı siyah ve beyaz zeminde de okutan en saydam dolgu.</summary>
    public static Color BlockFill(Color fill, Color text)
    {
        // Koyu dolgular biraz daha koyulaşır; böylece aynı okunurlukta daha saydam kalabilirler.
        var ground = IsDark(text) ? fill : PanelLook.Blend(fill, Colors.Black, 0.72);
        var percent = 50;
        while (percent < 100 && !IsReadable(ground, text, percent / 100.0))
        {
            percent++;
        }

        return WithOpacity(ground, percent / 100.0);
    }

    private static DropShadowEffect Halo(Color color, double radius)
    {
        var effect = new DropShadowEffect { Color = color, ShadowDepth = 0, BlurRadius = radius, RenderingBias = RenderingBias.Quality };
        effect.Freeze();
        return effect;
    }

    private static bool IsReadable(Color fill, Color text, double opacity) => new[] { Colors.Black, Colors.White }.All(under =>
    {
        var ground = PanelLook.Blend(fill, under, opacity);
        return PanelLook.Contrast(PanelLook.Blend(text, ground, SecondaryOpacity), ground) >= RequiredContrast;
    });

    private static bool IsDark(Color color) => PanelLook.Contrast(color, Colors.White) > PanelLook.Contrast(color, Colors.Black);

    private static Color? Parse(string? value)
    {
        try
        {
            return value is null ? null : (Color)ColorConverter.ConvertFromString(value) with { A = 255 };
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static Color WithOpacity(Color color, double opacity) => color with { A = (byte)Math.Round(255 * opacity) };

    private static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>Ayarlardaki yazı rengi seçeneği.</summary>
public sealed class GlassTextOption(string name, string? value, string shown, Func<string?> selected, Action<string?> select)
{
    public string Name { get; } = name;

    /// <summary>Örnek dairenin zemini ve ortasındaki yazı rengi.</summary>
    public string Background { get; } = shown is "#FFFFFF" or "#FFE38A" ? "#33415C" : "#FFFFFF";

    public string Accent { get; } = shown;

    public bool IsSelected
    {
        get => selected() == value;
        set
        {
            if (value)
            {
                Select();
            }
        }
    }

    private void Select() => select(value);
}
