using Microsoft.Data.Sqlite;

namespace Planlayici.Core;

/// <summary>Birlikte yazılan değişiklik. Null değer o kaydın silinmesi demektir.</summary>
public sealed record ChangeSet
{
    public IReadOnlyDictionary<Guid, PlannerTask?> Tasks { get; init; } = new Dictionary<Guid, PlannerTask?>();

    public IReadOnlyDictionary<Guid, EventAggregate?> Events { get; init; } = new Dictionary<Guid, EventAggregate?>();

    public static ChangeSet For(Guid id, PlannerTask? task) =>
        new() { Tasks = new Dictionary<Guid, PlannerTask?> { [id] = task } };

    public static ChangeSet For(Guid rootId, EventAggregate? item) =>
        new() { Events = new Dictionary<Guid, EventAggregate?> { [rootId] = item } };
}

/// <summary>
/// Takvim ile görevlerin ortak verisi ve ortak geri alma geçmişi. Her değişiklik önce diske tek işlemde
/// yazılır, sonra görünür. Geçmiş ortaktır, çünkü bağlı bir görev ile etkinliği birlikte geri dönmelidir.
/// </summary>
public sealed class PlannerData
{
    private readonly SqliteConnection _connection;
    private readonly TimeProvider _clock;
    private readonly Stack<(string Description, ChangeSet Before)> _undo = new();

    public PlannerData(SqliteConnection connection, TimeProvider? clock = null)
    {
        _connection = connection;
        _clock = clock ?? TimeProvider.System;
        Reload();
    }

    /// <summary>Bir değişiklik ya da geri alma diske yazıldıktan sonra.</summary>
    public event Action? Changed;

    public IReadOnlyList<EventAggregate> Events { get; private set; } = [];

    public IReadOnlyList<PlannerTask> Tasks { get; private set; } = [];

    public bool CanUndo => _undo.Count > 0;

    internal TimeProvider Clock => _clock;

    /// <summary>Diskteki son durumu okur; başka bir pencere de yazmış olabilir.</summary>
    public void Reload() => Guard(L.T("Kayıtlar okunamadı."), () =>
    {
        // Tek okuma işlemi: başka bir yazma sorguların arasına giremez.
        using var transaction = _connection.BeginTransaction(deferred: true);
        var events = EventTable.Load(transaction);
        var tasks = TaskTable.Load(transaction);
        transaction.Commit();
        (Events, Tasks) = (events, tasks);
    });

    /// <summary>Açık kayıtların tek dosyalık kopyası.</summary>
    /// <exception cref="PlannerDataException">Yazılamadı.</exception>
    public void SaveCopy(string path) => Backups.Save(_connection, path);

    /// <param name="description">Geri alınınca kullanıcıya gösterilir: “Kahve” eklendi.</param>
    public void Commit(string description, ChangeSet change)
    {
        var before = new ChangeSet
        {
            Tasks = change.Tasks.Keys.ToDictionary(id => id, id => Tasks.FirstOrDefault(t => t.Id == id)),
            Events = change.Events.Keys.ToDictionary(id => id, id => Events.FirstOrDefault(e => e.Root.Id == id)),
        };
        Write(change, Enqueue(change));
        _undo.Push((description, before));
        Publish();
    }

    /// <summary>
    /// Son değişiklikten önceki durumu geri yazar ve neyin geri alındığını döndürür. Geçmiş uygulama kapanınca
    /// unutulur.
    /// </summary>
    public string? Undo()
    {
        if (!_undo.TryPeek(out var step))
        {
            return null;
        }

        Write(step.Before, Enqueue(step.Before));
        _undo.Pop();
        Publish();
        return step.Description;
    }

    /// <summary>
    /// Google'dan gelen değişikliği ve eşitleme bilgisini tek işlemde yazar. Gönderme kuyruğuna girmez. Aynı
    /// kaydın geri alma adımları düşer; yoksa geri al, başka cihazda yapılan değişikliği sessizce ezerdi.
    /// </summary>
    internal void ApplyRemote(ChangeSet change, Action<SqliteTransaction> bookkeeping)
    {
        Write(change, bookkeeping);
        if (change.Tasks.Count == 0 && change.Events.Count == 0)
        {
            return;
        }

        var kept = _undo.Where(step =>
            !step.Before.Tasks.Keys.Any(change.Tasks.ContainsKey)
            && !step.Before.Events.Keys.Any(change.Events.ContainsKey)).Reverse().ToList();
        _undo.Clear();
        kept.ForEach(_undo.Push);
        Publish();
    }

    internal T Read<T>(Func<SqliteTransaction, T> query)
    {
        var result = default(T)!;
        Guard(L.T("Kayıtlar okunamadı."), () =>
        {
            using var transaction = _connection.BeginTransaction(deferred: true);
            result = query(transaction);
            transaction.Commit();
        });
        return result;
    }

    /// <summary>Geri alma geçmişine girmeden yazar; ilk örnek kayıtlar bunu kullanır.</summary>
    /// <param name="also">Aynı işlemde yazılacak ek bilgi.</param>
    internal void Write(ChangeSet change, Action<SqliteTransaction>? also = null) => Guard(
        L.T("Kayıt dosyasına erişilemedi. Değişiklik kaydedilmedi."),
        () =>
        {
            using var transaction = _connection.BeginTransaction(deferred: false);

            // Önce görevler: etkinlik ancak var olan göreve bağlanabilir.
            foreach (var (id, task) in change.Tasks)
            {
                TaskTable.Replace(transaction, id, task);
            }

            foreach (var (id, item) in change.Events)
            {
                EventTable.Replace(transaction, id, item);
            }

            also?.Invoke(transaction);
            transaction.Commit();
        });

    private Action<SqliteTransaction> Enqueue(ChangeSet change) => transaction =>
        SyncTables.Enqueue(transaction, change, _clock.GetUtcNow());

    private void Publish()
    {
        Reload();
        Changed?.Invoke();
    }

    private static void Guard(string message, Action action)
    {
        try
        {
            action();
        }
        catch (SqliteException e)
        {
            throw new PlannerDataException(message, e);
        }
    }
}
