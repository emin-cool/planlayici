using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using SQLitePCL;

namespace Planlayici.Core;

/// <summary>Windows'ta winsqlite3.dll, macOS'ta sistemin libsqlite3 kitaplığı kullanılır.</summary>
internal static class SqliteEngine
{
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255", Justification = "İlk bağlantıdan önce bir kez seçilmeli; her giriş noktasında çağırmak unutulabilir.")]
    internal static void Choose() => raw.SetProvider(
        OperatingSystem.IsWindows() ? new SQLite3Provider_winsqlite3() : new SQLite3Provider_sqlite3());
}
