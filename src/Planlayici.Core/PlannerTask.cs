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

    /// <summary>Kaydedilemiyorsa kullanıcıya gösterilecek neden.</summary>
    public string? FindError() => string.IsNullOrWhiteSpace(Title) ? L.T("Başlık yaz.") : null;

    /// <summary>Görevin alanları bu taslakla aynı mı? Tamamlanma ve sıra sayılmaz.</summary>
    public bool Matches(PlannerTask task)
    {
        var next = ApplyTo(task);
        return (next.Title, next.Priority, next.PlannedDate, next.DueDate, next.Note)
                == (task.Title, task.Priority, task.PlannedDate, task.DueDate, task.Note)
            && next.Subtasks.SequenceEqual(task.Subtasks);
    }

    public PlannerTask ApplyTo(PlannerTask task) => task with
    {
        Title = Title.Trim(),
        Priority = Priority,
        PlannedDate = PlannedDate,
        DueDate = DueDate,
        Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(),
        Subtasks = Subtasks
            .Where(s => !string.IsNullOrWhiteSpace(s.Title))
            .Select(s => s with { Title = s.Title.Trim() })
            .ToList(),
    };
}
