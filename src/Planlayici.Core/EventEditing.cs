namespace Planlayici.Core;

public enum EditScope
{
    Occurrence,
    Series,
}

/// <summary>Düzenleme kuralları. Girdiyi değiştirmez, kaydedilecek yeni bütünü döndürür.</summary>
public static class EventEditing
{
    public static EventAggregate Create(EventDraft draft, Guid id, TimeZoneInfo zone) =>
        new(Apply(draft, id, draft.ToTiming(zone)) with { TaskId = draft.TaskId, Calendar = draft.Calendar });

    /// <summary>Görev bağı taslaktan değil kayıttan gelir; hiçbir düzenleme onu koparamaz.</summary>
    public static EventAggregate Change(
        EventAggregate current, CalendarEvent item, EventDraft draft, EditScope scope, TimeZoneInfo zone, Guid newId)
    {
        var next = ChangeFields(current, item, draft, scope, zone, newId);
        var isWhole = !item.IsException && (current.Root.Repeat == Repeat.None || scope == EditScope.Series);
        return next with
        {
            Root = next.Root with
            {
                TaskId = current.Root.TaskId,
                Calendar = isWhole ? draft.Calendar : current.Root.Calendar,
            },
        };
    }

    private static EventAggregate ChangeFields(
        EventAggregate current, CalendarEvent item, EventDraft draft, EditScope scope, TimeZoneInfo zone, Guid newId)
    {
        if (item.IsException)
        {
            return current with
            {
                Overrides = current.Overrides
                    .Select(o => o.Id == item.Id ? ApplyToOccurrence(draft, o.Id, TimingOf(o)) : o)
                    .ToList(),
            };
        }

        if (current.Root.Repeat == Repeat.None)
        {
            return current with { Root = Apply(draft, current.Root.Id, TimingOf(current.Root)) };
        }

        if (scope == EditScope.Occurrence)
        {
            // Saat değişmediyse serinin saat dilimi korunur.
            var timing = draft.HasSameTime(item)
                ? OccurrenceTiming(current.Root, item, zone)
                : draft.ToTiming(zone);
            return current with { Overrides = [.. current.Overrides, ApplyToOccurrence(draft, newId, timing)] };
        }

        return ChangeSeries(current, item, draft, zone);

        EventTiming TimingOf(EventRecord record) => draft.HasSameTime(item) ? record.Timing : draft.ToTiming(zone);

        EventRecord ApplyToOccurrence(EventDraft changes, Guid id, EventTiming timing) =>
            Apply(changes, id, timing) with
            {
                Repeat = Repeat.None,
                RepeatUntil = null,
                Rule = null,
                OccurrenceDate = item.OccurrenceDate,
            };
    }

    /// <summary>Geriye kayıt kalmıyorsa null.</summary>
    public static EventAggregate? Delete(EventAggregate current, CalendarEvent item, EditScope scope)
    {
        if (item.IsException)
        {
            return current with
            {
                Overrides = current.Overrides.Where(o => o.Id != item.Id).ToList(),
                Skipped = [.. current.Skipped, item.OccurrenceDate!.Value],
            };
        }

        return current.Root.Repeat == Repeat.None || scope == EditScope.Series
            ? null
            : current with { Skipped = [.. current.Skipped, item.OccurrenceDate!.Value] };
    }

    private static EventAggregate ChangeSeries(
        EventAggregate current, CalendarEvent item, EventDraft draft, TimeZoneInfo zone)
    {
        var root = current.Root;
        if (draft.Repeat == Repeat.None)
        {
            // Tekrarı kaldırınca seri, düzenlenen örneğin tarihinde tek etkinliğe döner.
            return new EventAggregate(Apply(draft, root.Id, draft.ToTiming(zone)));
        }

        if (draft.HasSameTime(item))
        {
            return current with { Root = Apply(draft, root.Id, root.Timing) };
        }

        // Kullanıcı bir örneği taşıdı; aynı gün farkı ve yeni saat serinin ilk gününe uygulanır.
        var oldFirst = Occurrences.FirstDate(root.Timing, zone);
        var shownFirst = Occurrences.At(root, oldFirst, zone).Start.Date;
        var start = shownFirst + (draft.Start.Date - item.Start.Date) + draft.Start.TimeOfDay;
        var timing = (draft with { Start = start, End = start + (draft.End - draft.Start) }).ToTiming(zone);

        // Atlanan ve değiştirilen örnekler aynı gün farkıyla kayar, yoksa istisnalar yanlış güne düşer.
        var shift = Occurrences.FirstDate(timing, zone).DayNumber - oldFirst.DayNumber;
        var hasExceptions = current.Overrides.Count + current.Skipped.Count > 0;
        if (shift != 0 && draft.Repeat == Repeat.Custom && !RepeatRules.CanShift(draft.Rule, oldFirst, shift, hasExceptions))
        {
            throw new PlannerDataException(
                L.T("Bu serinin tekrar kuralı belirli günlere bağlı. Seri başka güne taşınamaz; yalnız bu etkinliği taşıyabilirsin."));
        }

        var changed = Apply(draft, root.Id, timing);
        if (draft.RepeatUntil == root.RepeatUntil)
        {
            changed = changed with { RepeatUntil = root.RepeatUntil?.AddDays(shift) };
        }

        return new EventAggregate(changed)
        {
            Overrides = current.Overrides
                .Select(o => o with { OccurrenceDate = o.OccurrenceDate!.Value.AddDays(shift) })
                .ToList(),
            Skipped = current.Skipped.Select(d => d.AddDays(shift)).ToList(),
        };
    }

    private static EventTiming OccurrenceTiming(EventRecord root, CalendarEvent item, TimeZoneInfo zone) =>
        Occurrences.TimingAt(root.Timing, item.OccurrenceDate!.Value, zone);

    private static EventRecord Apply(EventDraft draft, Guid id, EventTiming timing) => new()
    {
        Id = id,
        Title = draft.Title.Trim(),
        Timing = timing,
        Color = draft.Color,
        Location = NullIfBlank(draft.Location),
        Note = NullIfBlank(draft.Note),
        Repeat = draft.Repeat,
        RepeatUntil = draft.Repeat == Repeat.None ? null : draft.RepeatUntil,
        Rule = draft.Repeat == Repeat.Custom ? draft.Rule : null,
        ReminderMinutes = draft.ReminderMinutes,
    };

    private static string? NullIfBlank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
