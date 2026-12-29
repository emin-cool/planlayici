using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Açık olan ayarlar. Pencereler buradan okur, değişince kendini yeniler.</summary>
public sealed class Preferences(SettingsStore store)
{
    public event Action? Changed;

    public AppearanceSettings Current { get; private set; } = store.Load();

    /// <summary>Diske yazılamazsa false döner; değişiklik yine de uygulama kapanana kadar geçerlidir.</summary>
    public bool Update(Func<AppearanceSettings, AppearanceSettings> change)
    {
        var saved = store.Update(change);
        Current = change(Current);
        Changed?.Invoke();
        return saved;
    }
}
