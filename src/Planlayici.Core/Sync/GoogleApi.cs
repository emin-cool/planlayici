using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Planlayici.Core;

/// <summary>Google isteği kalıcı olarak reddetti; aynı isteği yinelemek sonucu değiştirmez.</summary>
internal sealed class GoogleApiException(HttpStatusCode status, string reason) : Exception($"{(int)status} {reason}")
{
    public HttpStatusCode Status { get; } = status;

    public string Reason { get; } = reason;

    public bool IsGone => Status is HttpStatusCode.NotFound or HttpStatusCode.Gone;
}

/// <summary>Şu an ulaşılamıyor; kuyruk bekler ve sonra yeniden denenir.</summary>
internal sealed class GoogleUnavailableException(bool isOffline, Exception? cause = null)
    : Exception(isOffline ? L.T("Bağlantı yok") : L.T("Google yoğun"), cause)
{
    public bool IsOffline { get; } = isOffline;
}

/// <summary>Oturum bitmiş ya da izin geri alınmış; kullanıcı yeniden giriş yapmalı.</summary>
public sealed class GoogleSignInException(string message) : Exception(message);

/// <summary>Kimlik doğrulamalı JSON istekleri; 401'de bir kez yeniler, yoğunlukta artan aralıkla bekler.</summary>
/// <param name="token">Erişim anahtarı verir; doğru değeri gelirse eldekini kullanmadan yeniler.</param>
internal sealed class GoogleApi(
    HttpClient http,
    Func<bool, CancellationToken, Task<string>> token,
    Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    private const int Attempts = 4;
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(60);
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    /// <param name="isRepeatable">
    /// Yanlışsa istek, işlenmiş olabileceği hatalarda yinelenmez. Yinelemek Google'da ikinci bir kayıt açabilir.
    /// </param>
    public async Task<JsonObject> SendAsync(
        HttpMethod method, string url, CancellationToken cancel,
        JsonObject? body = null, string? etag = null, bool isRepeatable = true)
    {
        var refreshed = false;
        for (var attempt = 1; ; attempt++)
        {
            var accessToken = await token(false, cancel);
            HttpStatusCode status;
            string content;
            TimeSpan? asked;
            try
            {
                using var request = new HttpRequestMessage(method, url);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                if (etag is not null)
                {
                    request.Headers.TryAddWithoutValidation("If-Match", etag);
                }

                if (body is not null)
                {
                    request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
                }

                using var response = await http.SendAsync(request, cancel);
                status = response.StatusCode;
                content = await response.Content.ReadAsStringAsync(cancel);
                asked = response.Headers.RetryAfter?.Delta;
            }
            catch (Exception e) when (e is HttpRequestException or IOException
                || (e is OperationCanceledException && !cancel.IsCancellationRequested))
            {
                throw new GoogleUnavailableException(isOffline: true, e);
            }

            if ((int)status is >= 200 and < 300)
            {
                return content.Length == 0 ? [] : Parse(content) ?? throw new GoogleUnavailableException(isOffline: false);
            }

            if (status == HttpStatusCode.Unauthorized && !refreshed)
            {
                refreshed = true;
                await token(true, cancel);
                attempt--;
                continue;
            }

            var reason = ReasonOf(content);
            if (status == HttpStatusCode.Unauthorized)
            {
                throw new GoogleSignInException(L.T("Google oturumu kabul etmedi. Yeniden giriş yap."));
            }

            var isRejectedForNow = status == HttpStatusCode.TooManyRequests
                || (status == HttpStatusCode.Forbidden && reason is
                    "rateLimitExceeded" or "userRateLimitExceeded" or "quotaExceeded" or "RATE_LIMIT_EXCEEDED");
            if (!isRejectedForNow && (int)status < 500)
            {
                throw new GoogleApiException(status, reason);
            }

            if (attempt >= Attempts || (!isRejectedForNow && !isRepeatable))
            {
                throw new GoogleUnavailableException(isOffline: false);
            }

            var backoff = TimeSpan.FromSeconds(Math.Pow(2, attempt - 1) + Random.Shared.NextDouble());
            var wait = asked > backoff ? asked.Value : backoff;
            await _delay(wait < LongestWait ? wait : LongestWait, cancel);
        }
    }

    /// <summary>Sayfaları sonuna kadar okur; son sayfayı da verir.</summary>
    public async Task<(List<JsonObject> Items, JsonObject Last)> ListAsync(string url, CancellationToken cancel)
    {
        var items = new List<JsonObject>();
        string? page = null;
        while (true)
        {
            var separator = url.Contains('?') ? '&' : '?';
            var result = await SendAsync(
                HttpMethod.Get, page is null ? url : $"{url}{separator}pageToken={Uri.EscapeDataString(page)}", cancel);
            items.AddRange((result["items"] as JsonArray ?? []).OfType<JsonObject>());
            page = result.Text("nextPageToken");
            if (string.IsNullOrEmpty(page))
            {
                return (items, result);
            }
        }
    }

    private static JsonObject? Parse(string content)
    {
        try
        {
            return JsonNode.Parse(content) as JsonObject;
        }
        catch (JsonException)
        {
            return null; // Araya giren bir oturum açma sayfası olabilir.
        }
    }

    private static string ReasonOf(string content)
    {
        var error = Parse(content)?["error"] as JsonObject;
        return (error?["errors"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault()?.Text("reason")
            ?? error?.Text("status")
            ?? "";
    }
}

internal static class JsonText
{
    public static string? Text(this JsonObject item, string name) =>
        item[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public static bool Flag(this JsonObject item, string name) =>
        item[name] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;
}
