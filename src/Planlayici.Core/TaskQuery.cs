using System.Globalization;

namespace Planlayici.Core;

public enum TaskFilter
{
    All,
    Open,

    /// <summary>Son tarihi ya da planlanan günü gelmiş açık görevler.</summary>
    Due,
    HighPriority,
    Done,
}

public enum TaskSort
{
    Added,
    DueDate,
    Priority,
}

/// <summary>Listede neyin hangi sırayla görüneceği.</summary>
public static class TaskQuery
{
    /// <summary>Tamamlananlar her sıralamada alttadır.</summary>
    public static IReadOnlyList<PlannerTask> Apply(
        IEnumerable<PlannerTask> tasks, string search, TaskFilter filter, TaskSort sort, DateOnly today)
    {
        var words = search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var open = tasks
            .Where(t => IsIn(t, filter, today) && words.All(word => Contains(t, word)))
            .OrderBy(t => t.IsDone);
        var sorted = sort switch
        {
            TaskSort.DueDate => open.ThenBy(t => t.DueDate ?? t.PlannedDate ?? DateOnly.MaxValue).ThenByDescending(t => t.Priority),
            TaskSort.Priority => open.ThenByDescending(t => t.Priority).ThenBy(t => t.DueDate ?? DateOnly.MaxValue),
            _ => open,
        };
        return sorted.ThenBy(t => t.Position).ToList();
    }

    private static bool IsIn(PlannerTask task, TaskFilter filter, DateOnly today) => filter switch
    {
        TaskFilter.Open => !task.IsDone,
        TaskFilter.Due => !task.IsDone && (task.DueDate <= today || task.PlannedDate <= today),
        TaskFilter.HighPriority => !task.IsDone && task.Priority == TaskPriority.High,
        TaskFilter.Done => task.IsDone,
        _ => true,
    };

    /// <summary>Başlık, not ve alt görevlerde arar. Türkçe büyük/küçük harf: "ILIK" ile "ılık" aynıdır.</summary>
    private static bool Contains(PlannerTask task, string word) =>
        new[] { task.Title, task.Note ?? "" }
            .Concat(task.Subtasks.Select(s => s.Title))
            .Any(text => WeekRange.Turkish.CompareInfo.IndexOf(text, word, CompareOptions.IgnoreCase) >= 0);
}
