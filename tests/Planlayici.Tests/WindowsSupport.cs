using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

internal static class TestSecrets
{
    public static ISecretProtector Protector() => new WindowsSecretProtector();
}

/// <summary>Kayıt defterine dokunmayan açılış ayarı.</summary>
internal sealed class FakeStartup : IStartupEntry
{
    public bool IsEnabled { get; private set; }

    public bool Refuses { get; set; }

    public bool TrySet(bool enabled)
    {
        IsEnabled = Refuses ? IsEnabled : enabled;
        return !Refuses;
    }
}

internal static class TestSettings
{
    public static SettingsViewModel Create(
        SettingsStore store,
        IStartupEntry? startup = null,
        Func<KeyCombination, bool>? tryHotkey = null,
        Func<string?>? pickImage = null,
        Func<DesktopViewModel>? createPreview = null) => new(
            new Preferences(store),
            new ThemePicker(store),
            startup,
            createPreview ?? (() => throw new InvalidOperationException()),
            tryHotkey ?? (_ => true),
            pickImage ?? (() => null),
            [new(null, "Ana ekran"), new(@"\\.\DISPLAY2", "2. ekran")]);
}
