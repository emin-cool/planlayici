namespace Planlayici.Core;

/// <summary>Görevlerin veri kapısı: ekler, değiştirir, tamamlar, siler.</summary>
public sealed class TaskStore(PlannerData data)
{
    public event Action? Changed
    {
        add => data.Changed += value;
        remove => data.Changed -= value;
    }

    public IReadOnlyList<PlannerTask> Tasks => data.Tasks;

    public bool CanUndo => data.CanUndo;

    public void Reload() => data.Reload();

    /// <summary>Neyin geri alındığını döndürür.</summary>
    public string? Undo() => data.Undo();

    public PlannerTask? Find(Guid id) => data.Tasks.FirstOrDefault(t => t.Id == id);

    /// <summary>
    /// Yeni görev en üste gelir. Kimliği çağıran verir; aynı kaydetme isteği iki kez gelirse ikincisi yok sayılır.
    /// </summary>
    public void Add(Guid id, TaskDraft draft)
    {
        data.Reload();
        if (Find(id) is not null)
        {
            return;
        }

        var top = data.Tasks.Select(t => t.Position).DefaultIfEmpty(1).Min() - 1;
        var task = draft.ApplyTo(new PlannerTask(id, draft.Title, IsDone: false) { Position = top });
        data.Commit($"“{task.Title}” {L.T("eklendi")}", ChangeSet.For(id, task));
    }

    public void Change(Guid id, TaskDraft draft) =>
        Commit(id, L.T("değişti"), draft.ApplyTo);

    /// <summary>
    /// Takvimdeki bağlı etkinliklere dokunmaz. Tekrarlayan görev tamamlanınca sıradaki de eklenir; yanlışlıkla
    /// işaretlenen yeniden açılırsa o sıradaki kalkar ve tekrar geri gelir.
    /// </summary>
    /// <returns>Eklenen sıradaki görev; yoksa null.</returns>
    public PlannerTask? SetDone(Guid id, bool isDone)
    {
        data.Reload();
        var task = Existing(id);
        var change = new Dictionary<Guid, PlannerTask?>();
        PlannerTask? next = null;
        if (isDone && !task.IsDone)
        {
            (change[id], next) = task.Complete(data.Clock.GetUtcNow(), DateOnly.FromDateTime(data.Clock.GetLocalNow().DateTime));
            if (next is not null)
            {
                change[next.Id] = next;
            }
        }
        else
        {
            var follower = isDone ? null : data.Tasks.FirstOrDefault(t => t.RepeatedFrom == id && !t.IsDone);
            change[id] = task with
            {
                IsDone = isDone,
                CompletedAt = isDone ? task.CompletedAt : null,
                Repeat = follower?.Repeat ?? task.Repeat,
            };
            if (follower is not null)
            {
                change[follower.Id] = null;
            }
        }

        data.Commit(
            $"“{task.Title}” {(isDone ? L.T("tamamlandı") : L.T("yeniden açıldı"))}", new ChangeSet { Tasks = change });
        return next;
    }

    public void SetSubtaskDone(Guid id, Guid subtaskId, bool isDone) => Commit(
        id,
        L.T("alt görevi değişti"),
        task => task with
        {
            Subtasks = task.Subtasks.Select(s => s.Id == subtaskId ? s with { IsDone = isDone } : s).ToList(),
        });

    /// <summary>Göreve bağlı kayıt sayısı; tekrarlayan seri tek kayıttır.</summary>
    public int CountLinkedEvents(Guid id) => LinkedTo(id).Count();

    /// <summary>Bağlı etkinlikler ya birlikte silinir ya da bağsız olarak takvimde kalır; tek adımda geri alınır.</summary>
    public void Delete(Guid id, bool withEvents)
    {
        data.Reload();
        var task = Existing(id);
        data.Commit($"“{task.Title}” {L.T("silindi")}", ChangeSet.For(id, (PlannerTask?)null) with
        {
            Events = LinkedTo(id).ToDictionary(
                e => e.Root.Id,
                e => withEvents ? null : e with { Root = e.Root with { TaskId = null } }),
        });
    }

    private IEnumerable<EventAggregate> LinkedTo(Guid id) => data.Events.Where(e => e.Root.TaskId == id);

    private PlannerTask Existing(Guid id) => Find(id)
        ?? throw new PlannerDataException(L.T("Bu görev artık yok; başka bir pencerede silinmiş olabilir."));

    private void Commit(Guid id, string done, Func<PlannerTask, PlannerTask> change)
    {
        data.Reload();
        var next = change(Existing(id));
        data.Commit($"“{next.Title}” {done}", ChangeSet.For(id, next));
    }
}
