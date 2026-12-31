using Microsoft.Data.Sqlite;

namespace Planlayici.Core;

/// <summary>Eşitlenen hizmetin tablolardaki adı.</summary>
public static class SyncServices
{
    public const string Calendar = "calendar";
    public const string Tasks = "tasks";

    /// <summary>Her ek takvim kendi işareti, eşleri ve kuyruğuyla ayrı bir hizmet gibi eşitlenir.</summary>
    /// <param name="calendar">Ek takvimin Google kimliği; ana takvimde boş.</param>
    public static string CalendarService(string? calendar) => calendar is null ? Calendar : $"{Calendar}:{calendar}";
}

/// <summary>Hizmetin hangi hesabın hangi takvimi ya da listesiyle eşlendiği.</summary>
/// <param name="Cursor">Takvimde syncToken, görevlerde son görülen "updated" anı; tam okuma gerekiyorsa boş.</param>
public sealed record SyncState(
    string Service, string Account, string Resource, string ResourceName,
    string? Cursor, DateTimeOffset? FullAt, DateTimeOffset? SyncedAt)
{
    /// <summary>Google'da kendi rengi olmayan etkinliklerin rengi: takvimin rengi.</summary>
    public EventColor Color { get; init; }
}

/// <summary>Yerel kaydın uzaktaki karşılığı ve son eşitlenen hali.</summary>
/// <param name="ParentId">Seri örneğinde serinin, alt görevde görevin yerel kimliği.</param>
/// <param name="IsSent">Uzak kayıt kesin olarak var mı?</param>
/// <param name="Base">Son eşitlenen alanlar; üç yönlü birleştirme buna göre yapılır.</param>
internal sealed record SyncLink(Guid LocalId, Guid? ParentId, string? RemoteId, bool IsSent, string? Etag, string? Base);

/// <param name="AttemptedAt">Daha önce gönderilmeye çalışıldıysa; yanıtı kaybolan ekleme ikinci kayıt üretmesin.</param>
internal sealed record QueueItem(
    Guid LocalId, long Version, DateTimeOffset ChangedAt, int Attempts, DateTimeOffset? AttemptedAt, string? Error);

public sealed record SyncNote(DateTimeOffset HappenedAt, string Text);

/// <summary>Eşitleme tabloları. İşlemi her zaman <see cref="PlannerData"/> açar.</summary>
internal static class SyncTables
{
    private const int KeptNotes = 50;

    /// <summary>
    /// Kullanıcının değişikliğini gönderme kuyruğuna alır. Hizmet hiç seçilmemişse ya da kayıt "yalnız bu
    /// bilgisayarda" ise girmez. Bağlantı kesikken de girer; yeniden bağlanınca gönderilir.
    /// </summary>
    public static void Enqueue(SqliteTransaction transaction, ChangeSet change, DateTimeOffset now)
    {
        foreach (var id in change.Tasks.Keys)
        {
            Enqueue(transaction, SyncServices.Tasks, id, now);
        }

        foreach (var (id, item) in change.Events)
        {
            // Başka takvime alınan etkinlik iki takvimi de ilgilendirir: birinden kalkar, öbürüne girer.
            var services = CalendarLinks(transaction, id).Select(l => l.Service).ToHashSet();
            if (item is not null || services.Count == 0)
            {
                services.Add(SyncServices.CalendarService(item?.Root.Calendar));
            }

            foreach (var service in services)
            {
                Enqueue(transaction, service, id, now);
            }
        }
    }

    /// <summary>Etkinliğin eşinin bulunduğu takvimler; taşınma sürerken birden çok olabilir.</summary>
    public static List<(string Service, SyncLink Link)> CalendarLinks(SqliteTransaction transaction, Guid id) => transaction.Rows(
        "SELECT service, local_id, parent_id, remote_id, is_sent, etag, base FROM sync_links WHERE local_id = $id AND service <> $tasks",
        r => (r.GetString(0), new SyncLink(
            r.Id(1), r.IsDBNull(2) ? null : r.Id(2), r.TextOrNull(3), r.GetBoolean(4), r.TextOrNull(5), r.TextOrNull(6))),
        ("$id", Sql.Key(id)), ("$tasks", SyncServices.Tasks));

    public static void Enqueue(SqliteTransaction transaction, string service, Guid id, DateTimeOffset now) => transaction.Run(
        """
        INSERT INTO sync_queue (service, local_id, version, changed_at)
        SELECT $service, $id, 1, $now
        WHERE EXISTS (SELECT 1 FROM sync_state WHERE service = $service)
            AND NOT EXISTS (SELECT 1 FROM sync_local_only WHERE service = $service AND local_id = $id)
        ON CONFLICT (service, local_id) DO UPDATE SET
            version = version + 1, changed_at = excluded.changed_at, attempts = 0, error = NULL
        """,
        ("$service", service), ("$id", Sql.Key(id)), ("$now", Sql.Text(now)));

    public static SyncState? State(SqliteTransaction transaction, string service) =>
        States(transaction).Find(s => s.Service == service);

    /// <summary>Eklenme sırasıyla; ana takvim ve liste önce.</summary>
    public static List<SyncState> States(SqliteTransaction transaction) => transaction.Rows(
        """
        SELECT service, account, resource, resource_name, cursor, full_at, synced_at, color FROM sync_state
        ORDER BY instr(service, ':') > 0, resource_name, service
        """,
        r => new SyncState(
            r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.TextOrNull(4), r.MomentOrNull(5), r.MomentOrNull(6))
        {
            Color = Enum.TryParse<EventColor>(r.TextOrNull(7), out var color) ? color : EventColor.Sage,
        });

    public static void SaveState(SqliteTransaction transaction, SyncState state) => transaction.Run(
        """
        INSERT OR REPLACE INTO sync_state (service, account, resource, resource_name, cursor, full_at, synced_at, color)
        VALUES ($service, $account, $resource, $name, $cursor, $full, $synced, $color)
        """,
        ("$color", state.Color.ToString()),
        ("$service", state.Service), ("$account", state.Account), ("$resource", state.Resource),
        ("$name", state.ResourceName), ("$cursor", state.Cursor),
        ("$full", state.FullAt is { } full ? Sql.Text(full) : null),
        ("$synced", state.SyncedAt is { } synced ? Sql.Text(synced) : null));

    public static List<SyncLink> Links(SqliteTransaction transaction, string service) => transaction.Rows(
        "SELECT local_id, parent_id, remote_id, is_sent, etag, base FROM sync_links WHERE service = $service",
        r => new SyncLink(
            r.Id(0), r.IsDBNull(1) ? null : r.Id(1), r.TextOrNull(2), r.GetBoolean(3), r.TextOrNull(4), r.TextOrNull(5)),
        ("$service", service));

    public static void SaveLink(SqliteTransaction transaction, string service, SyncLink link) => transaction.Run(
        """
        INSERT OR REPLACE INTO sync_links (service, local_id, parent_id, remote_id, is_sent, etag, base)
        VALUES ($service, $id, $parent, $remote, $sent, $etag, $base)
        """,
        ("$service", service), ("$id", Sql.Key(link.LocalId)),
        ("$parent", link.ParentId is { } parent ? Sql.Key(parent) : null),
        ("$remote", link.RemoteId), ("$sent", link.IsSent), ("$etag", link.Etag), ("$base", link.Base));

    /// <summary>Kaydın ve altındaki örneklerin ya da alt görevlerin eşini unutur.</summary>
    public static void DropLink(SqliteTransaction transaction, string service, Guid id) => transaction.Run(
        "DELETE FROM sync_links WHERE service = $service AND (local_id = $id OR parent_id = $id)",
        ("$service", service), ("$id", Sql.Key(id)));

    public static List<QueueItem> Queue(SqliteTransaction transaction, string service) => transaction.Rows(
        """
        SELECT local_id, version, changed_at, attempts, attempted_at, error FROM sync_queue
        WHERE service = $service ORDER BY changed_at, local_id
        """,
        r => new QueueItem(r.Id(0), r.GetInt64(1), r.MomentOrNull(2)!.Value, r.GetInt32(3), r.MomentOrNull(4), r.TextOrNull(5)),
        ("$service", service));

    public static void MarkAttempt(SqliteTransaction transaction, string service, Guid id, DateTimeOffset now) => transaction.Run(
        "UPDATE sync_queue SET attempts = attempts + 1, attempted_at = $now WHERE service = $service AND local_id = $id",
        ("$service", service), ("$id", Sql.Key(id)), ("$now", Sql.Text(now)));

    /// <summary>Gönderim sürerken kayıt yeniden değiştiyse sürüm artmıştır; o satır kuyrukta kalır.</summary>
    public static void Complete(SqliteTransaction transaction, string service, QueueItem item) => transaction.Run(
        "DELETE FROM sync_queue WHERE service = $service AND local_id = $id AND version = $version",
        ("$service", service), ("$id", Sql.Key(item.LocalId)), ("$version", item.Version));

    /// <summary>Google kalıcı olarak reddetti; kayıt yeniden değişene kadar gönderilmez.</summary>
    public static void MarkError(SqliteTransaction transaction, string service, QueueItem item, string error) => transaction.Run(
        "UPDATE sync_queue SET error = $error WHERE service = $service AND local_id = $id AND version = $version",
        ("$service", service), ("$id", Sql.Key(item.LocalId)), ("$version", item.Version), ("$error", error));

    public static void Dequeue(SqliteTransaction transaction, string service, Guid id) => transaction.Run(
        "DELETE FROM sync_queue WHERE service = $service AND local_id = $id",
        ("$service", service), ("$id", Sql.Key(id)));

    public static void KeepLocal(SqliteTransaction transaction, string service, Guid id) => transaction.Run(
        "INSERT OR IGNORE INTO sync_local_only (service, local_id) VALUES ($service, $id)",
        ("$service", service), ("$id", Sql.Key(id)));

    public static List<Guid> LocalOnly(SqliteTransaction transaction, string service) => transaction.Rows(
        "SELECT local_id FROM sync_local_only WHERE service = $service", r => r.Id(0), ("$service", service));

    /// <summary>Başka bir takvim ya da liste seçildi: eski eşler, kuyruk ve işaretler geçersizdir.</summary>
    public static void Forget(SqliteTransaction transaction, string service)
    {
        foreach (var table in new[] { "sync_state", "sync_links", "sync_queue", "sync_local_only" })
        {
            transaction.Run($"DELETE FROM {table} WHERE service = $service", ("$service", service));
        }
    }

    public static void AddNote(SqliteTransaction transaction, string service, DateTimeOffset now, string text)
    {
        transaction.Run(
            "INSERT INTO sync_notes (service, happened_at, text) VALUES ($service, $now, $text)",
            ("$service", service), ("$now", Sql.Text(now)), ("$text", text));
        transaction.Run(
            "DELETE FROM sync_notes WHERE id NOT IN (SELECT id FROM sync_notes ORDER BY id DESC LIMIT $kept)",
            ("$kept", KeptNotes));
    }

    public static List<SyncNote> Notes(SqliteTransaction transaction, string service) => transaction.Rows(
        "SELECT happened_at, text FROM sync_notes WHERE service = $service ORDER BY id DESC",
        r => new SyncNote(r.MomentOrNull(0)!.Value, r.GetString(1)),
        ("$service", service));
}
