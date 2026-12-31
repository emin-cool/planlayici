using System.Globalization;

namespace Planlayici.Core;

/// <summary>Etkinliğin girebileceği Google takvimi.</summary>
/// <param name="Id">Ana takvimde boş.</param>
public sealed record CalendarName(string? Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Takvimin veri kapısı: okur, kaydeder, çakışmayı bulur.</summary>
public sealed class CalendarStore(PlannerData data, TimeProvider clock)
{
    public event Action? Changed
    {
        add => data.Changed += value;
        remove => data.Changed -= value;
    }

    public bool CanUndo => data.CanUndo;

    /// <summary>Yapıştırılmayı bekleyen etkinlik; masaüstü paneli ile pencere arasında ortaktır, kaydedilmez.</summary>
    public CalendarEvent? Copied { get; set; }

    /// <summary>Yılda bir olan etkinliğin sıradaki örneği de bulunur.</summary>
    private const int SearchDays = 370;

    private TimeZoneInfo Zone => clock.LocalTimeZone;

    public void Reload() => data.Reload();

    public IReadOnlyList<CalendarEvent> Between(DateOnly from, DateOnly toExclusive) =>
        Occurrences.Between(data.Events, from, toExclusive, Zone);

    /// <summary>Eşitlenen takvimler, ana takvim başta. Google bağlanmamışsa boş.</summary>
    public IReadOnlyList<CalendarName> Calendars => data.Read(SyncTables.States)
        .Where(s => s.Service != SyncServices.Tasks)
        .Select(s => new CalendarName(s.Service == SyncServices.Calendar ? null : s.Resource, s.ResourceName)).ToList();

    /// <summary>
    /// Başlık, yer ve notta bütün sözcükleri geçen etkinlikler: önce yaklaşanlar, sonra en yeniden geçmişe.
    /// Tekrarlayan etkinlik sıradaki örneğiyle, bittiyse son örneğiyle bir kez görünür.
    /// </summary>
    public IReadOnlyList<CalendarEvent> Search(string text, int limit)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return [];
        }

        var now = clock.GetLocalNow().DateTime;
        var today = DateOnly.FromDateTime(now);
        var found = new List<CalendarEvent>();
        foreach (var item in data.Events)
        {
            // Yalnız bir örneğinin adı uyuyorsa serinin tamamı değil, o örnek bulunur.
            var inRoot = Matches(item.Root);
            var changed = item.Overrides.Where(Matches).Select(o => o.Id).ToHashSet();
            if (!inRoot && changed.Count == 0)
            {
                continue;
            }

            bool IsFound(CalendarEvent e) => e.IsException ? changed.Contains(e.Id) : inRoot;
            var first = Occurrences.FirstDate(item.Root.Timing, Zone).AddDays(-1);
            var next = Occurrences.Between([item], today, today.AddDays(SearchDays), Zone).FirstOrDefault(e => IsFound(e) && e.End > now);
            next ??= first > today
                ? Occurrences.Between([item], first, first.AddDays(SearchDays), Zone).FirstOrDefault(IsFound)
                : Occurrences.Between([item], first, today.AddDays(1), Zone).LastOrDefault(IsFound);
            if (next is not null)
            {
                found.Add(next);
            }
        }

        return found.Where(e => e.End > now).OrderBy(e => e.Start)
            .Concat(found.Where(e => e.End <= now).OrderByDescending(e => e.Start))
            .Take(limit).ToList();

        bool Matches(EventRecord record) => words.All(word =>
            new[] { record.Title, record.Location, record.Note }.Any(t => t is not null
                && L.Culture.CompareInfo.IndexOf(t, word, CompareOptions.IgnoreCase) >= 0));
    }

    /// <summary>Göreve ayrılan zamanlar; tekrarlayan seri ilk örneğiyle görünür.</summary>
    public IReadOnlyList<CalendarEvent> LinkedTo(Guid taskId) => data.Events
        .Where(e => e.Root.TaskId == taskId)
        .Select(e => Occurrences.First(e, Zone))
        .OfType<CalendarEvent>()
        .OrderBy(e => e.Start)
        .ToList();

    public PlannerTask? TaskOf(CalendarEvent item) => data.Tasks.FirstOrDefault(t => t.Id == item.TaskId);

    /// <summary>Kimliği çağıran verir; aynı kaydetme isteği iki kez gelirse ikincisi yok sayılır.</summary>
    public void Add(Guid id, EventDraft draft)
    {
        data.Reload();
        if (Find(id) is null)
        {
            if (draft.TaskId is { } taskId && data.Tasks.All(t => t.Id != taskId))
            {
                throw new PlannerDataException(L.T("Bu görev artık yok; zaman ayrılmadı."));
            }

            var done = draft.TaskId is null ? L.T("eklendi") : L.T("için zaman ayrıldı");
            data.Commit($"“{draft.Title.Trim()}” {done}", ChangeSet.For(id, EventEditing.Create(draft, id, Zone)));
        }
    }

    public string Export() => CalendarFile.Write(data.Events, Zone, clock.GetUtcNow());

    /// <summary>Tek adımda ekler, tek adımda geri alınır. Aynı kayıt varsa yenilenir; rengi ve görev bağı kalır.</summary>
    public void Import(IReadOnlyList<EventAggregate> events)
    {
        data.Reload();
        var change = new Dictionary<Guid, EventAggregate?>();
        foreach (var item in events)
        {
            change[item.Root.Id] = Find(item.Root.Id) is { } known
                ? item with { Root = item.Root with { TaskId = known.Root.TaskId, Color = known.Root.Color, Calendar = known.Root.Calendar } }
                : item;
        }

        data.Commit(L.F($"{change.Count} etkinliği içe aktarma"), new ChangeSet { Events = change });
    }

    public void Change(CalendarEvent item, EventDraft draft, EditScope scope) => Commit(
        item, L.T("değişti"), current => EventEditing.Change(current, item, draft, scope, Zone, Guid.NewGuid()));

    public void Delete(CalendarEvent item, EditScope scope) =>
        Commit(item, L.T("silindi"), current => EventEditing.Delete(current, item, scope));

    /// <summary>Neyin geri alındığını döndürür.</summary>
    public string? Undo() => data.Undo();

    /// <summary>
    /// Kaydedilirse çakışacağı ilk etkinlik. Tekrarlayan kayıtta ilk 60 güne bakar. Bitişik etkinlikler ve
    /// tam gün kayıtları çakışma sayılmaz.
    /// </summary>
    public CalendarEvent? FindOverlap(EventDraft draft, CalendarEvent? item, EditScope scope)
    {
        if (draft.IsAllDay || draft.FindError() is not null)
        {
            return null;
        }

        var newId = Guid.NewGuid();
        var current = item is null ? null : Find(item.RootId);
        var next = item is null || current is null
            ? EventEditing.Create(draft, newId, Zone)
            : EventEditing.Change(current, item, draft, scope, Zone, newId);

        // Yalnız tek örnek değişiyorsa serinin kalanı da "başka etkinlik" sayılır.
        var onlyOccurrence = item is { IsException: true }
            || (item is { Repeat: not Repeat.None } && scope == EditScope.Occurrence);
        var changedId = item is { IsException: true } ? item.Id : onlyOccurrence ? newId : next.Root.Id;

        var from = DateOnly.FromDateTime(draft.Start);
        var to = DateOnly.FromDateTime(draft.End).AddDays(next.Root.Repeat != Repeat.None && !onlyOccurrence ? 60 : 1);
        var own = Occurrences.Between([next], from, to, Zone);
        var mine = own.Where(e => e.Id == changedId).ToList();
        var others = Occurrences.Between(data.Events.Where(e => e.Root.Id != next.Root.Id), from, to, Zone)
            .Concat(own.Where(e => e.Id != changedId))
            .Where(e => !e.IsAllDay)
            .ToList();

        return mine
            .Select(m => others.FirstOrDefault(o => o.Start < m.End && o.End > m.Start))
            .FirstOrDefault(o => o is not null);
    }

    private EventAggregate? Find(Guid rootId) => data.Events.FirstOrDefault(e => e.Root.Id == rootId);

    private void Commit(CalendarEvent item, string done, Func<EventAggregate, EventAggregate?> change)
    {
        data.Reload();
        var current = Find(item.RootId)
            ?? throw new PlannerDataException(L.T("Bu etkinlik artık yok; başka bir pencerede silinmiş olabilir."));
        data.Commit($"“{item.Title}” {done}", ChangeSet.For(item.RootId, change(current)));
    }
}
