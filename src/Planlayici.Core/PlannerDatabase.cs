using Microsoft.Data.Sqlite;

namespace Planlayici.Core;

/// <summary>Kullanıcıya gösterilebilecek veri hatası.</summary>
public sealed class PlannerDataException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Verinin diskteki yeri. Demo ile gerçek kayıtlar ayrı dosyalardadır.</summary>
public static class DataPaths
{
    /// <summary>Testlerin ve denemelerin gerçek veriye dokunmaması için başka bir klasör gösterir.</summary>
    public const string FolderArgument = "--veri-klasoru";

    public static string DatabaseFile(IReadOnlyList<string> arguments, bool isDemo)
    {
        for (var i = 0; i < arguments.Count - 1; i++)
        {
            if (string.Equals(arguments[i], FolderArgument, StringComparison.OrdinalIgnoreCase))
            {
                return Path.Combine(arguments[i + 1], "planlayici.db");
            }
        }

        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Planlayici");
        return Path.Combine(isDemo ? Path.Combine(folder, "demo") : folder, "planlayici.db");
    }
}

public static class PlannerDatabase
{
    /// <summary>
    /// Sırayla uygulanan geçişler; şema sürümü (user_version) uygulanan geçiş sayısıdır.
    /// Yayımlanmış bir geçişi değiştirme, sona yenisini ekle.
    /// </summary>
    internal static readonly IReadOnlyList<string> Migrations =
    [
        """
        CREATE TABLE events (
            id TEXT NOT NULL PRIMARY KEY,
            title TEXT NOT NULL CHECK (length(title) > 0),
            color TEXT NOT NULL,
            location TEXT,
            note TEXT,
            start_utc TEXT,
            end_utc TEXT,
            time_zone TEXT,
            start_date TEXT,
            end_date TEXT,
            repeat TEXT NOT NULL,
            repeat_until TEXT,
            series_id TEXT REFERENCES events (id) ON DELETE CASCADE,
            occurrence_date TEXT,
            UNIQUE (series_id, occurrence_date),
            CHECK ((series_id IS NULL) = (occurrence_date IS NULL)),
            CHECK (
                (start_utc IS NOT NULL AND end_utc IS NOT NULL AND time_zone IS NOT NULL
                    AND start_date IS NULL AND end_date IS NULL AND end_utc > start_utc)
                OR
                (start_utc IS NULL AND end_utc IS NULL AND time_zone IS NULL
                    AND start_date IS NOT NULL AND end_date IS NOT NULL AND end_date >= start_date))
        ) STRICT;

        CREATE TABLE skipped_occurrences (
            series_id TEXT NOT NULL REFERENCES events (id) ON DELETE CASCADE,
            occurrence_date TEXT NOT NULL,
            PRIMARY KEY (series_id, occurrence_date)
        ) STRICT, WITHOUT ROWID;
        """,
        """
        CREATE TABLE tasks (
            id TEXT NOT NULL PRIMARY KEY,
            title TEXT NOT NULL CHECK (length(title) > 0),
            is_done INTEGER NOT NULL CHECK (is_done IN (0, 1)),
            priority TEXT NOT NULL,
            due_date TEXT,
            note TEXT,
            position INTEGER NOT NULL
        ) STRICT;

        CREATE TABLE subtasks (
            id TEXT NOT NULL PRIMARY KEY,
            task_id TEXT NOT NULL REFERENCES tasks (id) ON DELETE CASCADE,
            title TEXT NOT NULL CHECK (length(title) > 0),
            is_done INTEGER NOT NULL CHECK (is_done IN (0, 1)),
            position INTEGER NOT NULL
        ) STRICT;

        ALTER TABLE events ADD COLUMN task_id TEXT REFERENCES tasks (id) ON DELETE SET NULL;
        """,
        """
        ALTER TABLE events ADD COLUMN rule TEXT;
        ALTER TABLE events ADD COLUMN reminder_minutes INTEGER CHECK (reminder_minutes >= 0);
        ALTER TABLE tasks ADD COLUMN planned_date TEXT;

        CREATE TABLE sent_reminders (
            event_key TEXT NOT NULL,
            start TEXT NOT NULL,
            PRIMARY KEY (event_key, start)
        ) STRICT, WITHOUT ROWID;

        CREATE TABLE sync_state (
            service TEXT NOT NULL PRIMARY KEY,
            account TEXT NOT NULL,
            resource TEXT NOT NULL,
            resource_name TEXT NOT NULL,
            cursor TEXT,
            full_at TEXT,
            synced_at TEXT
        ) STRICT;

        CREATE TABLE sync_links (
            service TEXT NOT NULL,
            local_id TEXT NOT NULL,
            parent_id TEXT,
            remote_id TEXT,
            is_sent INTEGER NOT NULL CHECK (is_sent IN (0, 1)),
            etag TEXT,
            base TEXT,
            PRIMARY KEY (service, local_id),
            UNIQUE (service, remote_id)
        ) STRICT;

        CREATE TABLE sync_queue (
            service TEXT NOT NULL,
            local_id TEXT NOT NULL,
            version INTEGER NOT NULL,
            changed_at TEXT NOT NULL,
            attempts INTEGER NOT NULL DEFAULT 0,
            attempted_at TEXT,
            error TEXT,
            PRIMARY KEY (service, local_id)
        ) STRICT;

        CREATE TABLE sync_local_only (
            service TEXT NOT NULL,
            local_id TEXT NOT NULL,
            PRIMARY KEY (service, local_id)
        ) STRICT, WITHOUT ROWID;

        CREATE TABLE sync_notes (
            id INTEGER PRIMARY KEY,
            service TEXT NOT NULL,
            happened_at TEXT NOT NULL,
            text TEXT NOT NULL
        ) STRICT;
        """,
        """
        ALTER TABLE events ADD COLUMN calendar TEXT;
        ALTER TABLE tasks ADD COLUMN repeat_rule TEXT;
        ALTER TABLE tasks ADD COLUMN completed_at TEXT;
        ALTER TABLE tasks ADD COLUMN repeated_from TEXT;
        ALTER TABLE sync_state ADD COLUMN color TEXT;

        CREATE TABLE snoozed_reminders (
            event_key TEXT NOT NULL,
            start TEXT NOT NULL,
            until TEXT NOT NULL,
            PRIMARY KEY (event_key, start)
        ) STRICT, WITHOUT ROWID;
        """,
    ];

    /// <summary>Dosyayı açar, gerekirse oluşturur ve şemayı günceller.</summary>
    /// <param name="path">Veritabanı dosyası; klasörü yoksa oluşturulur.</param>
    /// <param name="previousVersion">Açılmadan önceki şema sürümü; yeni dosyada 0.</param>
    public static SqliteConnection Open(string path, out int previousVersion) =>
        Open(path, Migrations, out previousVersion);

    internal static SqliteConnection Open(string path, IReadOnlyList<string> migrations, out int previousVersion)
    {
        SqliteConnection? connection = null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = path,
                ForeignKeys = true,
                Pooling = false,
                DefaultTimeout = 5,
            }.ToString());
            connection.Open();
            previousVersion = Migrate(connection, migrations);
            return connection;
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException)
        {
            connection?.Dispose();
            throw new PlannerDataException(L.F($"Kayıt dosyası açılamadı, dosyaya dokunulmadı:\n{path}"), e);
        }
        catch
        {
            connection?.Dispose();
            throw;
        }
    }

    /// <summary>Eksik geçişler tek işlemde uygulanır; biri başarısız olursa dosya eski sürümünde kalır.</summary>
    private static int Migrate(SqliteConnection connection, IReadOnlyList<string> migrations)
    {
        // Yazma kilidiyle başlar; aynı anda açılan ikinci pencere geçişi tekrarlayamaz.
        using var transaction = connection.BeginTransaction(deferred: false);
        var version = ReadVersion();
        if (version > migrations.Count)
        {
            throw new PlannerDataException(
                L.T("Kayıtlar Planlayıcı'nın daha yeni bir sürümüyle oluşturulmuş. Bu sürüm onları açamaz."));
        }

        if (version < migrations.Count)
        {
            foreach (var migration in migrations.Skip(version))
            {
                RunAll(migration);
            }

            RunAll($"PRAGMA user_version = {migrations.Count}");
        }

        transaction.Commit();
        return version;

        int ReadVersion()
        {
            using var command = Command("PRAGMA user_version");
            return Convert.ToInt32(command.ExecuteScalar());
        }

        void RunAll(string sql)
        {
            // Sonraki ifadelerin hatası ancak NextResult ile görünür; ExecuteScalar ilkinde durur.
            using var command = Command(sql);
            using var reader = command.ExecuteReader();
            while (reader.NextResult())
            {
            }
        }

        SqliteCommand Command(string sql)
        {
            var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            return command;
        }
    }
}
