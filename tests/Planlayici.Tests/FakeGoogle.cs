using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using Planlayici.Core;

namespace Planlayici.Tests;

/// <summary>
/// Google Calendar, Tasks ve OAuth'un belgelenen davranışını bellekte taklit eder. Ağa çıkmaz; gerçek
/// hizmetin bu davranışa uyduğunu kanıtlamaz.
/// </summary>
internal sealed class FakeGoogle(FixedClock clock, string calendar = FakeGoogle.Calendar) : HttpMessageHandler
{
    public const string Calendar = "ben@example.test";
    public const string List = "liste1";

    /// <summary>Aynı hesaptaki ikinci takvim.</summary>
    public const string Lessons = "ders";

    private FakeGoogle? _lessons;
    private long _version;
    private int _nextId;

    /// <summary>Uzak kayıtlar. "_v" değişiklik sırasıdır ve istemciye gönderilmez.</summary>
    public Dictionary<string, JsonObject> Events { get; } = [];

    /// <summary>İkinci takvimin etkinlikleri; işaretleri ana takvimden ayrıdır.</summary>
    public FakeGoogle Second => _lessons ??= new FakeGoogle(clock, Lessons);

    public Dictionary<string, JsonObject> Tasks { get; } = [];

    public List<string> Log { get; } = [];

    /// <summary>Sıradaki istek için araya girer; null dönerse istek normal işlenir.</summary>
    public Func<HttpRequestMessage, HttpStatusCode?>? Fault { get; set; }

    /// <summary>İstek işlenir ama yanıt yolda kaybolur.</summary>
    public Func<HttpRequestMessage, bool>? LoseAnswer { get; set; }

    /// <summary>İstek yanıtlanmadan hemen önce; kullanıcının ya da başka cihazın araya girmesi.</summary>
    public Action<HttpRequestMessage>? Before { get; set; }

    public string ErrorReason { get; set; } = "backendError";

    public bool IsOffline { get; set; }

    public int PageSize { get; set; } = 1000;

    /// <summary>Bundan eski takvim işaretleri 410 alır.</summary>
    public long OldestCursor { get; set; }

    public string AccessToken { get; set; } = "erisim-1";

    public string? RefreshError { get; set; }

    public string? GrantedScopes { get; set; }

    public Dictionary<string, string> LastForm { get; private set; } = [];

    public IEnumerable<JsonObject> LiveEvents => Events.Values.Where(e => Text(e, "status") != "cancelled");

    public IEnumerable<JsonObject> LiveTasks => Tasks.Values.Where(t => t["deleted"] is null);

    public JsonObject AddEvent(string id, string title, string start, string end, string? rule = null, string zone = "Europe/Istanbul")
    {
        var isAllDay = start.Length == 10;
        JsonObject At(string value) => isAllDay
            ? new JsonObject { ["date"] = value }
            : new JsonObject { ["dateTime"] = value, ["timeZone"] = zone };
        var item = new JsonObject { ["id"] = id, ["status"] = "confirmed", ["summary"] = title, ["start"] = At(start), ["end"] = At(end) };
        if (rule is not null)
        {
            item["recurrence"] = new JsonArray(rule.Split('\n').Select(r => (JsonNode)r).ToArray());
        }

        Events[id] = item;
        return Touch(item);
    }

    public JsonObject AddTask(string id, string title, string? parent = null, string? due = null, string status = "needsAction")
    {
        var item = new JsonObject
        {
            ["id"] = id,
            ["title"] = title,
            ["status"] = status,
            ["position"] = (Tasks.Count + 1).ToString("D20", CultureInfo.InvariantCulture),
        };
        if (parent is not null)
        {
            item["parent"] = parent;
        }

        if (due is not null)
        {
            item["due"] = $"{due}T00:00:00.000Z";
        }

        Tasks[id] = item;
        return Touch(item);
    }

    /// <summary>Kaydı başka bir cihazdan değiştirir.</summary>
    public void Edit(JsonObject item, string field, JsonNode? value)
    {
        item[field] = value;
        Touch(item);
    }

    public void DeleteEvent(string id)
    {
        Events[id] = new JsonObject { ["id"] = id, ["status"] = "cancelled" };
        Touch(Events[id]);
    }

    /// <summary>Serinin tek örneğini başka cihazdan değiştirir ya da iptal eder.</summary>
    public JsonObject EditInstance(string seriesId, string originalStart, Action<JsonObject> edit)
    {
        var instance = Instances(Events[seriesId]).Single(i => StartText(i, "originalStartTime") == originalStart);
        edit(instance);
        if (Text(instance, "status") == "cancelled")
        {
            instance = new JsonObject
            {
                ["id"] = Text(instance, "id"),
                ["status"] = "cancelled",
                ["recurringEventId"] = seriesId,
                ["originalStartTime"] = instance["originalStartTime"]!.DeepClone(),
            };
        }

        Events[Text(instance, "id")!] = instance;
        return Touch(instance);
    }

    public static string? Text(JsonObject item, string name) => (string?)item[name];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        var uri = request.RequestUri!;
        Log.Add($"{request.Method} {uri.AbsolutePath}{uri.Query}");
        Before?.Invoke(request);
        if (IsOffline)
        {
            throw new HttpRequestException("çevrimdışı");
        }

        if (Fault?.Invoke(request) is { } fault)
        {
            return Error(fault, ErrorReason);
        }

        var content = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancel);
        var answer = uri.Host == "oauth2.googleapis.com" ? Token(uri, content)
            : request.Headers.Authorization?.Parameter != AccessToken ? Error(HttpStatusCode.Unauthorized, "authError")
            : uri.Host == "tasks.googleapis.com" ? HandleTasks(request, content)
            : HandleCalendar(request, content);
        return LoseAnswer?.Invoke(request) == true ? throw new HttpRequestException("yanıt kayboldu") : answer;
    }

    private HttpResponseMessage Token(Uri uri, string content)
    {
        var form = HttpUtility.ParseQueryString(content);
        LastForm = form.AllKeys.ToDictionary(k => k!, k => form[k]!);
        if (uri.AbsolutePath == "/revoke")
        {
            return Json([]);
        }

        if (RefreshError is not null)
        {
            return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent($"{{\"error\":\"{RefreshError}\"}}") };
        }

        AccessToken = $"erisim-{++_nextId + 100}";
        var answer = new JsonObject { ["access_token"] = AccessToken, ["expires_in"] = 3600, ["scope"] = GrantedScopes };
        if (form["grant_type"] == "authorization_code")
        {
            answer["refresh_token"] = "yenileme";
        }

        return Json(answer);
    }

    private HttpResponseMessage HandleCalendar(HttpRequestMessage request, string content, FakeGoogle? main = null)
    {
        var query = HttpUtility.ParseQueryString(request.RequestUri!.Query);
        var path = Uri.UnescapeDataString(request.RequestUri.AbsolutePath).Replace("/calendar/v3/", "").Split('/');
        if (path[0] == "users")
        {
            return Json(new JsonObject
            {
                ["items"] = new JsonArray(
                    new JsonObject { ["id"] = "ders", ["summary"] = "Dersler", ["accessRole"] = "owner" },
                    new JsonObject { ["id"] = Calendar, ["summary"] = "Benim", ["accessRole"] = "owner", ["primary"] = true },
                    new JsonObject { ["id"] = "tatil", ["summary"] = "Tatiller", ["accessRole"] = "reader" }),
            });
        }

        if (path[1] != calendar)
        {
            return path[1] == Lessons && calendar == Calendar
                ? Second.HandleCalendar(request, content, this)
                : Error(HttpStatusCode.NotFound, "notFound");
        }

        var id = path.Length > 3 ? path[3] : null;
        if (path.Length > 4 && path[4] == "move")
        {
            // Kimlik korunur; eski takvimde silinmiş, yenisinde yeni görünür.
            var target = query["destination"] == Lessons ? Second : query["destination"] == Calendar ? main : null;
            if (target is null || Events.GetValueOrDefault(id!) is not { } moving || Text(moving, "status") == "cancelled")
            {
                return Error(HttpStatusCode.NotFound, "notFound");
            }

            target.Events[id!] = (JsonObject)moving.DeepClone();
            DeleteEvent(id!);
            return Json(Public(target.Touch(target.Events[id!])));
        }

        var body = content.Length == 0 ? [] : JsonNode.Parse(content)!.AsObject();
        if (id is null)
        {
            return request.Method == HttpMethod.Post ? Insert(body) : ListEvents(query);
        }

        var item = Events.GetValueOrDefault(id) ?? FindInstance(id);
        if (item is null)
        {
            return Error(HttpStatusCode.NotFound, "notFound");
        }

        if (path.Length > 4)
        {
            var wanted = query["originalStart"];
            return Json(new JsonObject
            {
                ["items"] = Items(Instances(item).Where(i => wanted is null
                    ? InRange(i, query["timeMin"]!, query["timeMax"]!)
                    : StartText(i, "originalStartTime") == wanted)),
            });
        }

        if (request.Method == HttpMethod.Get)
        {
            return Json(Public(item));
        }

        if (request.Headers.TryGetValues("If-Match", out var expected) && expected.Single() != Text(item, "etag"))
        {
            return Error(HttpStatusCode.PreconditionFailed, "conditionNotMet");
        }

        if (request.Method == HttpMethod.Delete)
        {
            if (Text(item, "status") == "cancelled")
            {
                return Error(HttpStatusCode.Gone, "deleted");
            }

            DeleteEvent(id);
            return new HttpResponseMessage(HttpStatusCode.NoContent) { Content = new StringContent("") };
        }

        Merge(item, body);
        if (!IsValid(item))
        {
            return Error(HttpStatusCode.BadRequest, "invalid");
        }

        Events[id] = item;
        return Json(Public(Touch(item)));
    }

    private HttpResponseMessage Insert(JsonObject body)
    {
        var id = Text(body, "id")!;
        if (Events.ContainsKey(id))
        {
            return Error(HttpStatusCode.Conflict, "duplicate");
        }

        body["status"] = "confirmed";
        body["reminders"] ??= new JsonObject { ["useDefault"] = true };
        if (!IsValid(body) || id.Any(c => c is not ((>= 'a' and <= 'v') or (>= '0' and <= '9'))))
        {
            return Error(HttpStatusCode.BadRequest, "invalid");
        }

        Events[id] = body;
        return Json(Public(Touch(body)));
    }

    private HttpResponseMessage ListEvents(System.Collections.Specialized.NameValueCollection query)
    {
        long? since = query["syncToken"] is { } token ? long.Parse(token, CultureInfo.InvariantCulture) : null;
        if (since < OldestCursor)
        {
            return Error(HttpStatusCode.Gone, "fullSyncRequired");
        }

        var all = Events.Values.Where(e => since is null
                ? Text(e, "status") != "cancelled" || (Text(e, "recurringEventId") is { } series && Events[series]["recurrence"] is not null)
                : (long)e["_v"]! > since)
            .OrderBy(e => (long)e["_v"]!).ToList();
        return Page(all, query["pageToken"], last => last["nextSyncToken"] = _version.ToString(CultureInfo.InvariantCulture));
    }

    private HttpResponseMessage HandleTasks(HttpRequestMessage request, string content)
    {
        var query = HttpUtility.ParseQueryString(request.RequestUri!.Query);
        var path = Uri.UnescapeDataString(request.RequestUri.AbsolutePath).Replace("/tasks/v1/", "").Split('/');
        if (path[0] == "users")
        {
            return Json(new JsonObject { ["items"] = new JsonArray(new JsonObject { ["id"] = List, ["title"] = "Görevlerim" }) });
        }

        if (path[1] != List)
        {
            return Error(HttpStatusCode.NotFound, "notFound");
        }

        var body = content.Length == 0 ? [] : JsonNode.Parse(content)!.AsObject();
        if (path.Length == 3 && request.Method == HttpMethod.Get)
        {
            var since = query["updatedMin"] is { } text ? Moment(text) : DateTimeOffset.MinValue;
            return Page(
                Tasks.Values.Where(t => Moment(Text(t, "updated")!) >= since)
                    .Where(t => t["deleted"] is null || query["showDeleted"] == "true")
                    .Where(t => t["hidden"] is null || query["showHidden"] == "true").ToList(),
                query["pageToken"], _ => { });
        }

        if (path.Length == 3)
        {
            var parent = query["parent"];
            if (parent is not null && !Tasks.ContainsKey(parent))
            {
                return Error(HttpStatusCode.NotFound, "notFound");
            }

            var made = AddTask($"g{++_nextId}", "", parent);
            Merge(made, body);
            made["position"] = query["previous"] is { } previous ? Text(Tasks[previous], "position") + "1" : "0";
            return Json(Public(Touch(made)));
        }

        var item = Tasks.GetValueOrDefault(path[3]);
        if (item is null || item["deleted"] is not null)
        {
            return Error(HttpStatusCode.NotFound, "notFound");
        }

        if (request.Method == HttpMethod.Delete)
        {
            Edit(item, "deleted", true);
            return new HttpResponseMessage(HttpStatusCode.NoContent) { Content = new StringContent("") };
        }

        Merge(item, body);
        if (Text(item, "title")!.Length > 1024)
        {
            return Error(HttpStatusCode.BadRequest, "invalid");
        }

        return Json(Public(Touch(item)));
    }

    private HttpResponseMessage Page(List<JsonObject> all, string? page, Action<JsonObject> finish)
    {
        var skip = page is null ? 0 : int.Parse(page, CultureInfo.InvariantCulture);
        var result = new JsonObject { ["items"] = Items(all.Skip(skip).Take(PageSize)) };
        if (skip + PageSize < all.Count)
        {
            result["nextPageToken"] = (skip + PageSize).ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            finish(result);
        }

        return Json(result);
    }

    private IEnumerable<JsonObject> Instances(JsonObject series)
    {
        var lines = series["recurrence"]!.AsArray().Select(l => (string)l!).ToList();
        var isAllDay = series["start"]!["date"] is not null;
        var zone = TimeZoneInfo.FindSystemTimeZoneById((string?)series["start"]!["timeZone"] ?? "UTC");
        var start = isAllDay
            ? DateTime.Parse((string)series["start"]!["date"]!, CultureInfo.InvariantCulture)
            : LocalTime.FromUtc(Moment((string)series["start"]!["dateTime"]!).UtcDateTime, zone);
        var length = isAllDay ? TimeSpan.FromDays(1)
            : Moment((string)series["end"]!["dateTime"]!) - Moment((string)series["start"]!["dateTime"]!);
        var first = DateOnly.FromDateTime(start);
        foreach (var date in RecurrenceRule.TryParse(lines[0]["RRULE:".Length..])!.Dates(first, first, first.AddDays(120)))
        {
            var utc = LocalTime.ToUtc(date.ToDateTime(TimeOnly.FromDateTime(start)), zone);
            var suffix = isAllDay ? date.ToString("yyyyMMdd") : utc.ToString("yyyyMMdd'T'HHmmss'Z'");
            var id = $"{Text(series, "id")}_{suffix}";
            if (Events.TryGetValue(id, out var known))
            {
                yield return known;
                continue;
            }

            JsonObject At(DateTime moment) => isAllDay
                ? new JsonObject { ["date"] = DateOnly.FromDateTime(moment).ToString("yyyy-MM-dd") }
                : new JsonObject { ["dateTime"] = moment.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"), ["timeZone"] = zone.Id };
            var from = isAllDay ? date.ToDateTime(TimeOnly.MinValue) : utc;
            var instance = (JsonObject)series.DeepClone();
            instance.Remove("recurrence");
            instance["id"] = id;
            instance["recurringEventId"] = Text(series, "id");
            instance["originalStartTime"] = At(from);
            instance["start"] = At(from);
            instance["end"] = At(from + length);
            yield return instance;
        }
    }

    private JsonObject? FindInstance(string id) =>
        id.Split('_') is [var series, _] && Events.GetValueOrDefault(series) is { } master && master["recurrence"] is not null
            ? Instances(master).FirstOrDefault(i => Text(i, "id") == id)
            : null;

    private static bool InRange(JsonObject item, string from, string to)
    {
        var start = Moment(StartText(item, "originalStartTime"));
        return start >= Moment(from) && start < Moment(to);
    }

    private static string StartText(JsonObject item, string name) =>
        (string?)item[name]!["date"] ?? Moment((string)item[name]!["dateTime"]!).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");

    private static bool IsValid(JsonObject item)
    {
        string[] known =
        [
            "id", "status", "summary", "description", "location", "colorId", "start", "end", "recurrence", "recurringEventId",
            "originalStartTime", "etag", "updated", "reminders", "_v",
        ];
        if (Text(item, "status") == "cancelled")
        {
            return true;
        }

        return item.All(p => known.Contains(p.Key))
            && item["start"] is JsonObject start && item["end"] is JsonObject end
            && (start["date"] is null) != (start["dateTime"] is null)
            && (start["date"] is null) == (end["date"] is null)
            && (item["recurrence"] is null || start["date"] is not null || start["timeZone"] is not null)
            && (item["reminders"]?["overrides"] is not JsonArray overrides
                || (overrides.Count <= 5 && !(bool)item["reminders"]!["useDefault"]!
                    && overrides.All(o => (string?)o!["method"] is "popup" or "email" && (int)o["minutes"]! is >= 0 and <= 40320)));
    }

    /// <summary>JSON Merge Patch: null alanı siler.</summary>
    private static void Merge(JsonObject target, JsonObject patch)
    {
        foreach (var (name, value) in patch.ToList())
        {
            if (value is null)
            {
                target.Remove(name);
            }
            else if (value is JsonObject child && target[name] is JsonObject existing)
            {
                Merge(existing, child);
            }
            else
            {
                target[name] = value.DeepClone();
                if (target[name] is JsonObject added)
                {
                    foreach (var empty in added.Where(p => p.Value is null).Select(p => p.Key).ToList())
                    {
                        added.Remove(empty);
                    }
                }
            }
        }
    }

    private JsonObject Touch(JsonObject item)
    {
        item["_v"] = ++_version;
        item["etag"] = $"\"{_version}\"";
        item["updated"] = clock.Now.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        return item;
    }

    private static JsonArray Items(IEnumerable<JsonObject> items) => new(items.Select(i => (JsonNode)Public(i)).ToArray());

    private static JsonObject Public(JsonObject item)
    {
        var copy = (JsonObject)item.DeepClone();
        copy.Remove("_v");
        return copy;
    }

    private static DateTimeOffset Moment(string text) =>
        DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    private static HttpResponseMessage Json(JsonObject body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
    };

    private static HttpResponseMessage Error(HttpStatusCode status, string reason) => new(status)
    {
        Content = new StringContent(new JsonObject
        {
            ["error"] = new JsonObject { ["errors"] = new JsonArray(new JsonObject { ["reason"] = reason }) },
        }.ToJsonString()),
    };
}
