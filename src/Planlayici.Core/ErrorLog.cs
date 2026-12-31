using System.Globalization;
using System.Text;

namespace Planlayici.Core;

/// <summary>
/// Beklenmeyen hataların yerel kaydı. Hiçbir yere gönderilmez; kullanıcı isterse kendisi paylaşır. Etkinlik ve
/// görev metni yazılmaz: yalnız sürüm, sistem, hatanın türü ve kodun neresinde olduğu.
/// </summary>
public sealed class ErrorLog(string folder, Version version, TimeProvider clock)
{
    private const long LargestFile = 512 * 1024;
    private readonly Lock _lock = new();

    public string Folder { get; } = folder;

    public string FilePath => Path.Combine(Folder, "hatalar.txt");

    public bool HasEntries => File.Exists(FilePath);

    /// <summary>Kaydedilemezse sessizce geçer; hata kaydı uygulamayı ayrıca bozmamalı.</summary>
    /// <param name="where">Hatanın yakalandığı yer: "arayüz", "arka plan".</param>
    public void Write(Exception problem, string where)
    {
        var text = new StringBuilder()
            .Append(clock.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture))
            .Append(CultureInfo.InvariantCulture, $" | {version} | {Environment.OSVersion.VersionString} | {where}\n");
        for (var e = problem; e is not null; e = e.InnerException)
        {
            // İleti, kullanıcının yazdığı metni ya da dosya yolunu taşıyabilir; tür ve kod yeri tanı için yeter.
            text.Append(CultureInfo.InvariantCulture, $"{e.GetType().FullName} (0x{e.HResult:X8})\n{e.StackTrace}\n");
        }

        text.Append('\n');
        try
        {
            lock (_lock)
            {
                Directory.CreateDirectory(Folder);
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > LargestFile)
                {
                    File.Move(FilePath, Path.Combine(Folder, "hatalar-eski.txt"), overwrite: true);
                }

                File.AppendAllText(FilePath, text.ToString());
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
