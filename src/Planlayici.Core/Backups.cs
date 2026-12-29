using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Planlayici.Core;

/// <summary>
/// Kayıt dosyasının yedekleri. Her gün ilk açılışta bir yedek alınır ve son <see cref="Kept"/> gün saklanır.
/// Google izinleri yedeğe girmez; onlar ayrı ve şifreli durur.
/// </summary>
public sealed class Backups(string dataFile)
{
    public const int Kept = 14;

    private const string DailyPrefix = "gunluk-";

    public string Folder { get; } = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dataFile))!, "yedek");

    private string Pending => dataFile + ".geri-yukle";

    /// <summary>Yedek alınamaması uygulamayı durdurmaz; false döner.</summary>
    public bool TakeDaily(SqliteConnection connection, DateOnly today)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, $"{DailyPrefix}{today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.db");
            if (!File.Exists(path))
            {
                Copy(connection, path);
            }

            foreach (var old in Directory.GetFiles(Folder, DailyPrefix + "*.db").OrderDescending(StringComparer.Ordinal).Skip(Kept))
            {
                File.Delete(old);
            }

            return true;
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <exception cref="PlannerDataException">Yazılamadı.</exception>
    public static void Save(SqliteConnection connection, string path)
    {
        try
        {
            Copy(connection, path);
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException)
        {
            throw new PlannerDataException(L.T("Yedek yazılamadı. Başka bir klasör dene."), e);
        }
    }

    /// <summary>Yedeği denetler ve sıradaki açılışa hazırlar; açık kayıtlar o zamana kadar değişmez.</summary>
    /// <exception cref="PlannerDataException">Dosya yedek değil ya da okunamıyor.</exception>
    public void PrepareRestore(string path)
    {
        try
        {
            File.Copy(path, Pending, overwrite: true);
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Pending, Mode = SqliteOpenMode.ReadOnly, Pooling = false,
            }.ToString());
            connection.Open();
            var version = Convert.ToInt32(Ask("PRAGMA user_version"), CultureInfo.InvariantCulture);
            if (version >= 1 && version <= PlannerDatabase.Migrations.Count
                && Ask("PRAGMA quick_check") is "ok"
                && Ask("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name IN ('events', 'tasks')") is 2L)
            {
                return;
            }

            object? Ask(string sql)
            {
                using var command = connection.CreateCommand();
                command.CommandText = sql;
                return command.ExecuteScalar();
            }
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException)
        {
            CancelRestore();
            throw new PlannerDataException(L.T("Bu dosya bir Planlayıcı yedeği değil ya da okunamıyor."), e);
        }

        CancelRestore();
        throw new PlannerDataException(L.T("Bu dosya bir Planlayıcı yedeği değil ya da okunamıyor."));
    }

    public void CancelRestore() => File.Delete(Pending);

    /// <summary>
    /// Kayıt dosyası açılmadan önce çağrılır. Eski dosya silinmez, yedek klasörüne taşınır.
    /// </summary>
    /// <exception cref="PlannerDataException">Taşınamadı; eski kayıtlar yerinde.</exception>
    public bool ApplyRestore(DateTimeOffset now)
    {
        if (!File.Exists(Pending))
        {
            return false;
        }

        var moved = new List<(string From, string To)>();
        try
        {
            Directory.CreateDirectory(Folder);
            var kept = Path.Combine(Folder, $"geri-yukleme-oncesi-{now.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.db");
            foreach (var suffix in new[] { "", "-journal", "-wal", "-shm" })
            {
                if (File.Exists(dataFile + suffix))
                {
                    File.Move(dataFile + suffix, kept + suffix);
                    moved.Add((dataFile + suffix, kept + suffix));
                }
            }

            File.Move(Pending, dataFile);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Yarım kalmasın: eski kayıtlar yerine döner.
            moved.ForEach(m => File.Move(m.To, m.From));
            throw new PlannerDataException(L.T("Yedek geri yüklenemedi. Kayıtların olduğu gibi duruyor; uygulamayı yeniden aç."), e);
        }
    }

    /// <summary>Tek ve tutarlı dosya; yarım kalırsa hedefte bozuk yedek kalmaz.</summary>
    private static void Copy(SqliteConnection connection, string path)
    {
        var temporary = path + ".yeni";
        File.Delete(temporary);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "VACUUM INTO $path";
            command.Parameters.AddWithValue("$path", temporary);
            command.ExecuteNonQuery();
        }

        File.Move(temporary, path, overwrite: true);
    }
}
