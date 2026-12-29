using System.IO;
using Microsoft.Data.Sqlite;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Test bitince silinen geçici veritabanı; kullanıcının dosyasına dokunulmaz.</summary>
internal sealed class TempDatabase : IDisposable
{
    private readonly List<SqliteConnection> _open = [];

    public string Folder { get; } = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(), $"planlayici-{Guid.NewGuid():N}");

    public string Path => System.IO.Path.Combine(Folder, "planlayici.db");

    public PlannerData Open(TimeProvider? clock = null)
    {
        var connection = PlannerDatabase.Open(Path, out _);
        _open.Add(connection);
        return new PlannerData(connection, clock);
    }

    public void CloseAll()
    {
        _open.ForEach(c => c.Dispose());
        _open.Clear();
    }

    public void Dispose()
    {
        CloseAll();
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }
}
