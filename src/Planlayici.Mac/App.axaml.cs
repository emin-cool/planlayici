using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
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

    /// <summary>Tek bir ekran hatası takvimi kapatmasın: kaydedilir ve sürer. Arka arkaya gelirse sürdürülmez.</summary>
    private void Watch(ErrorLog log)
    {
        var problems = new Queue<DateTime>();
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            log.Write(e.Exception, "arayüz");
            var now = DateTime.UtcNow;
            problems.Enqueue(now);
            while (problems.Peek() < now.AddSeconds(-10))
            {
                problems.Dequeue();
            }

            e.Handled = _shell is not null && problems.Count < 5;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception problem)
            {
                log.Write(problem, "uygulama kapandı");
            }
        };
        TaskScheduler.UnobservedTaskException += (_, e) => log.Write(e.Exception, "arka plan");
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
                var dataFile = DataPaths.DatabaseFile(arguments, profile.IsDemo);
                var log = new ErrorLog(
                    Path.Combine(Path.GetDirectoryName(dataFile)!, "kayit"), typeof(App).Assembly.GetName().Version!, TimeProvider.System);
                Watch(log);
                _shell = new AppShell(this, desktop, profile, dataFile, Program.Settings, log);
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
