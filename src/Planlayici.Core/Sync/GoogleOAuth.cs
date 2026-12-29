using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Planlayici.Core;

/// <summary>Kullanıcının Google Cloud'dan indirdiği "Desktop app" istemcisi.</summary>
public sealed record OAuthClient(string Id, string Secret)
{
    /// <summary>Adresler dosyadan okunmaz; değiştirilmiş bir dosya girişi başka yere yönlendiremesin.</summary>
    /// <exception cref="FormatException">Dosya bu türden değil; ileti kullanıcıya gösterilebilir.</exception>
    public static OAuthClient Parse(string json)
    {
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            root = null;
        }

        if (root?["web"] is not null)
        {
            throw new FormatException(L.T("Bu dosya “Web application” türünde. Google Cloud'da “Desktop app” türünde istemci oluştur."));
        }

        return root?["installed"] is JsonObject installed
            && installed.Text("client_id") is { Length: > 0 } id
            && installed.Text("client_secret") is { Length: > 0 } secret
                ? new OAuthClient(id, secret)
                : throw new FormatException(L.T("Bu, Google Cloud'dan indirilen istemci dosyası değil. “Desktop app” istemcisinin JSON dosyasını seç."));
    }
}

/// <summary>Bir hizmet için verilen izin.</summary>
internal sealed record GoogleGrant(string RefreshToken, string AccessToken, DateTimeOffset ExpiresAt);

/// <summary>Diske yazılmadan önce Windows kullanıcısına bağlı şifreleme.</summary>
public interface ISecretProtector
{
    byte[] Protect(byte[] data);

    /// <exception cref="CryptographicException">Başka kullanıcının ya da bozuk veri.</exception>
    byte[] Unprotect(byte[] data);
}

/// <summary>İstemci bilgisini ve izinleri şifreli dosyalarda tutar.</summary>
public sealed class SecretStore(string folder, ISecretProtector protector)
{
    private const string ClientName = "istemci";

    public OAuthClient? LoadClient() => Load<OAuthClient>(ClientName);

    public void SaveClient(OAuthClient client) => Save(ClientName, client);

    internal GoogleGrant? LoadGrant(string service) => Load<GoogleGrant>(service);

    internal void SaveGrant(string service, GoogleGrant grant) => Save(service, grant);

    internal void DeleteGrant(string service) => File.Delete(PathOf(service));

    private string PathOf(string name) => Path.Combine(folder, name + ".bin");

    private T? Load<T>(string name)
        where T : class
    {
        try
        {
            return File.Exists(PathOf(name))
                ? JsonSerializer.Deserialize<T>(protector.Unprotect(File.ReadAllBytes(PathOf(name))))
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            return null; // Okunamayan izin yok sayılır; kullanıcı yeniden bağlanır.
        }
    }

    private void Save<T>(string name, T value)
    {
        Directory.CreateDirectory(folder);
        var temporary = PathOf(name) + ".yeni";
        File.WriteAllBytes(temporary, protector.Protect(JsonSerializer.SerializeToUtf8Bytes(value)));
        File.Move(temporary, PathOf(name), overwrite: true);
    }
}

/// <summary>Kurulu uygulama akışı: sistem tarayıcısı, PKCE ve yalnız bu bilgisayarı dinleyen geçici adres.</summary>
/// <param name="openBrowser">Giriş sayfasını kullanıcının tarayıcısında açar.</param>
internal sealed class GoogleOAuth(HttpClient http, Action<Uri> openBrowser, TimeProvider clock)
{
    private const string AuthorizeUrl = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenUrl = "https://oauth2.googleapis.com/token";
    private const string RevokeUrl = "https://oauth2.googleapis.com/revoke";
    private const int LongestRequest = 16 * 1024;

    /// <exception cref="GoogleSignInException">Kullanıcı reddetti ya da izin eksik; ileti gösterilebilir.</exception>
    /// <exception cref="OperationCanceledException">Giriş uygulamadan iptal edildi.</exception>
    public async Task<GoogleGrant> SignInAsync(OAuthClient client, IReadOnlyList<string> scopes, CancellationToken cancel)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var redirect = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
        var (verifier, state) = (RandomText(), RandomText());
        openBrowser(new Uri(AuthorizeUrl + "?" + Form(
            ("client_id", client.Id),
            ("redirect_uri", redirect),
            ("response_type", "code"),
            ("scope", string.Join(' ', scopes)),
            ("code_challenge", Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))),
            ("code_challenge_method", "S256"),
            ("state", state))));

        var code = await WaitForCodeAsync(listener, state, cancel);
        var answer = await PostAsync(TokenUrl, cancel,
            ("client_id", client.Id), ("client_secret", client.Secret), ("code", code),
            ("code_verifier", verifier), ("grant_type", "authorization_code"), ("redirect_uri", redirect));
        var granted = (answer.Text("scope") ?? "").Split(' ');
        if (!scopes.All(granted.Contains))
        {
            throw new GoogleSignInException(L.T("İzinlerin hepsi verilmedi. Yeniden bağlan ve izin kutularının tümünü işaretle."));
        }

        return ReadGrant(answer, null);
    }

    /// <exception cref="GoogleSignInException">İzin geri alınmış ya da süresi dolmuş.</exception>
    public async Task<GoogleGrant> RefreshAsync(OAuthClient client, GoogleGrant grant, CancellationToken cancel) => ReadGrant(
        await PostAsync(TokenUrl, cancel,
            ("client_id", client.Id), ("client_secret", client.Secret),
            ("refresh_token", grant.RefreshToken), ("grant_type", "refresh_token")),
        grant.RefreshToken);

    public Task RevokeAsync(GoogleGrant grant, CancellationToken cancel) =>
        PostAsync(RevokeUrl, cancel, ("token", grant.RefreshToken));

    private static async Task<string> WaitForCodeAsync(TcpListener listener, string state, CancellationToken cancel)
    {
        while (true)
        {
            using var connection = await listener.AcceptTcpClientAsync(cancel);
            string line;
            try
            {
                line = await ReadRequestLineAsync(connection.GetStream(), cancel);
            }
            catch (IOException)
            {
                continue;
            }

            // Tarayıcı simge gibi başka şeyler de isteyebilir; yalnız bizim durum değerimizi taşıyan sayılır.
            var query = ReadQuery(line);
            var isOurs = CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(query.GetValueOrDefault("state", "")), Encoding.UTF8.GetBytes(state));
            var code = isOurs ? query.GetValueOrDefault("code") : null;
            var error = isOurs ? query.GetValueOrDefault("error") : null;
            await AnswerAsync(connection.GetStream(), code is not null, error is not null, cancel);
            if (code is not null)
            {
                return code;
            }

            if (error is not null)
            {
                throw new GoogleSignInException(error == "access_denied"
                    ? L.T("Google'da izin verilmedi.")
                    : L.F($"Google girişi tamamlanamadı ({error})."));
            }
        }
    }

    private static async Task<string> ReadRequestLineAsync(NetworkStream stream, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(5));
        var buffer = new byte[LongestRequest];
        var length = 0;
        try
        {
            while (length < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(length), limit.Token);
                length += read;
                var text = Encoding.ASCII.GetString(buffer, 0, length);
                if (read == 0 || text.Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    return text.Split("\r\n")[0];
                }
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            // Boş bekleyen bağlantı girişi kilitlemesin.
        }

        return "";
    }

    private static Dictionary<string, string> ReadQuery(string requestLine)
    {
        var parts = requestLine.Split(' ');
        var target = parts is ["GET", var path, ..] ? path : "";
        var start = target.IndexOf('?');
        var result = new Dictionary<string, string>();
        foreach (var pair in (start < 0 ? "" : target[(start + 1)..]).Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var split = pair.Split('=', 2);
            result[WebUtility.UrlDecode(split[0])] = split.Length == 2 ? WebUtility.UrlDecode(split[1]) : "";
        }

        return result;
    }

    private static async Task AnswerAsync(NetworkStream stream, bool isDone, bool isRefused, CancellationToken cancel)
    {
        var text = isDone ? L.T("Giriş alındı. Bu sekmeyi kapatıp Planlayıcı'ya dönebilirsin.")
            : isRefused ? L.T("Giriş tamamlanmadı. Planlayıcı'ya dönüp yeniden deneyebilirsin.")
            : L.T("Bu sayfa kullanılmıyor.");
        var body = Encoding.UTF8.GetBytes(
            $"<!doctype html><html lang=\"{L.Culture.TwoLetterISOLanguageName}\"><meta charset=\"utf-8\"><title>{L.T("Planlayıcı")}</title><p style=\"font:18px 'Segoe UI';margin:48px\">{text}</p></html>");
        var head = $"HTTP/1.1 {(isDone || isRefused ? "200 OK" : "404 Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\n"
            + $"Content-Length: {body.Length}\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n";
        try
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancel);
            await stream.WriteAsync(body, cancel);
        }
        catch (IOException)
        {
            // Sekme kapanmış; giriş yine de geçerli.
        }
    }

    private async Task<JsonObject> PostAsync(string url, CancellationToken cancel, params (string, string)[] values)
    {
        HttpResponseMessage response;
        string content;
        try
        {
            using var body = new StringContent(Form(values), Encoding.UTF8, "application/x-www-form-urlencoded");
            response = await http.PostAsync(url, body, cancel);
            content = await response.Content.ReadAsStringAsync(cancel);
        }
        catch (Exception e) when (e is HttpRequestException or IOException
            || (e is OperationCanceledException && !cancel.IsCancellationRequested))
        {
            throw new GoogleUnavailableException(isOffline: true, e);
        }

        using (response)
        {
            JsonObject? answer;
            try
            {
                answer = content.Length == 0 ? [] : JsonNode.Parse(content) as JsonObject;
            }
            catch (JsonException)
            {
                answer = null;
            }

            if (response.IsSuccessStatusCode && answer is not null)
            {
                return answer;
            }

            if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests || answer is null)
            {
                throw new GoogleUnavailableException(isOffline: false);
            }

            throw new GoogleSignInException(answer.Text("error") switch
            {
                "invalid_grant" => L.T("Google izni sona ermiş ya da geri alınmış. Yeniden giriş yap."),
                "invalid_client" or "unauthorized_client" =>
                    L.T("Google istemci dosyasını kabul etmedi. “Desktop app” istemcisinin dosyasını yeniden seç."),
                var other => L.F($"Google girişi tamamlanamadı ({other})."),
            });
        }
    }

    private GoogleGrant ReadGrant(JsonObject answer, string? knownRefresh)
    {
        var refresh = answer.Text("refresh_token") ?? knownRefresh;
        var seconds = answer["expires_in"] is JsonValue value && value.TryGetValue<int>(out var number) ? number : 0;
        return refresh is not null && answer.Text("access_token") is { } access
            ? new GoogleGrant(refresh, access, clock.GetUtcNow().AddSeconds(seconds))
            : throw new GoogleSignInException(L.T("Google eksik yanıt verdi. Yeniden giriş yap."));
    }

    private static string RandomText() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Form(params (string Name, string Value)[] values) =>
        string.Join('&', values.Select(v => $"{v.Name}={Uri.EscapeDataString(v.Value)}"));
}
