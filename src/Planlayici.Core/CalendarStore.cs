namespace Planlayici.Core;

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

    private TimeZoneInfo Zone => clock.LocalTimeZone;

    public void Reload() => data.Reload();

    public IReadOnlyList<CalendarEvent> Between(DateOnly from, DateOnly toExclusive) =>
        Occurrences.Between(data.Events, from, toExclusive, Zone);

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
                ? item with { Root = item.Root with { TaskId = known.Root.TaskId, Color = known.Root.Color } }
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
