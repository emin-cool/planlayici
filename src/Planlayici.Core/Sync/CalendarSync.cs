using System.Net;
using System.Text.Json.Nodes;

namespace Planlayici.Core;

/// <summary>
/// Tek bir Google takvimi ile o takvimdeki yerel etkinliklerin çift yönlü eşitlemesi. Ana takvim ve her ek
/// takvim ayrı çalışır; işaretleri, eşleri ve kuyrukları karışmaz.
/// </summary>
public sealed class CalendarSync : ServiceSync
{
    internal const string Root = "https://www.googleapis.com/calendar/v3";
    private const string OwnEvents = "eventTypes=default&eventTypes=focusTime&eventTypes=fromGmail&eventTypes=outOfOffice";
    private readonly TimeZoneInfo _viewer;
    private readonly string? _calendar;

    /// <param name="calendar">Ek takvimin Google kimliği; ana takvimde boş.</param>
    internal CalendarSync(PlannerData data, GoogleApi api, TimeProvider clock, string? calendar = null)
        : base(data, api, clock, SyncServices.CalendarService(calendar))
    {
        _viewer = clock.LocalTimeZone;
        _calendar = calendar;
    }

    private string Events => EventsOf(State().Resource);

    /// <summary>Ek takvimi eşitlemeye alır; ilk turda etkinlikleri okunur.</summary>
    internal static void Add(PlannerData data, string account, GoogleResource calendar) =>
        data.ApplyRemote(new ChangeSet(), t => SyncTables.SaveState(
            t, new SyncState(SyncServices.CalendarService(calendar.Id), account, calendar.Id, calendar.Name, null, null, null)
            {
                Color = calendar.Color,
            }));

    /// <summary>Ek takvimi eşitlemeden çıkarır. Google'daki kayıtlara dokunmaz.</summary>
    /// <param name="keepsEvents">
    /// Etkinlikleri yalnız bu bilgisayarda kalsın mı? Kalmazsa buradan kalkar; Google'da durduğu bilinmeli.
    /// </param>
    internal static void Remove(PlannerData data, string calendar, bool keepsEvents)
    {
        var service = SyncServices.CalendarService(calendar);
        var own = data.Events.Where(e => e.Root.Calendar == calendar).ToList();
        data.ApplyRemote(
            new ChangeSet
            {
                Events = own.ToDictionary(
                    e => e.Root.Id, e => keepsEvents ? e with { Root = e.Root with { Calendar = null } } : null),
            },
            t =>
            {
                SyncTables.Forget(t, service);
                foreach (var item in keepsEvents ? own : [])
                {
                    SyncTables.KeepLocal(t, SyncServices.Calendar, item.Root.Id);
                }
            });
    }

    private static string EventsOf(string resource) => $"{Root}/calendars/{Uri.EscapeDataString(resource)}/events";

    internal override string? NameOf(Guid id) => Find(id)?.Root.Title;

    internal override async Task PullAsync(CancellationToken cancel)
    {
        var cursor = State().Cursor;
        List<JsonObject> items;
        JsonObject last;
        try
        {
            (items, last) = await Api.ListAsync(
                $"{Events}?maxResults=2500&{OwnEvents}"
                + (cursor is null ? "" : $"&syncToken={Uri.EscapeDataString(cursor)}"), cancel);
        }
        catch (GoogleApiException e) when (e.Status == HttpStatusCode.Gone && cursor is not null)
        {
            // Google eski işareti unutmuş; eşler korunarak baştan okunur.
            ForgetCursor();
            await PullAsync(cancel);
            return;
        }

        new Pull(this).Apply(items, isFull: cursor is null, last.Text("nextSyncToken"));
        EnqueueUnsentReminders();
    }

    /// <summary>1.1.0 ve öncesi hatırlatmaları göndermiyordu; elde kalanlar bir kez sıraya alınır.</summary>
    private void EnqueueUnsentReminders()
    {
        var withReminder = Data.Events
            .Where(e => e.Root.Calendar == _calendar)
            .Where(e => e.Root.ReminderMinutes is not null || e.Overrides.Any(o => o.ReminderMinutes is not null))
            .ToDictionary(e => e.Root.Id);
        if (withReminder.Count == 0)
        {
            return;
        }

        var (links, queue) = Data.Read(t => (SyncTables.Links(t, Service), SyncTables.Queue(t, Service)));
        var queued = queue.Select(q => q.LocalId).ToHashSet();
        var unsent = links
            .Where(l => l.IsSent && !queued.Contains(l.LocalId) && withReminder.ContainsKey(l.LocalId))
            .Where(l => Snapshot.Parse(l.Base) is { } last && EventMapping.FromLocal(withReminder[l.LocalId])
                .ChangesFrom(last).Exists(k => k.EndsWith("reminder", StringComparison.Ordinal)))
            .Select(l => l.LocalId).ToList();
        if (unsent.Count > 0)
        {
            Save(t => unsent.ForEach(id => SyncTables.Enqueue(t, Service, id, Clock.GetUtcNow())));
        }
    }

    internal override async Task PushAsync(QueueItem item, CancellationToken cancel)
    {
        var link = LinkOf(item.LocalId);
        if (Find(item.LocalId) is not { } local)
        {
            if (link is not { IsSent: true } || NewServiceOf(item.LocalId) is not { } service
                || !await MoveAsync(link, Service, service, cancel))
            {
                await DeleteAsync(item, link, cancel);
            }

            return;
        }

        var sent = EventMapping.FromLocal(local);
        try
        {
            if (link is not { IsSent: true } && await TakeOverAsync(item.LocalId, cancel))
            {
                link = LinkOf(item.LocalId);
            }

            if (link is not { IsSent: true })
            {
                link = await InsertAsync(link, local, sent, cancel);
                if (link is null)
                {
                    return;
                }
            }
            else
            {
                link = await PatchAsync(link, sent, cancel);
            }

            link = await PushOccurrencesAsync(link, local, sent, cancel);
        }
        catch (GoogleApiException e) when (e.Status == HttpStatusCode.PreconditionFailed)
        {
            await RefetchAsync(item.LocalId, cancel);
            return;
        }
        catch (GoogleApiException e) when (e.IsGone && link is { IsSent: true })
        {
            // Google'da silinmiş ama burada değişmiş: düzenleme silmeye üstün gelir, yeniden eklenir.
            Save(t => SyncTables.DropLink(t, Service, item.LocalId));
            RunAgain();
            return;
        }

        // Google'ın yazdığı hal küçük farklar taşıyabilir; bu sırada yapılan yerel değişiklik korunur.
        var batch = new SyncBatch();
        if (Find(item.LocalId) is { } current)
        {
            var before = EventMapping.FromLocal(current);
            var merged = EventMapping.Tidy(Snapshot.Merge(sent, before, Snapshot.Parse(link.Base)!, true, out _));
            if (!merged.SameAs(before))
            {
                batch.Events[item.LocalId] = EventMapping.ToLocal(merged, current, item.LocalId);
            }
        }

        batch.Also(t => SyncTables.Complete(t, Service, item));
        batch.ApplyTo(Data);
    }

    /// <summary>Etkinlik başka takvime alınmışsa bu takvimde yok sayılır.</summary>
    private EventAggregate? Find(Guid id) => Data.Events.FirstOrDefault(e => e.Root.Id == id && e.Root.Calendar == _calendar);

    /// <summary>Etkinliğin alındığı öbür takvim; silinmişse ya da o takvim eşitlenmiyorsa null.</summary>
    private string? NewServiceOf(Guid id)
    {
        if (Data.Events.FirstOrDefault(e => e.Root.Id == id) is not { } moved)
        {
            return null;
        }

        var service = SyncServices.CalendarService(moved.Root.Calendar);
        return service != Service && StateOf(Data, service) is not null ? service : null;
    }

    /// <summary>Etkinlik öbür takvimden buraya alındıysa Google'daki kaydı da taşır; davetliler böyle korunur.</summary>
    private async Task<bool> TakeOverAsync(Guid id, CancellationToken cancel)
    {
        foreach (var (service, link) in Data.Read(t => SyncTables.CalendarLinks(t, id)))
        {
            if (service != Service && link.IsSent && await MoveAsync(link, service, Service, cancel))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Google'daki kaydı kimliğiyle birlikte öbür takvime taşır.</summary>
    /// <returns>Google taşımayı kabul etmediyse false; o zaman birinden silinip öbürüne eklenir.</returns>
    private async Task<bool> MoveAsync(SyncLink link, string from, string to, CancellationToken cancel)
    {
        if (StateOf(Data, from) is not { } source || StateOf(Data, to) is not { } target)
        {
            return false;
        }

        JsonObject made;
        try
        {
            made = await Api.SendAsync(
                HttpMethod.Post,
                $"{EventsOf(source.Resource)}/{Uri.EscapeDataString(link.RemoteId!)}/move"
                + $"?destination={Uri.EscapeDataString(target.Resource)}&sendUpdates=none",
                cancel);
        }
        catch (GoogleApiException)
        {
            return false;
        }

        Save(t =>
        {
            SyncTables.DropLink(t, from, link.LocalId);
            SyncTables.Dequeue(t, from, link.LocalId);
            SyncTables.SaveLink(t, to, link with { Etag = made.Text("etag") });
        });
        return true;
    }

    private SyncLink? LinkOf(Guid id) =>
        Data.Read(t => SyncTables.Links(t, Service)).FirstOrDefault(l => l.LocalId == id);

    private string Url(string remoteId, bool isWrite = true) =>
        $"{Events}/{Uri.EscapeDataString(remoteId)}{(isWrite ? "?sendUpdates=none" : "")}";

    private void ForgetCursor()
    {
        var state = State() with { Cursor = null };
        Save(t => SyncTables.SaveState(t, state));
    }

    private async Task DeleteAsync(QueueItem item, SyncLink? link, CancellationToken cancel)
    {
        if (link?.RemoteId is { } remoteId)
        {
            try
            {
                await Api.SendAsync(HttpMethod.Delete, Url(remoteId), cancel, etag: link.Etag);
            }
            catch (GoogleApiException e) when (e.IsGone)
            {
                // Zaten yok.
            }
            catch (GoogleApiException e) when (e.Status == HttpStatusCode.PreconditionFailed)
            {
                await RefetchAsync(item.LocalId, cancel);
                return;
            }
        }

        Save(t =>
        {
            SyncTables.DropLink(t, Service, item.LocalId);
            SyncTables.Complete(t, Service, item);
        });
    }

    /// <summary>Kimliği biz veririz; yanıtı kaybolan ekleme yinelenince Google ikinciyi reddeder.</summary>
    /// <returns>Kimlik artık kullanılamıyorsa null; yenisiyle sonraki turda denenir.</returns>
    private async Task<SyncLink?> InsertAsync(SyncLink? link, EventAggregate local, Snapshot sent, CancellationToken cancel)
    {
        link ??= new SyncLink(local.Root.Id, null, Guid.NewGuid().ToString("N"), false, null, null);
        SaveLink(link);

        // Hatırlatması olmayan yeni kayıtta takvimin kendi varsayılanı geçerli kalır.
        string[] fields = ["title", "location", "note", "color", "time", "rule"];
        var body = EventMapping.ToRemote(sent, "", sent["reminder"] is null ? fields : [.. fields, "reminder"], _viewer);
        DropNulls(body);
        body["id"] = link.RemoteId;
        JsonObject made;
        try
        {
            made = await Api.SendAsync(HttpMethod.Post, $"{Events}?sendUpdates=none", cancel, body);
        }
        catch (GoogleApiException e) when (e.Status == HttpStatusCode.Conflict)
        {
            made = await Api.SendAsync(HttpMethod.Get, Url(link.RemoteId!, isWrite: false), cancel);
            if (made.Text("status") == "cancelled")
            {
                Save(t => SyncTables.DropLink(t, Service, local.Root.Id));
                RunAgain();
                return null;
            }
        }

        var written = Accept(null, made, []) ?? sent.Where(EventMapping.IsOwn);
        link = link with { IsSent = true, Etag = made.Text("etag"), Base = written.ToString() };
        SaveLink(link);
        return link;
    }

    private async Task<SyncLink> PatchAsync(SyncLink link, Snapshot sent, CancellationToken cancel)
    {
        var known = Snapshot.Parse(link.Base)!;
        var changed = sent.ChangesFrom(known).Where(EventMapping.IsOwn).ToList();
        if (changed.Count == 0)
        {
            return link;
        }

        EventMapping.KeepEmails(sent, known);
        var body = EventMapping.ToRemote(sent, "", changed, _viewer);
        var made = await Api.SendAsync(HttpMethod.Patch, Url(link.RemoteId!), cancel, body, link.Etag);

        // Serinin zamanı değişince Google'ın eski örnekleri ne yaptığı belirsizdir. Yerel örnekler yeniden
        // yazılır, sonra bütün takvim baştan okunur.
        var isRestructured = (known["rule"] ?? sent["rule"]) is not null && changed.Exists(k => k is "time" or "rule" or "until");
        var written = Accept(isRestructured ? null : known, made, []) ?? sent;
        link = link with { Etag = made.Text("etag"), Base = written.ToString() };
        SaveLink(link);
        if (isRestructured)
        {
            ForgetCursor();
            RunAgain();
        }

        return link;
    }

    private async Task<SyncLink> PushOccurrencesAsync(
        SyncLink link, EventAggregate local, Snapshot sent, CancellationToken cancel)
    {
        if (sent["rule"] is null)
        {
            return link;
        }

        var remote = Snapshot.Parse(link.Base)!;
        foreach (var date in EventMapping.DatesOf(sent).Union(EventMapping.DatesOf(remote)).Order().ToList())
        {
            var prefix = EventMapping.Prefix(date);
            var changed = sent.ChangesFrom(remote)
                .Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).Select(k => k[prefix.Length..]).ToList();
            if (changed.Count == 0)
            {
                continue;
            }

            if (sent[prefix + "state"] == EventMapping.Skipped)
            {
                await SkipAsync(link, remote, date, cancel);
                remote = EventMapping.Tidy(With(remote, prefix, EventMapping.Skipped));
            }
            else
            {
                if (EventMapping.WithoutExcluded(remote, date, _viewer) is { } reopened)
                {
                    var made = await Api.SendAsync(HttpMethod.Patch, Url(link.RemoteId!), cancel, reopened, link.Etag);
                    link = link with { Etag = made.Text("etag") };
                    remote = Accept(remote, made, []) ?? remote;
                }

                var wanted = sent[prefix + "state"] is null ? EventMapping.Default(local.Root, date, _viewer) : sent;
                remote = await ChangeOccurrenceAsync(link, remote, wanted, date, cancel);
            }

            link = link with { Base = remote.ToString() };
            SaveLink(link);
        }

        return link;

        static Snapshot With(Snapshot snapshot, string prefix, string state)
        {
            var next = snapshot.Where(k => !k.StartsWith(prefix, StringComparison.Ordinal));
            next[prefix + "state"] = state;
            return next;
        }
    }

    private async Task SkipAsync(SyncLink link, Snapshot remote, DateOnly date, CancellationToken cancel)
    {
        if (await FindOccurrenceAsync(link, remote, date, cancel) is { } instance && instance.Text("status") != "cancelled")
        {
            await Api.SendAsync(
                HttpMethod.Patch, Url(instance.Text("id")!), cancel, new JsonObject { ["status"] = "cancelled" });
        }
    }

    private async Task<Snapshot> ChangeOccurrenceAsync(
        SyncLink link, Snapshot remote, Snapshot wanted, DateOnly date, CancellationToken cancel)
    {
        var instance = await FindOccurrenceAsync(link, remote, date, cancel)
            ?? throw new GoogleApiException(HttpStatusCode.BadRequest, L.T("seride bu tarih yok"));
        var prefix = EventMapping.Prefix(date);
        string[] fields = ["title", "location", "note", "color", "time"];
        var before = remote[prefix + "state"] == EventMapping.Changed ? remote[prefix + "reminder"] : remote["reminder"];
        var body = EventMapping.ToRemote(
            wanted, prefix, wanted[prefix + "reminder"] == before ? fields : [.. fields, "reminder"], _viewer);
        body["status"] = "confirmed";
        var made = await Api.SendAsync(HttpMethod.Patch, Url(instance.Text("id")!), cancel, body);
        made["originalStartTime"] ??= instance["originalStartTime"]?.DeepClone();
        return Accept(remote, null, [made]) ?? remote;
    }

    /// <summary>Örneği asıl başlangıcıyla bulur; tam eşleşme gelmezse çevresindeki günlere bakar.</summary>
    private async Task<JsonObject?> FindOccurrenceAsync(
        SyncLink link, Snapshot remote, DateOnly date, CancellationToken cancel)
    {
        var start = EventMapping.OriginalStart(remote, date, _viewer);
        foreach (var query in new[]
                 {
                     $"originalStart={Uri.EscapeDataString(start)}",
                     $"timeMin={date.AddDays(-2):yyyy-MM-dd}T00:00:00Z&timeMax={date.AddDays(3):yyyy-MM-dd}T00:00:00Z",
                 })
        {
            var (items, _) = await Api.ListAsync(
                $"{Url(link.RemoteId!, isWrite: false)}/instances?showDeleted=true&{query}", cancel);
            var found = items.Find(i => i["originalStartTime"] is JsonObject original
                && EventMapping.OccurrenceDate(remote, original, _viewer) == date);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Kayıt bu sırada Google'da değişmiş; son hali alınıp birleştirilir, gönderme sonraki tura kalır.</summary>
    private async Task RefetchAsync(Guid id, CancellationToken cancel)
    {
        if (LinkOf(id)?.RemoteId is { } remoteId)
        {
            var item = await Api.SendAsync(HttpMethod.Get, Url(remoteId, isWrite: false), cancel);
            new Pull(this).Apply([item], isFull: false, State().Cursor);
        }

        RunAgain();
    }

    private Snapshot? Accept(Snapshot? known, JsonObject? master, IEnumerable<JsonObject> instances)
    {
        try
        {
            return EventMapping.FromRemote(known, master, instances, _viewer, State().Color);
        }
        catch (FormatException)
        {
            return null; // Tanınmayan tarih biçimi; desteklenmeyen kayıt sayılır.
        }
    }

    private void SaveLink(SyncLink link) => Save(t => SyncTables.SaveLink(t, Service, link));

    private static void DropNulls(JsonObject body)
    {
        foreach (var (name, value) in body.ToList())
        {
            if (value is null)
            {
                body.Remove(name);
            }
            else if (value is JsonObject child)
            {
                DropNulls(child);
            }
        }
    }

    /// <summary>Okunan sayfaları yerel veriyle birleştirir. Ağ beklemez; araya kullanıcı değişikliği giremez.</summary>
    private sealed class Pull
    {
        private readonly CalendarSync _sync;
        private readonly SyncBatch _batch = new();
        private readonly Dictionary<string, SyncLink> _links;
        private readonly Dictionary<Guid, QueueItem> _queue;
        private readonly Dictionary<string, (string Service, SyncLink Link)> _moving;

        public Pull(CalendarSync sync)
        {
            _sync = sync;
            var (links, queue) = sync.Data.Read(t => (SyncTables.Links(t, sync.Service), SyncTables.Queue(t, sync.Service)));
            _links = links.Where(l => l.RemoteId is not null).ToDictionary(l => l.RemoteId!);
            _queue = queue.ToDictionary(q => q.LocalId);

            // Buraya alınmış ama eşi hâlâ öbür takvimde duran etkinlikler: Google taşımış, yanıtı yolda kaybolmuş
            // olabilir. Tanınmazsa aynı etkinlik ikinci kez eklenirdi.
            var known = links.Select(l => l.LocalId).ToHashSet();
            var unlinked = sync.Data.Events
                .Where(e => e.Root.Calendar == sync._calendar && !known.Contains(e.Root.Id)).Select(e => e.Root.Id).ToList();
            _moving = sync.Data.Read(t => unlinked.SelectMany(id => SyncTables.CalendarLinks(t, id)).ToList())
                .Where(l => l.Link.IsSent).DistinctBy(l => l.Link.RemoteId).ToDictionary(l => l.Link.RemoteId!);
        }

        public void Apply(List<JsonObject> items, bool isFull, string? cursor)
        {
            var masters = new Dictionary<string, JsonObject>();
            var instances = new Dictionary<string, List<JsonObject>>();
            foreach (var item in items.Where(i => i.Text("id") is not null))
            {
                if (item.Text("recurringEventId") is not { } series)
                {
                    masters[item.Text("id")!] = item;
                }
                else if (instances.TryGetValue(series, out var list))
                {
                    list.Add(item);
                }
                else
                {
                    instances[series] = [item];
                }
            }

            var seen = new HashSet<string>();
            foreach (var id in masters.Keys.Union(instances.Keys).ToList())
            {
                var master = masters.GetValueOrDefault(id);
                var children = instances.GetValueOrDefault(id) ?? [];
                if (master is null && !_links.ContainsKey(id))
                {
                    // Yalnız bir örneğine davetli olunan seri: örnek kendi başına bir etkinliktir.
                    foreach (var child in children)
                    {
                        seen.Add(child.Text("id")!);
                        Handle(child.Text("id")!, child, [], isFull);
                    }
                }
                else
                {
                    seen.Add(id);
                    Handle(id, master, children, isFull);
                }
            }

            if (isFull)
            {
                foreach (var link in _links.Values.Where(l => l.IsSent && !seen.Contains(l.RemoteId!)).ToList())
                {
                    RemoteDeleted(link);
                }
            }

            var state = _sync.State();
            _batch.Also(t => SyncTables.SaveState(t, state with
            {
                Cursor = cursor,
                FullAt = isFull ? _sync.Clock.GetUtcNow() : state.FullAt,
            }));
            _batch.ApplyTo(_sync.Data);
        }

        private void Handle(string remoteId, JsonObject? master, List<JsonObject> children, bool isFull)
        {
            var link = _links.GetValueOrDefault(remoteId);
            if (master?.Text("status") == "cancelled")
            {
                if (link is not null)
                {
                    RemoteDeleted(link);
                }

                return;
            }

            if (link is null && _moving.TryGetValue(remoteId, out var moving))
            {
                link = moving.Link;
                _batch.Also(t =>
                {
                    SyncTables.DropLink(t, moving.Service, link.LocalId);
                    SyncTables.Dequeue(t, moving.Service, link.LocalId);
                });
            }

            var last = Snapshot.Parse(link?.Base);
            var remote = _sync.Accept(isFull && master is not null ? null : last, master, children);
            if (remote?["time"] is null)
            {
                Reject(link, master);
            }
            else if (link is null)
            {
                var id = Guid.NewGuid();
                _batch.Events[id] = Add(remote, id);
                SaveLink(new SyncLink(id, null, remoteId, true, master?.Text("etag"), remote.ToString()));
            }
            else
            {
                var updated = children.Append(master).OfType<JsonObject>().Max(UpdatedAt);
                Reconcile(
                    link with { IsSent = true, Etag = master?.Text("etag") ?? link.Etag, Base = remote.ToString() },
                    last ?? remote, remote, updated);
            }
        }

        private void Reconcile(SyncLink link, Snapshot last, Snapshot remote, DateTimeOffset updated)
        {
            var id = link.LocalId;
            var pending = _queue.GetValueOrDefault(id);
            var local = _sync.Find(id);
            SaveLink(link);
            if (local is null)
            {
                // Silme gönderilmeyi bekliyor. Google'da bu arada değiştiyse düzenleme üstün gelir. Başka takvime
                // alınan etkinlik ise silinmemiştir; taşıma gönderilince iki taraf da aynı olur.
                if (!remote.SameAs(last) && _sync.Data.Events.All(e => e.Root.Id != id))
                {
                    _batch.Events[id] = Add(remote, id);
                    _batch.Also(t =>
                    {
                        SyncTables.Dequeue(t, _sync.Service, id);
                        _sync.Note(t, L.F($"“{remote["title"]}” burada silinmişti, Google'da değiştirildiği için geri getirildi."));
                    });
                }

                return;
            }

            var mine = EventMapping.FromLocal(local);
            var merged = EventMapping.Tidy(
                Snapshot.Merge(last, mine, remote, pending?.ChangedAt > updated, out var lost));
            if (!merged.SameAs(mine))
            {
                _batch.Events[id] = EventMapping.ToLocal(merged, local, id);
            }

            _batch.Also(t =>
            {
                if (merged.SameAs(remote))
                {
                    SyncTables.Dequeue(t, _sync.Service, id);
                }
                else if (pending is null)
                {
                    SyncTables.Enqueue(t, _sync.Service, id, _sync.Clock.GetUtcNow());
                }

                foreach (var (key, lostLocal) in lost.Where(l => !l.Key.EndsWith("/state", StringComparison.Ordinal)))
                {
                    _sync.Note(t, Describe(merged["title"], key, (lostLocal ? mine : remote)[key], lostLocal));
                }
            });
        }

        private EventAggregate Add(Snapshot remote, Guid id)
        {
            var added = EventMapping.ToLocal(remote, null, id);
            return added with { Root = added.Root with { Calendar = _sync._calendar } };
        }

        private void RemoteDeleted(SyncLink link)
        {
            var id = link.LocalId;
            var local = _sync.Find(id);
            var isEdited = local is not null && _queue.ContainsKey(id)
                && Snapshot.Parse(link.Base) is { } last && !EventMapping.FromLocal(local).SameAs(last);
            if (local is not null && !isEdited)
            {
                _batch.Events[id] = null;
            }

            // Etkinlik öbür takvime alınmıştı ve buradan kalkmış: Google taşımış olabilir, eşi oraya geçer.
            var newService = local is null ? _sync.NewServiceOf(id) : null;
            _batch.Also(t =>
            {
                SyncTables.DropLink(t, _sync.Service, id);
                if (newService is not null && !SyncTables.Links(t, newService).Exists(l => l.LocalId == id))
                {
                    SyncTables.SaveLink(t, newService, link);
                }

                if (isEdited)
                {
                    _sync.Note(t, L.F($"“{local!.Root.Title}” Google'da silinmişti, burada değiştirildiği için yeniden eklendi."));
                }
                else
                {
                    SyncTables.Dequeue(t, _sync.Service, id);
                }
            });
        }

        private void Reject(SyncLink? link, JsonObject? item) => _batch.Also(t =>
        {
            var title = item?.Text("summary") ?? EventMapping.UntitledText;
            if (link is null)
            {
                _sync.Note(t, L.F($"“{title}” gösterilemiyor: Google'daki tekrar kuralı desteklenmiyor."));
                return;
            }

            SyncTables.DropLink(t, _sync.Service, link.LocalId);
            SyncTables.Dequeue(t, _sync.Service, link.LocalId);
            SyncTables.KeepLocal(t, _sync.Service, link.LocalId);
            _sync.Note(t, L.F($"“{title}” artık eşitlenmiyor: Google'daki yeni tekrar kuralı desteklenmiyor."));
        });

        private void SaveLink(SyncLink link) => _batch.Also(t => SyncTables.SaveLink(t, _sync.Service, link));

        private string Describe(string? title, string key, string? value, bool lostLocal)
        {
            var field = key[(key.IndexOf('/') + 1)..];
            var name = field switch
            {
                "title" => L.T("başlık"),
                "location" => L.T("yer"),
                "note" => L.T("not"),
                "color" => L.T("renk"),
                "time" => L.T("zaman"),
                "reminder" => L.T("hatırlatma"),
                _ => L.T("tekrar"),
            };
            var shown = field switch
            {
                "time" when value is not null => EventMapping.Describe(value, _sync._viewer),
                "title" or "location" or "note" when value is not null => value,
                _ => null,
            };
            return (lostLocal
                ? L.F($"“{title}” iki yerde birden değişti; Google'daki {name} kaldı.")
                : L.F($"“{title}” iki yerde birden değişti; bu bilgisayardaki {name} kaldı."))
                + (shown is null ? "" : L.F($" Diğeri: {shown}"));
        }
    }
}
