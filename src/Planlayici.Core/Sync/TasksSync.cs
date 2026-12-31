using System.Globalization;
using System.Text.Json.Nodes;

namespace Planlayici.Core;

/// <summary>
/// Seçilen Google Tasks listesi ile Yapılacaklar'ın çift yönlü eşitlemesi. Öncelik, sıra ve zaman blokları
/// yerelde kalır. Google'daki tarih yapılacağı gündür; son teslim ayrı "deadline" alanındadır.
/// </summary>
public sealed class TasksSync : ServiceSync
{
    internal const string Root = "https://tasks.googleapis.com/tasks/v1";
    private const string DateText = "yyyy-MM-dd";

    /// <summary>Silinen görevler Google'da bir süre sonra listeden düşer; günde bir tam okuma onları da yakalar.</summary>
    private static readonly TimeSpan FullReadEvery = TimeSpan.FromDays(1);

    /// <summary>Saat farkı ve geç görünen değişiklikler için geriye bakış.</summary>
    private static readonly TimeSpan Overlap = TimeSpan.FromMinutes(5);

    internal TasksSync(PlannerData data, GoogleApi api, TimeProvider clock)
        : base(data, api, clock, SyncServices.Tasks)
    {
    }

    private string Tasks => $"{Root}/lists/{Uri.EscapeDataString(State().Resource)}/tasks";

    internal override string? NameOf(Guid id) => Find(id)?.Title;

    internal override async Task PullAsync(CancellationToken cancel)
    {
        var state = State();
        var isFull = state.Cursor is null || !(Clock.GetUtcNow() - state.FullAt < FullReadEvery);
        var (items, _) = await Api.ListAsync(
            $"{Tasks}?maxResults=100&showCompleted=true&showHidden=true&showDeleted=true"
            + (isFull ? "" : $"&updatedMin={Uri.EscapeDataString(state.Cursor!)}"), cancel);
        new Pull(this).Apply(items, isFull);
    }

    internal override async Task PushAsync(QueueItem item, CancellationToken cancel)
    {
        var id = item.LocalId;
        if (Find(id) is not { } local)
        {
            // Önce alt görevler; üstü silinince sahipsiz kalmasınlar.
            foreach (var link in Links().Where(l => l.ParentId == id || l.LocalId == id).OrderBy(l => l.LocalId == id))
            {
                await DeleteAsync(link, cancel);
            }

            Save(t =>
            {
                SyncTables.DropLink(t, Service, id);
                SyncTables.Complete(t, Service, item);
            });
            return;
        }

        try
        {
            Save(t => SyncTables.MarkAttempt(t, Service, id, Clock.GetUtcNow()));
            var parent = await WriteAsync(id, null, FromLocal(local), "", cancel);
            string? previous = null;
            foreach (var subtask in local.Subtasks)
            {
                previous = await WriteAsync(
                    subtask.Id, id, FromLocal(subtask),
                    $"?parent={Uri.EscapeDataString(parent)}"
                    + (previous is null ? "" : $"&previous={Uri.EscapeDataString(previous)}"), cancel);
            }

            foreach (var link in Links().Where(l => l.ParentId == id && local.Subtasks.All(s => s.Id != l.LocalId)))
            {
                await DeleteAsync(link, cancel);
                Save(t => SyncTables.DropLink(t, Service, link.LocalId));
            }
        }
        catch (GoogleApiException e) when (e.IsGone)
        {
            // Google'da silinmiş ama burada değişmiş: kalan her şey yeniden eklenir.
            Save(t => SyncTables.DropLink(t, Service, id));
            RunAgain();
            return;
        }

        Save(t => SyncTables.Complete(t, Service, item));
    }

    private PlannerTask? Find(Guid id) => Data.Tasks.FirstOrDefault(t => t.Id == id);

    private List<SyncLink> Links() => Data.Read(t => SyncTables.Links(t, Service));

    private async Task DeleteAsync(SyncLink link, CancellationToken cancel)
    {
        if (link.RemoteId is null)
        {
            return;
        }

        try
        {
            await Api.SendAsync(HttpMethod.Delete, $"{Tasks}/{Uri.EscapeDataString(link.RemoteId)}", cancel);
        }
        catch (GoogleApiException e) when (e.IsGone)
        {
            // Zaten yok.
        }
    }

    /// <summary>Yoksa ekler, varsa yalnız değişen alanları yazar.</summary>
    private async Task<string> WriteAsync(Guid id, Guid? parentId, Snapshot wanted, string place, CancellationToken cancel)
    {
        var link = Links().Find(l => l.LocalId == id);
        if (link is { IsSent: true, RemoteId: { } remoteId })
        {
            var changed = wanted.ChangesFrom(Snapshot.Parse(link.Base)!);
            if (changed.Count > 0)
            {
                await Api.SendAsync(
                    HttpMethod.Patch, $"{Tasks}/{Uri.EscapeDataString(remoteId)}", cancel, ToRemote(wanted, changed));
                Save(t => SyncTables.SaveLink(t, Service, link with { Base = wanted.ToString() }));
            }

            return remoteId;
        }

        // Google kimliği kendisi verir. Yanıt kaybolursa sonraki okuma bu bilgilerle aynı görevi tanır.
        link = new SyncLink(id, parentId, null, false, null, wanted.ToString());
        Save(t => SyncTables.SaveLink(t, Service, link));
        var body = ToRemote(wanted, wanted.Keys);
        var made = await Api.SendAsync(HttpMethod.Post, Tasks + place, cancel, body, isRepeatable: false);
        remoteId = made.Text("id")!;
        Save(t => SyncTables.SaveLink(t, Service, link with { RemoteId = remoteId, IsSent = true }));
        return remoteId;
    }

    private static Snapshot FromLocal(PlannerTask task)
    {
        var result = new Snapshot
        {
            ["title"] = task.Title,
            ["note"] = task.Note?.ReplaceLineEndings("\n"),
            ["done"] = task.IsDone ? "1" : null,
            ["planned"] = Sql.Text(task.PlannedDate),
            ["due"] = Sql.Text(task.DueDate),
        };
        return result;
    }

    private static Snapshot FromLocal(Subtask subtask) => new()
    {
        ["title"] = subtask.Title,
        ["done"] = subtask.IsDone ? "1" : null,
    };

    /// <summary>Alt görevin Google'daki notu ve tarihi uygulamada yoktur; okunmaz ve değiştirilmez.</summary>
    private static Snapshot FromRemote(JsonObject item, bool isSubtask)
    {
        var title = item.Text("title")?.Trim();
        var result = new Snapshot
        {
            ["title"] = string.IsNullOrEmpty(title) ? EventMapping.UntitledText : title,
            ["done"] = item.Text("status") == "completed" ? "1" : null,
        };
        if (!isSubtask)
        {
            var note = item.Text("notes")?.ReplaceLineEndings("\n").Trim();
            result["note"] = string.IsNullOrEmpty(note) ? null : note;
            result["planned"] = item.Text("due") is { Length: >= 10 } due ? due[..10] : null;
            result["due"] = (item["deadline"] as JsonObject)?["date"] is JsonObject date
                && Number(date, "year") is { } year && Number(date, "month") is { } month && Number(date, "day") is { } day
                    ? $"{year:0000}-{month:00}-{day:00}"
                    : null;
        }

        return result;

        static int? Number(JsonObject date, string name) =>
            date[name] is JsonValue value && value.TryGetValue<int>(out var number) && number > 0 ? number : null;
    }

    private static JsonObject ToRemote(Snapshot snapshot, IEnumerable<string> keys)
    {
        var body = new JsonObject();
        foreach (var key in keys)
        {
            var value = snapshot[key];
            switch (key)
            {
                case "title":
                    body["title"] = value;
                    break;
                case "note":
                    body["notes"] = value;
                    break;
                case "done":
                    body["status"] = value is null ? "needsAction" : "completed";
                    if (value is null)
                    {
                        body["completed"] = null;
                    }

                    break;
                case "planned":
                    body["due"] = value is null ? null : $"{value}T00:00:00.000Z";
                    break;
                case "due":
                    body["deadline"] = value is null
                        ? null
                        : new JsonObject
                        {
                            ["date"] = new JsonObject
                            {
                                ["year"] = int.Parse(value[..4], CultureInfo.InvariantCulture),
                                ["month"] = int.Parse(value[5..7], CultureInfo.InvariantCulture),
                                ["day"] = int.Parse(value[8..10], CultureInfo.InvariantCulture),
                            },
                        };
                    break;
            }
        }

        return body;
    }

    private static PlannerTask Fill(Snapshot snapshot, PlannerTask task) => task with
    {
        Title = snapshot["title"]!,
        IsDone = snapshot["done"] is not null,
        Note = snapshot["note"],
        PlannedDate = Date(snapshot["planned"]),
        DueDate = Date(snapshot["due"]),
    };

    private static DateOnly? Date(string? text) =>
        DateOnly.TryParseExact(text, DateText, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>Okunan görevleri yerel listeyle birleştirir; ağ beklemez.</summary>
    private sealed class Pull
    {
        private readonly TasksSync _sync;
        private readonly SyncBatch _batch = new();
        private readonly List<SyncLink> _links;
        private readonly Dictionary<Guid, QueueItem> _queue;
        private readonly Dictionary<Guid, PlannerTask> _tasks;
        private readonly HashSet<string> _ignored = [];
        private readonly List<Guid> _added = [];
        private bool _readAgain;

        public Pull(TasksSync sync)
        {
            _sync = sync;
            (_links, var queue) = sync.Data.Read(t => (SyncTables.Links(t, sync.Service), SyncTables.Queue(t, sync.Service)));
            _queue = queue.ToDictionary(q => q.LocalId);
            _tasks = sync.Data.Tasks.ToDictionary(t => t.Id);
        }

        public void Apply(List<JsonObject> items, bool isFull)
        {
            var known = items.Where(i => i.Text("id") is not null)
                .OrderBy(i => i.Text("position"), StringComparer.Ordinal).ToList();
            foreach (var item in known.Where(i => i.Text("parent") is null)
                         .Concat(known.Where(i => i.Text("parent") is not null)))
            {
                Handle(item);
            }

            if (isFull)
            {
                var seen = known.Select(i => i.Text("id")!).ToHashSet();
                foreach (var link in _links.Where(l => l is { IsSent: true, RemoteId: { } r } && !seen.Contains(r))
                             .OrderBy(l => l.ParentId is null).ToList())
                {
                    RemoteDeleted(link);
                }
            }

            PlaceAdded();
            var state = _sync.State();
            var latest = known.Select(UpdatedAt).DefaultIfEmpty(DateTimeOffset.MinValue).Max();
            var cursor = latest == DateTimeOffset.MinValue
                ? state.Cursor ?? Sql.Text(_sync.Clock.GetUtcNow() - FullReadEvery)
                : Sql.Text(latest - Overlap);
            _batch.Also(t => SyncTables.SaveState(t, state with
            {
                Cursor = _readAgain ? null : cursor,
                FullAt = isFull ? _sync.Clock.GetUtcNow() : state.FullAt,
            }));
            _batch.ApplyTo(_sync.Data);
            if (_readAgain)
            {
                _sync.RunAgain();
            }
        }

        private void Handle(JsonObject item)
        {
            var remoteId = item.Text("id")!;
            var parentRemote = item.Text("parent");
            var parent = parentRemote is null ? null : LinkOf(parentRemote);
            if (parentRemote is not null && parent is null && _ignored.Contains(parentRemote))
            {
                _ignored.Add(remoteId);
                return;
            }

            // Bir düzey alt görev vardır; daha derini en üstteki göreve bağlanır.
            var parentId = parent is null ? (Guid?)null : parent.ParentId ?? parent.LocalId;
            var link = LinkOf(remoteId);
            if (item.Flag("deleted"))
            {
                if (link is not null)
                {
                    RemoteDeleted(link);
                }

                _ignored.Add(remoteId);
                return;
            }

            if (link is not null && link.ParentId != parentId)
            {
                Remove(link); // Google'da başka göreve taşınmış ya da alt görevlikten çıkmış.
                link = null;
            }

            var remote = FromRemote(item, parentId is not null);
            if (link is null)
            {
                link = _links.Find(l => !l.IsSent && l.ParentId == parentId
                    && Snapshot.Parse(l.Base) is { } sent && sent.SameAs(remote));
                if (link is null)
                {
                    // Daha önce tamamlanıp Google'da gizlenmiş eski görevler listeyi doldurmasın.
                    if (item.Flag("hidden"))
                    {
                        _ignored.Add(remoteId);
                        return;
                    }

                    Add(remoteId, parentId, remote, CompletedAt(item));
                    return;
                }
            }

            Merge(link with { RemoteId = remoteId, IsSent = true, Base = remote.ToString() },
                Snapshot.Parse(link.Base)!, remote, UpdatedAt(item), CompletedAt(item));
        }

        private void Add(string remoteId, Guid? parentId, Snapshot remote, DateTimeOffset completed)
        {
            var id = Guid.NewGuid();
            if (parentId is not { } owner)
            {
                Put(Fill(remote, new PlannerTask(id, "", false)) with { CompletedAt = remote["done"] is null ? null : completed });
                _added.Add(id);
            }
            else if (_tasks.TryGetValue(owner, out var task))
            {
                Put(task with { Subtasks = [.. task.Subtasks, new Subtask(id, remote["title"]!, remote["done"] is not null)] });
            }
            else
            {
                return; // Üst görev burada silinmiş, silmesi gönderilmeyi bekliyor.
            }

            Save(new SyncLink(id, parentId, remoteId, true, null, remote.ToString()));
        }

        private void Merge(SyncLink link, Snapshot last, Snapshot remote, DateTimeOffset updated, DateTimeOffset completed)
        {
            var ownerId = link.ParentId ?? link.LocalId;
            var pending = _queue.GetValueOrDefault(ownerId);
            var owner = _tasks.GetValueOrDefault(ownerId);
            var subtask = link.ParentId is null ? null : owner?.Subtasks.FirstOrDefault(s => s.Id == link.LocalId);
            Save(link);
            if (owner is null || (link.ParentId is not null && subtask is null))
            {
                Restore(link, owner, last, remote);
                return;
            }

            var mine = subtask is null ? FromLocal(owner) : FromLocal(subtask);
            var merged = Snapshot.Merge(last, mine, remote, pending?.ChangedAt > updated, out var lost);
            if (!merged.SameAs(mine))
            {
                Put(subtask is null
                    ? FillOwn(merged, owner, completed)
                    : owner with
                    {
                        Subtasks = owner.Subtasks.Select(s => s.Id == link.LocalId
                            ? s with { Title = merged["title"]!, IsDone = merged["done"] is not null }
                            : s).ToList(),
                    });
            }

            _batch.Also(t =>
            {
                if (pending is null && !merged.SameAs(remote))
                {
                    SyncTables.Enqueue(t, _sync.Service, ownerId, _sync.Clock.GetUtcNow());
                }

                foreach (var (key, lostLocal) in lost)
                {
                    _sync.Note(t, Describe(merged["title"], key, (lostLocal ? mine : remote)[key], lostLocal));
                }
            });
        }

        /// <summary>
        /// Telefonda tamamlanan tekrarlayan görevin sıradakini de burada ekler; Google bu görevleri tekrar
        /// olarak bilmediği için kendisi eklemez.
        /// </summary>
        private PlannerTask FillOwn(Snapshot merged, PlannerTask owner, DateTimeOffset completed)
        {
            var filled = Fill(merged, owner);
            if (!filled.IsDone || owner.IsDone)
            {
                return filled.IsDone ? filled : filled with { CompletedAt = null };
            }

            var today = DateOnly.FromDateTime(_sync.Clock.GetLocalNow().DateTime);
            var (done, next) = filled.Complete(completed, today);
            if (next is not null)
            {
                Put(next);
                _batch.Also(t => SyncTables.Enqueue(t, _sync.Service, next.Id, _sync.Clock.GetUtcNow()));
            }

            return done;
        }

        private static DateTimeOffset CompletedAt(JsonObject item) =>
            DateTimeOffset.TryParse(item.Text("completed"), CultureInfo.InvariantCulture, out var moment) ? moment : UpdatedAt(item);

        /// <summary>Burada silinmiş, silmesi bekliyor. Google'da bu arada değiştiyse düzenleme üstün gelir.</summary>
        private void Restore(SyncLink link, PlannerTask? owner, Snapshot last, Snapshot remote)
        {
            if (remote.SameAs(last) || (owner is null && link.ParentId is not null))
            {
                return;
            }

            if (owner is null)
            {
                Put(Fill(remote, new PlannerTask(link.LocalId, "", false)));
                _added.Add(link.LocalId);
                _batch.Also(t => SyncTables.Dequeue(t, _sync.Service, link.LocalId));

                // Alt görevlerin eşi unutulur; tam okuma onları da geri getirir.
                foreach (var child in _links.Where(l => l.ParentId == link.LocalId).ToList())
                {
                    _links.Remove(child);
                    _batch.Also(t => SyncTables.DropLink(t, _sync.Service, child.LocalId));
                }

                _readAgain = true;
            }
            else
            {
                Put(owner with
                {
                    Subtasks = [.. owner.Subtasks, new Subtask(link.LocalId, remote["title"]!, remote["done"] is not null)],
                });
            }

            _batch.Also(t => _sync.Note(
                t, L.F($"“{remote["title"]}” burada silinmişti, Google'da değiştirildiği için geri getirildi.")));
        }

        private void RemoteDeleted(SyncLink link)
        {
            if (link.ParentId is null && _tasks.GetValueOrDefault(link.LocalId) is { } task && _queue.ContainsKey(link.LocalId)
                && IsEdited(task, link))
            {
                // Düzenleme silmeye üstün gelir: eşler unutulur, kuyruktaki görev yeniden eklenir.
                Forget(link);
                _batch.Also(t => _sync.Note(
                    t, L.F($"“{task.Title}” Google'da silinmişti, burada değiştirildiği için yeniden eklendi.")));
                return;
            }

            Remove(link);
        }

        private bool IsEdited(PlannerTask task, SyncLink link) =>
            !FromLocal(task).SameAs(Snapshot.Parse(link.Base)!)
            || task.Subtasks.Any(s => _links.Find(l => l.LocalId == s.Id) is not { } child
                || !FromLocal(s).SameAs(Snapshot.Parse(child.Base)!));

        /// <summary>Görevi ya da alt görevi yerelden kaldırır. Takvimdeki zaman blokları kalır.</summary>
        private void Remove(SyncLink link)
        {
            Forget(link);
            if (link.ParentId is { } owner)
            {
                if (_tasks.TryGetValue(owner, out var task) && task.Subtasks.Any(s => s.Id == link.LocalId))
                {
                    Put(task with { Subtasks = task.Subtasks.Where(s => s.Id != link.LocalId).ToList() });
                }

                return;
            }

            if (_tasks.Remove(link.LocalId))
            {
                _batch.Tasks[link.LocalId] = null;
                _added.Remove(link.LocalId);
            }

            _batch.Also(t => SyncTables.Dequeue(t, _sync.Service, link.LocalId));
        }

        private void Forget(SyncLink link)
        {
            _links.RemoveAll(l => l.LocalId == link.LocalId || l.ParentId == link.LocalId);
            _batch.Also(t => SyncTables.DropLink(t, _sync.Service, link.LocalId));
        }

        /// <summary>Google'dan yeni gelenler, kendi sıralarıyla listenin üstüne konur.</summary>
        private void PlaceAdded()
        {
            var top = _tasks.Values.Where(t => !_added.Contains(t.Id)).Select(t => t.Position).DefaultIfEmpty(0).Min();
            foreach (var (index, id) in _added.Index())
            {
                Put(_tasks[id] with { Position = top - _added.Count + index });
            }
        }

        private void Put(PlannerTask task)
        {
            _tasks[task.Id] = task;
            _batch.Tasks[task.Id] = task;
        }

        private void Save(SyncLink link)
        {
            _links.RemoveAll(l => l.LocalId == link.LocalId);
            _links.Add(link);
            _batch.Also(t => SyncTables.SaveLink(t, _sync.Service, link));
        }

        private SyncLink? LinkOf(string remoteId) => _links.Find(l => l.RemoteId == remoteId);

        private static string Describe(string? title, string key, string? value, bool lostLocal)
        {
            var name = key switch
            {
                "title" => L.T("başlık"),
                "note" => L.T("not"),
                "done" => L.T("tamamlanma"),
                "planned" => L.T("yapılacağı gün"),
                _ => L.T("son tarih"),
            };
            var shown = key is "done" || value is null ? null
                : Date(value) is { } date ? date.ToString("d MMM", L.Culture) : value;
            return (lostLocal
                ? L.F($"“{title}” iki yerde birden değişti; Google'daki {name} kaldı.")
                : L.F($"“{title}” iki yerde birden değişti; bu bilgisayardaki {name} kaldı."))
                + (shown is null ? "" : L.F($" Diğeri: {shown}"));
        }
    }
}
