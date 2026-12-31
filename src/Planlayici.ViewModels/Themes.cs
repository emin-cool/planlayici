using System.Globalization;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Arayüz kitaplığından bağımsız renk.</summary>
public readonly record struct Rgb(byte A, byte R, byte G, byte B)
{
    /// <summary>"#AARRGGBB"; WPF ve Avalonia bu yazımı fırçaya çevirir.</summary>
    public override string ToString() => $"#{A:X2}{R:X2}{G:X2}{B:X2}";
}

/// <summary>Bir temanın bütün renkleri. Anahtarlar XAML'deki DynamicResource adlarıdır.</summary>
public sealed class Theme(string id, string name, bool isLight, IReadOnlyDictionary<string, Rgb> colors)
{
    public string Id { get; } = id;

    public string Name { get; } = name;

    public bool IsLight { get; } = isLight;

    public IReadOnlyDictionary<string, Rgb> Colors { get; } = colors;
}

public static class Themes
{
    public static IReadOnlyList<Theme> All { get; } =
    [
        Dark("orman", L.T("Orman"), "#14211F", "#182624", "#22312E", "#F3F6F3", "#BCCBC6", "#A1DF91", "#14211F", "#3D5541"),
        Dark("gece", L.T("Gece mavisi"), "#111A2B", "#152036", "#1F2D47", "#F2F5FA", "#B7C3D6", "#8EBBFF", "#0F1A2B", "#2F4A75"),
        Dark("grafit", L.T("Grafit"), "#1B1B1D", "#202023", "#2C2C30", "#F5F5F5", "#C2C2C6", "#F0C27B", "#1B1B1D", "#57482F"),
        Dark("erik", L.T("Erik"), "#231A26", "#2A1F2E", "#35283A", "#F8F3F8", "#CDBFD0", "#E5A9D4", "#231A26", "#5C3F57"),
        new Theme("acik", L.T("Açık"), true, Palette(
            "#F5F7F4", "#E9EEE8", "#DDE5DC", "#17211E", "#4A5853", "#2F7D4A", "#FFFFFF", "#C7DDC8",
            "#CFE5CC", "#3F8F55", "#D0DEF5", "#3D6FC4", "#F0E2BE", "#A97A1B",
            "#FAD8BC", "#CC5A0C", "#F6D0CF", "#C22D3A", "#F3D0E6", "#B93A94", "#DFD5F5", "#6F4FC4", "#DDE1E1", "#66716F",
            "#7A4B00")),
    ];

    public static Theme Current { get; private set; } = All[0];

    /// <summary>İlk dinleyen, renkleri arayüzün kaynaklarına yazan uygulamadır.</summary>
    public static event Action? Applied;

    /// <summary>Bilinmeyen ya da boş ad varsayılan temaya döner.</summary>
    public static Theme Find(string? id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];

    public static void Apply(Theme theme)
    {
        Current = theme;
        Applied?.Invoke();
    }

    private static Theme Dark(
        string id, string name, string background, string side, string raised, string text, string secondary,
        string accent, string onAccent, string selected) =>
        new(id, name, false, Palette(
            background, side, raised, text, secondary, accent, onAccent, selected,
            "#4C6750", "#A1DF91", "#465A74", "#A5C0F5", "#6A6049", "#F2D694",
            "#70543F", "#F7A04B", "#714748", "#F27878", "#6B4762", "#F49AD3", "#574B75", "#B79CF8", "#53595E", "#C3C8CC",
            "#F2D694"));

    private static Dictionary<string, Rgb> Palette(
        string background, string side, string raised, string text, string secondary,
        string accent, string onAccent, string selected,
        string sageFill, string sageStrip, string iceFill, string iceStrip, string sandFill, string sandStrip,
        string amberFill, string amberStrip, string coralFill, string coralStrip, string roseFill, string roseStrip,
        string lilacFill, string lilacStrip, string stoneFill, string stoneStrip,
        string notice) => new()
        {
            ["AppBackground"] = Parse(background),
            ["SideBackground"] = Parse(side),
            ["RaisedBackground"] = Parse(raised),
            ["TextPrimary"] = Parse(text),
            ["TextSecondary"] = Parse(secondary),
            ["Accent"] = Parse(accent),
            ["OnAccent"] = Parse(onAccent),
            ["SelectedBackground"] = Parse(selected),
            ["GridLine"] = Parse(secondary, 0x40),
            ["ControlBorder"] = Parse(secondary, 0x80),
            ["SageFill"] = Parse(sageFill),
            ["SageStrip"] = Parse(sageStrip),
            ["IceFill"] = Parse(iceFill),
            ["IceStrip"] = Parse(iceStrip),
            ["SandFill"] = Parse(sandFill),
            ["SandStrip"] = Parse(sandStrip),
            ["AmberFill"] = Parse(amberFill),
            ["AmberStrip"] = Parse(amberStrip),
            ["CoralFill"] = Parse(coralFill),
            ["CoralStrip"] = Parse(coralStrip),
            ["RoseFill"] = Parse(roseFill),
            ["RoseStrip"] = Parse(roseStrip),
            ["LilacFill"] = Parse(lilacFill),
            ["LilacStrip"] = Parse(lilacStrip),
            ["StoneFill"] = Parse(stoneFill),
            ["StoneStrip"] = Parse(stoneStrip),
            ["NoticeText"] = Parse(notice),
            ["Scrim"] = Parse("#000000", 0x99),
        };

    private static Rgb Parse(string value, byte alpha = 0xFF)
    {
        var number = int.Parse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new Rgb(alpha, (byte)(number >> 16), (byte)(number >> 8), (byte)number);
    }
}

public sealed class ThemeOption(Theme theme, ThemePicker picker) : ObservableObject
{
    public string Name => theme.Name;

    public string Background { get; } = theme.Colors["AppBackground"].ToString();

    public string Accent { get; } = theme.Colors["Accent"].ToString();

    public bool IsSelected
    {
        get => picker.Selected == theme;
        set
        {
            if (value)
            {
                picker.Select(theme);
            }
        }
    }

    internal void Refresh() => Raise(nameof(IsSelected));
}

/// <summary>Seçilen temayı hemen uygular ve kaydeder.</summary>
public sealed class ThemePicker : ObservableObject
{
    private readonly SettingsStore _store;
    private bool _saveFailed;

    public ThemePicker(SettingsStore store)
    {
        _store = store;
        Selected = Themes.Find(store.Load().Theme);
        Options = Themes.All.Select(t => new ThemeOption(t, this)).ToArray();
        Themes.Apply(Selected);
    }

    public IReadOnlyList<ThemeOption> Options { get; }

    public Theme Selected { get; private set; }

    public bool SaveFailed
    {
        get => _saveFailed;
        private set => Set(ref _saveFailed, value);
    }

    public void Select(Theme theme)
    {
        if (theme == Selected)
        {
            return;
        }

        Selected = theme;
        Themes.Apply(theme);
        SaveFailed = !_store.Update(s => s with { Theme = theme.Id });
        foreach (var option in Options)
        {
            option.Refresh();
        }
    }
}
