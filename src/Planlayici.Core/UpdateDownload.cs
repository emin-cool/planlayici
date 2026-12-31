using System.Security.Cryptography;

namespace Planlayici.Core;

/// <summary>
/// Yeni sürümün Windows kurulum dosyasını indirir. Dosya, sürümle yayımlanan SHA-256 özetiyle aynı değilse
/// silinir ve çalıştırılmaz.
/// </summary>
public sealed class UpdateDownload(HttpClient http, string folder)
{
    public const string Installer = "Planlayici-Windows.exe";
    private const string Sums = "SHA256SUMS.txt";
    private const long LargestInstaller = 400L * 1024 * 1024;

    /// <param name="progress">0–1; boyut bilinmiyorsa hiç bildirilmez.</param>
    /// <returns>Denetlenmiş dosyanın yolu.</returns>
    /// <exception cref="HttpRequestException">İndirilemedi.</exception>
    /// <exception cref="InvalidDataException">İnen dosya yayımlanan dosya değil.</exception>
    public async Task<string> FetchAsync(Version version, IProgress<double>? progress, CancellationToken cancel)
    {
        var release = new Uri($"{ProjectPages.Source}/releases/download/v{version}/");
        var sums = await GetTextAsync(new Uri(release, Sums), cancel).ConfigureAwait(true);
        var expected = sums.Split('\n')
            .Select(line => line.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .FirstOrDefault(parts => parts.Length == 2 && parts[1].TrimStart('*') == Installer)?[0];
        if (expected is not { Length: 64 })
        {
            throw new InvalidDataException(Sums);
        }

        // Önceki sürümün indirilmiş kurulumu yer tutmasın.
        Directory.CreateDirectory(folder);
        foreach (var old in Directory.EnumerateFiles(folder, "Planlayici-*.exe*"))
        {
            File.Delete(old);
        }

        var path = Path.Combine(folder, $"Planlayici-{version}.exe");
        var temporary = path + ".indiriliyor";
        var actual = await SaveAsync(new Uri(release, Installer), temporary, progress, cancel).ConfigureAwait(true);
        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(temporary);
            throw new InvalidDataException(Installer);
        }

        File.Move(temporary, path, overwrite: true);
        return path;
    }

    private static HttpRequestMessage Request(Uri address)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Add("User-Agent", "Planlayici");
        return request;
    }

    private async Task<string> GetTextAsync(Uri address, CancellationToken cancel)
    {
        using var request = Request(address);
        try
        {
            using var response = await http.SendAsync(request, cancel).ConfigureAwait(true);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(true);
        }
        catch (TaskCanceledException e) when (!cancel.IsCancellationRequested)
        {
            throw new HttpRequestException(e.Message, e);
        }
    }

    private async Task<string> SaveAsync(Uri address, string path, IProgress<double>? progress, CancellationToken cancel)
    {
        using var request = Request(address);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(true);
            response.EnsureSuccessStatusCode();
            var length = response.Content.Headers.ContentLength;
            await using var source = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(true);
            await using var target = File.Create(path);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[128 * 1024];
            long total = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancel).ConfigureAwait(true)) > 0)
            {
                total += read;
                if (total > LargestInstaller)
                {
                    throw new InvalidDataException(Installer);
                }

                hash.AppendData(buffer, 0, read);
                await target.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(true);
                if (length > 0)
                {
                    progress?.Report(Math.Min(1, (double)total / length.Value));
                }
            }

            return Convert.ToHexString(hash.GetHashAndReset());
        }
        catch (Exception e) when (e is TaskCanceledException or IOException && !cancel.IsCancellationRequested)
        {
            throw new HttpRequestException(e.Message, e);
        }
    }
}
