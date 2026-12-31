namespace Planlayici.Core;

public enum TaskPriority
{
    Low,
    Normal,
    High,
}

public sealed record Subtask(Guid Id, string Title, bool IsDone);

/// <summary>Tek Yapılacaklar listesindeki görev. Takvimdeki zaman blokları göreve kimliğiyle bağlanır.</summary>
public sealed record PlannerTask(Guid Id, string Title, bool IsDone)
{
    public TaskPriority Priority { get; init; } = TaskPriority.Normal;

    /// <summary>Yapılacağı gün. Google Tasks'taki tarihtir; son teslim anlamına gelmez.</summary>
    public DateOnly? PlannedDate { get; init; }

    /// <summary>Son teslim günü.</summary>
    public DateOnly? DueDate { get; init; }

    public string? Note { get; init; }

    public IReadOnlyList<Subtask> Subtasks { get; init; } = [];

    /// <summary>Listedeki sıra; küçük olan üsttedir.</summary>
    public int Position { get; init; }

    /// <summary>
    /// Tekrar kuralı (<see cref="RepeatRules"/>); tekrarlanmıyorsa boş. Google Tasks tekrarı dışarıya açmadığı
    /// için kural yalnız bu bilgisayardadır; sıradaki görev Google'a ayrı bir görev olarak gider.
    /// </summary>
    public string? Repeat { get; init; }

    /// <summary>Ne zaman tamamlandığı; 1.4.0'dan önce tamamlananlarda boş.</summary>
    public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>Tekrarlayan görevde, tamamlanınca bunu doğuran önceki görev.</summary>
    public Guid? RepeatedFrom { get; init; }

    /// <summary>Tamamlanmış hali ve tekrarlanıyorsa sıradaki görev. Kural sıradakine geçer.</summary>
    internal (PlannerTask Done, PlannerTask? Next) Complete(DateTimeOffset now, DateOnly today)
    {
        var done = this with { IsDone = true, CompletedAt = now };
        if (Repeat is null || RepeatRules.Next(Repeat, PlannedDate ?? DueDate ?? today, today) is not { } next)
        {
            return (done, null);
        }

        // Yapılacağı gün ile son tarih arasındaki uzaklık korunur.
        var moved = next.Day.DayNumber - (PlannedDate ?? DueDate ?? today).DayNumber;
        return (done with { Repeat = null }, this with
        {
            Id = Guid.NewGuid(),
            IsDone = false,
            CompletedAt = null,
            Repeat = next.Rule,
            RepeatedFrom = Id,
            PlannedDate = PlannedDate is null && DueDate is not null ? null : next.Day,
            DueDate = PlannedDate is null && DueDate is not null ? next.Day : DueDate?.AddDays(moved),
            Subtasks = Subtasks.Select(s => new Subtask(Guid.NewGuid(), s.Title, false)).ToList(),
        });
    }
}

/// <summary>Ayrıntı panelinden kaydedilen alanlar. Tamamlama burada yoktur; onu yalnız kutu değiştirir.</summary>
public sealed record TaskDraft
{
    public required string Title { get; init; }
    public TaskPriority Priority { get; init; } = TaskPriority.Normal;
    public DateOnly? PlannedDate { get; init; }
    public DateOnly? DueDate { get; init; }
    public string? Note { get; init; }
    public IReadOnlyList<Subtask> Subtasks { get; init; } = [];
    public string? Repeat { get; init; }

    /// <summary>Kaydedilemiyorsa kullanıcıya gösterilecek neden.</summary>
    public string? FindError() => string.IsNullOrWhiteSpace(Title) ? L.T("Başlık yaz.") : null;

    /// <summary>Görevin alanları bu taslakla aynı mı? Tamamlanma ve sıra sayılmaz.</summary>
    public bool Matches(PlannerTask task)
    {
        var next = ApplyTo(task);
        return (next.Title, next.Priority, next.PlannedDate, next.DueDate, next.Note, next.Repeat)
                == (task.Title, task.Priority, task.PlannedDate, task.DueDate, task.Note, task.Repeat)
            && next.Subtasks.SequenceEqual(task.Subtasks);
    }

    public PlannerTask ApplyTo(PlannerTask task) => task with
    {
        Title = Title.Trim(),
        Priority = Priority,
        PlannedDate = PlannedDate,
        DueDate = DueDate,
        Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(),
        Repeat = Repeat,
        Subtasks = Subtasks
            .Where(s => !string.IsNullOrWhiteSpace(s.Title))
            .Select(s => s with { Title = s.Title.Trim() })
            .ToList(),
    };
}
