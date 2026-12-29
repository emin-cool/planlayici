using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Planlayici.App;

public enum InstanceCommand
{
    /// <summary>Uygulama penceresini öne getir.</summary>
    Open,

    /// <summary>Kaydedilmemiş bir şey yoksa kapan.</summary>
    Exit,
}

/// <summary>
/// Aynı veri dosyasıyla tek süreç çalışır. İkinci açılış ilkine komut bırakıp kapanır; demo profili ayrı sayılır.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly Dictionary<InstanceCommand, EventWaitHandle> _signals;
    private readonly List<RegisteredWaitHandle> _waits = [];

    public SingleInstance(string dataFile)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(dataFile).ToUpperInvariant()));
        var name = $@"Local\Planlayici-{Convert.ToHexString(hash, 0, 8)}";
        _mutex = new Mutex(false, name, out var isFirst);
        IsFirst = isFirst;
        _signals = Enum.GetValues<InstanceCommand>().ToDictionary(
            c => c, c => new EventWaitHandle(false, EventResetMode.AutoReset, $"{name}-{c}"));
    }

    public bool IsFirst { get; }

    public void Send(InstanceCommand command) => _signals[command].Set();

    /// <summary><paramref name="received"/> iş parçacığı havuzunda çağrılır.</summary>
    public void Listen(Action<InstanceCommand> received)
    {
        foreach (var (command, signal) in _signals)
        {
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(
                signal, (_, _) => received(command), null, Timeout.Infinite, executeOnlyOnce: false));
        }
    }

    public void Dispose()
    {
        _waits.ForEach(w => w.Unregister(null));
        foreach (var signal in _signals.Values)
        {
            signal.Dispose();
        }

        _mutex.Dispose();
    }
}
