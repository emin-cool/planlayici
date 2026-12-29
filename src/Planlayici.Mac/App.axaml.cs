using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Planlayici.Core;

namespace Planlayici.Mac;

public partial class App : Application
{
    private AppShell? _shell;

    public override void Initialize()
    {
        ThemeResources.Follow(this);
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var arguments = desktop.Args ?? [];
            var profile = PlannerProfile.FromArguments(arguments, DateOnly.FromDateTime(DateTime.Now));
            try
            {
                _shell = new AppShell(this, desktop, profile, DataPaths.DatabaseFile(arguments, profile.IsDemo), Program.Settings);
                _shell.Start();
            }
            catch (PlannerDataException problem)
            {
                // Boş takvim göstermek kayıtlar silinmiş gibi görünür; açmadan nedenini söyle.
                var window = new Window
                {
                    Title = L.T("Planlayıcı"),
                    Width = 480,
                    SizeToContent = SizeToContent.Height,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = new TextBlock { Text = problem.Message, Margin = new Thickness(24), TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                };
                window.Closed += (_, _) => desktop.Shutdown(1);
                window.Show();
            }

            desktop.Exit += (_, _) =>
            {
                _shell?.Dispose();
                if (_shell is { WantsRestart: true })
                {
                    Process.Start(Environment.ProcessPath!, arguments)?.Dispose();
                }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
