using System.Diagnostics;
using System.Globalization;
using System.Windows;
using Planlayici.Core;

namespace Planlayici.App;

public partial class App : Application
{
    private SingleInstance? _instance;
    private AppShell? _shell;

    private readonly SettingsStore _settings;

    /// <summary>Stiller de çeviri içerir; dil kaynaklar yüklenmeden önce belli olmalı.</summary>
    public App()
    {
        _settings = SettingsStore.FromArguments(Environment.GetCommandLineArgs());
        L.Use(L.Choose(_settings.Load().Language, CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture));
        ThemeResources.Follow(this);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var profile = PlannerProfile.FromArguments(e.Args, DateOnly.FromDateTime(DateTime.Now));
        var dataFile = DataPaths.DatabaseFile(e.Args, profile.IsDemo);
        var instance = _instance = new SingleInstance(dataFile);
        var mustExit = AppShell.Has(e.Args, AppShell.ExitArgument);
        if (!instance.IsFirst || mustExit)
        {
            if (mustExit)
            {
                instance.Send(InstanceCommand.Exit);
            }
            else if (!AppShell.Has(e.Args, AppShell.TrayArgument))
            {
                // Öne gelme hakkı bu süreçte; çalışan uygulamaya devredilir.
                NativeMethods.AllowSetForegroundWindow(-1);
                instance.Send(InstanceCommand.Open);
            }

            Shutdown();
            return;
        }

        try
        {
            _shell = new AppShell(e.Args, dataFile, profile, _settings);
            instance.Listen(command => Dispatcher.BeginInvoke(() => _shell.Receive(command)));
        }
        catch (PlannerDataException problem)
        {
            // Boş takvim göstermek kayıtlar silinmiş gibi görünür; açmadan nedenini söyle.
            MessageBox.Show(problem.Message, L.T("Planlayıcı"), MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shell?.Dispose();
        _instance?.Dispose();
        if (_shell is { WantsRestart: true })
        {
            Process.Start(Environment.ProcessPath!, Environment.GetCommandLineArgs().Skip(1).Where(a => a != AppShell.TrayArgument))?.Dispose();
        }

        base.OnExit(e);
    }
}
