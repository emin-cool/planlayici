using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Threading;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>
/// Eşitlemenin ne zaman yapılacağı: açılışta, yerel değişiklikten birkaç saniye sonra, internet gelince ve
/// beş dakikada bir.
/// </summary>
internal sealed class SyncSchedule : IDisposable
{
    private readonly IReadOnlyList<GoogleConnection> _connections;
    private readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly DispatcherTimer _regular = new() { Interval = TimeSpan.FromMinutes(5) };

    public SyncSchedule(PlannerData data, IReadOnlyList<GoogleConnection> connections)
    {
        _connections = connections;
        if (connections.Count == 0)
        {
            return;
        }

        data.Changed += () =>
        {
            _soon.Stop();
            _soon.Start();
        };
        _soon.Tick += (_, _) =>
        {
            _soon.Stop();
            SyncWhere(c => c.PendingCount > 0);
        };
        _regular.Tick += (_, _) => SyncNow();
        _regular.Start();
        NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
        Application.Current.Dispatcher.BeginInvoke(SyncNow, DispatcherPriority.ApplicationIdle);
    }

    public void SyncNow() => SyncWhere(_ => true);

    public void Dispose()
    {
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
        _soon.Stop();
        _regular.Stop();
        foreach (var connection in _connections)
        {
            connection.Cancel();
        }
    }

    private void SyncWhere(Func<GoogleConnection, bool> filter)
    {
        foreach (var connection in _connections.Where(filter))
        {
            _ = connection.SyncAsync();
        }
    }

    private void OnNetworkChanged(object? sender, NetworkAvailabilityEventArgs e)
    {
        if (e.IsAvailable)
        {
            Application.Current.Dispatcher.BeginInvoke(SyncNow);
        }
    }
}
