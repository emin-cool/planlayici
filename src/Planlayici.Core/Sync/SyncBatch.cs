using Microsoft.Data.Sqlite;

namespace Planlayici.Core;

/// <summary>Bir alma turunda toplanan değişiklikler; hepsi tek işlemde yazılır.</summary>
internal sealed class SyncBatch
{
    private readonly List<Action<SqliteTransaction>> _writes = [];

    public Dictionary<Guid, EventAggregate?> Events { get; } = [];

    public Dictionary<Guid, PlannerTask?> Tasks { get; } = [];

    public void Also(Action<SqliteTransaction> write) => _writes.Add(write);

    public void ApplyTo(PlannerData data) => data.ApplyRemote(
        new ChangeSet { Events = Events, Tasks = Tasks }, t => _writes.ForEach(write => write(t)));
}
