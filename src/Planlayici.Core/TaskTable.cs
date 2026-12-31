using Microsoft.Data.Sqlite;

namespace Planlayici.Core;

/// <summary>Görevlerin ve alt görevlerin SQLite karşılığı.</summary>
internal static class TaskTable
{
    public static IReadOnlyList<PlannerTask> Load(SqliteTransaction transaction)
    {
        var subtasks = new List<(Guid Task, Subtask Subtask)>();
        using (var command = transaction.Command("SELECT task_id, id, title, is_done FROM subtasks ORDER BY position"))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                subtasks.Add((reader.Id(0), new Subtask(reader.Id(1), reader.GetString(2), reader.GetBoolean(3))));
            }
        }

        var byTask = subtasks.ToLookup(s => s.Task, s => s.Subtask);
        var tasks = new List<PlannerTask>();
        using (var command = transaction.Command(
            "SELECT id, title, is_done, priority, due_date, note, position, planned_date, repeat_rule, completed_at, repeated_from FROM tasks ORDER BY position, id"))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                var id = reader.Id(0);
                tasks.Add(new PlannerTask(id, reader.GetString(1), reader.GetBoolean(2))
                {
                    Priority = Enum.TryParse<TaskPriority>(reader.GetString(3), out var priority)
                        ? priority
                        : TaskPriority.Normal,
                    DueDate = reader.DateOrNull(4),
                    Note = reader.TextOrNull(5),
                    Position = reader.GetInt32(6),
                    PlannedDate = reader.DateOrNull(7),
                    Repeat = reader.TextOrNull(8),
                    CompletedAt = reader.MomentOrNull(9),
                    RepeatedFrom = reader.IsDBNull(10) ? null : reader.Id(10),
                    Subtasks = byTask[id].ToList(),
                });
            }
        }

        return tasks;
    }

    /// <summary>
    /// Görevi yazar; null silmek demektir. Var olan satır yerinde güncellenir, silinip yeniden eklenmez:
    /// silmek takvimdeki bağlı etkinliklerin bağını koparırdı.
    /// </summary>
    public static void Replace(SqliteTransaction transaction, Guid id, PlannerTask? next)
    {
        if (next is null)
        {
            transaction.Run("DELETE FROM tasks WHERE id = $id", ("$id", Sql.Key(id)));
            return;
        }

        transaction.Run(
            """
            INSERT INTO tasks (id, title, is_done, priority, due_date, note, position, planned_date,
                               repeat_rule, completed_at, repeated_from)
            VALUES ($id, $title, $done, $priority, $due, $note, $position, $planned, $repeat, $completed, $from)
            ON CONFLICT (id) DO UPDATE SET
                title = excluded.title, is_done = excluded.is_done, priority = excluded.priority,
                due_date = excluded.due_date, note = excluded.note, position = excluded.position,
                planned_date = excluded.planned_date, repeat_rule = excluded.repeat_rule,
                completed_at = excluded.completed_at, repeated_from = excluded.repeated_from
            """,
            ("$id", Sql.Key(id)),
            ("$title", next.Title),
            ("$done", next.IsDone),
            ("$priority", next.Priority.ToString()),
            ("$due", Sql.Text(next.DueDate)),
            ("$note", next.Note),
            ("$planned", Sql.Text(next.PlannedDate)),
            ("$repeat", next.Repeat),
            ("$completed", next.CompletedAt is { } completed ? Sql.Text(completed) : null),
            ("$from", next.RepeatedFrom is { } from ? Sql.Key(from) : null),
            ("$position", next.Position));

        transaction.Run("DELETE FROM subtasks WHERE task_id = $id", ("$id", Sql.Key(id)));
        foreach (var (index, subtask) in next.Subtasks.Index())
        {
            transaction.Run(
                """
                INSERT INTO subtasks (id, task_id, title, is_done, position)
                VALUES ($id, $task, $title, $done, $position)
                """,
                ("$id", Sql.Key(subtask.Id)),
                ("$task", Sql.Key(id)),
                ("$title", subtask.Title),
                ("$done", subtask.IsDone),
                ("$position", index));
        }
    }
}
