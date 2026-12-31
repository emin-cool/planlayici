using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Açık olan ayarlar. Pencereler buradan okur, değişince kendini yeniler.</summary>
public sealed class Preferences
{
    private readonly SettingsStore _store;

    public Preferences(SettingsStore store)
    {
        _store = store;
        Current = store.Load();
        EventColors.Use(Current.ColorNames);
    }

    public event Action? Changed;

    public AppearanceSettings Current { get; private set; }

    /// <summary>Diske yazılamazsa false döner; değişiklik yine de uygulama kapanana kadar geçerlidir.</summary>
    public bool Update(Func<AppearanceSettings, AppearanceSettings> change)
    {
        var saved = _store.Update(change);
        Current = change(Current);
        EventColors.Use(Current.ColorNames);
        Changed?.Invoke();
        return saved;
    }
}
