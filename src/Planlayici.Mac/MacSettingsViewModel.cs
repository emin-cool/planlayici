using Planlayici.App;

namespace Planlayici.Mac;

/// <summary>Mac'teki ayarlar: tema, gizlilik ve ortak veri bölümü. Masaüstü paneli yalnız Windows'tadır.</summary>
internal sealed class MacSettingsViewModel : ObservableObject
{
    private readonly Preferences _preferences;

    public MacSettingsViewModel(Preferences preferences, ThemePicker themes, DataViewModel data)
    {
        (_preferences, Themes, Data) = (preferences, themes, data);
        preferences.Changed += () => Raise(nameof(HidesDetails));
    }

    public ThemePicker Themes { get; }

    public DataViewModel Data { get; }

    public bool HidesDetails
    {
        get => _preferences.Current.HidesDetails;
        set => _preferences.Update(s => s with { HidesDetails = value });
    }
}
