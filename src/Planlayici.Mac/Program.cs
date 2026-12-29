using System.Globalization;
using Avalonia;
using Planlayici.Core;

namespace Planlayici.Mac;

internal static class Program
{
    public static SettingsStore Settings { get; private set; } = null!;

    [STAThread]
    public static int Main(string[] args)
    {
        Settings = SettingsStore.FromArguments(args);
        L.Use(L.Choose(Settings.Load().Language, CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture));
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();
}
