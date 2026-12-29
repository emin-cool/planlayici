using System.Text.Json;
using System.Text.Json.Nodes;

namespace Planlayici.Core;

/// <summary>Projenin herkese açık adresleri.</summary>
public static class ProjectPages
{
    public static readonly Uri Source = new("https://github.com/emin-cool/planlayici");

    public static readonly Uri Download = new("https://github.com/emin-cool/planlayici/releases/latest");
}

/// <summary>
/// Yeni sürüm var mı? Yalnız kullanıcı istediğinde sorulur; istekte kullanıcıya ait hiçbir bilgi yoktur.
/// </summary>
public sealed class UpdateCheck(HttpClient http, Version current)
{
    private static readonly Uri Latest = new("https://api.github.com/repos/emin-cool/planlayici/releases/latest");

    public Version Current { get; } = new(current.Major, current.Minor, Math.Max(0, current.Build));

    /// <summary>Daha yeni sürüm yoksa null.</summary>
    /// <exception cref="HttpRequestException">Yanıt alınamadı ya da anlaşılmadı.</exception>
    public async Task<Version?> FindNewerAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Latest);
        request.Headers.Add("User-Agent", "Planlayici");
        request.Headers.Add("Accept", "application/vnd.github+json");
        try
        {
            using var response = await http.SendAsync(request).ConfigureAwait(true);
            response.EnsureSuccessStatusCode();
            var release = JsonNode.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(true));
            return Version.TryParse(release?["tag_name"]?.ToString().TrimStart('v'), out var found) && found > Current ? found : null;
        }
        catch (Exception e) when (e is TaskCanceledException or JsonException or InvalidOperationException)
        {
            throw new HttpRequestException(e.Message, e);
        }
    }
}
