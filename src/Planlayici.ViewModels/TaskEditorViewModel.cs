using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Planlayici.Core;

namespace Planlayici.App;

public sealed class SubtaskViewModel : ObservableObject
{
    private readonly TaskEditorViewModel _owner;
    private string _title;
    private bool _isDone;

    public SubtaskViewModel(Subtask subtask, TaskEditorViewModel owner)
    {
        _owner = owner;
        Id = subtask.Id;
        _title = subtask.Title;
        _isDone = subtask.IsDone;
        Remove = new RelayCommand(() => _owner.Remove(this));
    }

    public Guid Id { get; }

    public ICommand Remove { get; }

    public string Title
    {
        get => _title;
        set
        {
            if (Set(ref _title, value))
            {
                Raise(nameof(RemoveName));
                _owner.Check();
            }
        }
    }

    public string RemoveName => L.F($"{Title}: alt görevi sil");

    /// <summary>Kayıtlı alt görevin kutusu, görevinki gibi hemen kaydeder.</summary>
    public bool IsDone
    {
        get => _isDone;
        set
        {
            if (_isDone == value)
            {
                return;
            }

            _isDone = value;
            if (!_owner.SaveDone(this))
            {
                _isDone = !value;
            }

            Raise();
        }
    }
}

public sealed record LinkedEvent(string Text, ICommand Open);

/// <summary>Görev ayrıntılarındaki alanlar. Kaydetmez; yalnız taslağı kurar ve denetler.</summary>
public sealed class TaskEditorViewModel : ObservableObject
{
    private readonly Func<Guid, Guid, bool, bool> _saveSubtaskDone;
    private readonly DateOnly _today;
    private readonly Snapshot _original;

    private string _title;
    private TaskPriority _priority;
    private DateOnly? _plannedDate;
    private DateOnly? _dueDate;
    private string? _repeat;
    private string _note;
    private string _newSubtask = "";
    private string? _error;
    private TimeBlockViewModel? _timeBlock;
    private IReadOnlyList<LinkedEvent> _linkedEvents = [];

    /// <param name="saveSubtaskDone">Görev, alt görev, yeni durum; kaydedilemediyse false döner.</param>
    public TaskEditorViewModel(PlannerTask? task, DateOnly today, Func<Guid, Guid, bool, bool> saveSubtaskDone)
    {
        _saveSubtaskDone = saveSubtaskDone;
        _today = today;
        Item = task;
        Id = task?.Id ?? Guid.NewGuid();
        _title = task?.Title ?? "";
        _priority = task?.Priority ?? TaskPriority.Normal;
        _plannedDate = task?.PlannedDate;
        _dueDate = task?.DueDate;
        _repeat = task?.Repeat;
        _note = task?.Note ?? "";
        Subtasks = new ObservableCollection<SubtaskViewModel>(
            (task?.Subtasks ?? []).Select(s => new SubtaskViewModel(s, this)));
        _original = Fields;
        AddSubtask = new RelayCommand(AddNewSubtask);
    }

    public static IReadOnlyList<Choice<TaskPriority>> PriorityChoices { get; } =
    [
        new(TaskPriority.High, L.T("Yüksek")),
        new(TaskPriority.Normal, L.T("Normal")),
        new(TaskPriority.Low, L.T("Düşük")),
    ];

    public static IReadOnlyList<Choice<string>> RepeatChoices { get; } =
    [
        new("", L.T("Tekrarlanmaz")),
        new(RepeatRules.Daily, L.T("Her gün")),
        new(RepeatRules.Weekdays, L.T("Hafta içi her gün")),
        new(RepeatRules.Weekly, L.T("Her hafta")),
        new(RepeatRules.Monthly, L.T("Her ay")),
        new(RepeatRules.Yearly, L.T("Her yıl")),
    ];

    /// <summary>Düzenlenen görev; yeni kayıtta boş.</summary>
    public PlannerTask? Item { get; }

    /// <summary>Yeni görevin kimliği de baştan bellidir: çift tıklanan Kaydet ikinci görev üretmez.</summary>
    public Guid Id { get; }

    public ICommand AddSubtask { get; }

    public string Heading => Item is null ? L.T("Yeni görev") : L.T("Görev ayrıntıları");

    public bool HasTaskChanges => Fields != _original;

    public bool IsDirty => HasTaskChanges || TimeBlock is { IsDirty: true };

    public string Title
    {
        get => _title;
        set => Change(ref _title, value);
    }

    public TaskPriority Priority
    {
        get => _priority;
        set => Change(ref _priority, value);
    }

    public bool HasPlannedDate
    {
        get => _plannedDate is not null;
        set => SetPlannedDate(value ? PlannedDate : null);
    }

    /// <summary>Yapılacağı gün; Google Tasks'taki tarih.</summary>
    public DateOnly PlannedDate
    {
        get => _plannedDate ?? _today;
        set => SetPlannedDate(value);
    }

    public bool HasDueDate
    {
        get => _dueDate is not null;
        set => SetDueDate(value ? DueDate : null);
    }

    public DateOnly DueDate
    {
        get => _dueDate ?? _today;
        set => SetDueDate(value);
    }

    /// <summary>Seçilince tamamlanan görevin yerine sıradaki gelir. Sayılacak bir gün gerekir.</summary>
    public string Repeat
    {
        get => _repeat is null ? "" : RepeatRules.IsMonthly(_repeat) ? RepeatRules.Monthly : _repeat;
        set
        {
            if (value is null || value == Repeat)
            {
                return;
            }

            _repeat = value.Length == 0 ? null : value;
            if (_repeat is not null && _plannedDate is null && _dueDate is null)
            {
                SetPlannedDate(RepeatRules.FirstDay(_repeat, _today));
            }

            Raise();
            Raise(nameof(RepeatHint));
            Check();
        }
    }

    /// <summary>Bitmiş görevde tekrar kalmaz; sıradaki göreve geçmiştir.</summary>
    public bool CanRepeat => Item is not { IsDone: true };

    public string? RepeatHint => _repeat is null ? null : L.T("Tamamlayınca sıradaki kendiliğinden eklenir.");

    public string Note
    {
        get => _note;
        set => Change(ref _note, value);
    }

    public ObservableCollection<SubtaskViewModel> Subtasks { get; }

    /// <summary>Listeye eklenmeden Kaydet'e basılırsa da kaybolmaz.</summary>
    public string NewSubtask
    {
        get => _newSubtask;
        set => Change(ref _newSubtask, value);
    }

    /// <summary>Takvimde bu göreve ayrılmış zamanlar.</summary>
    public IReadOnlyList<LinkedEvent> LinkedEvents
    {
        get => _linkedEvents;
        set
        {
            if (Set(ref _linkedEvents, value))
            {
                Raise(nameof(HasTimeSection));
            }
        }
    }

    /// <summary>Açıksa zaman ayırma alanları görünür ve ana düğme zamanı ayırır.</summary>
    public TimeBlockViewModel? TimeBlock
    {
        get => _timeBlock;
        set
        {
            if (Set(ref _timeBlock, value))
            {
                Raise(nameof(IsPlanning));
                Raise(nameof(IsNotPlanning));
                Raise(nameof(HasTimeSection));
                Raise(nameof(SaveText));
                Error = null;
            }
        }
    }

    public bool IsPlanning => TimeBlock is not null;

    public bool IsNotPlanning => !IsPlanning;

    public bool HasTimeSection => IsPlanning || LinkedEvents.Count > 0;

    public string SaveText => IsPlanning ? L.T("Zamanı ayır") : L.T("Kaydet");

    public string? Error
    {
        get => _error;
        set => Set(ref _error, value);
    }

    private Snapshot Fields => new(
        Title, Priority, _plannedDate, _dueDate, _repeat, Note, NewSubtask.Trim(), string.Join('\n', Subtasks.Select(s => $"{s.Id} {s.Title}")));

    /// <summary>Alanlar geçerliyse taslağı verir; değilse nedenini <see cref="Error"/> içine yazar.</summary>
    public TaskDraft? Read()
    {
        var draft = Build();
        Error = draft.FindError();
        return Error is null ? draft : null;
    }

    /// <summary>Panel bu kaydı mı gösteriyor? Kayıt başka yerden değiştiyse false.</summary>
    public bool Shows(PlannerTask task) => Build().Matches(task);

    internal void Remove(SubtaskViewModel subtask)
    {
        Subtasks.Remove(subtask);
        Check();
    }

    internal bool SaveDone(SubtaskViewModel subtask) =>
        Item?.Subtasks.Any(s => s.Id == subtask.Id) != true || _saveSubtaskDone(Id, subtask.Id, subtask.IsDone);

    internal void Check()
    {
        Error = null;
        Raise(nameof(IsDirty));
    }

    private TaskDraft Build()
    {
        var subtasks = Subtasks.Select(s => new Subtask(s.Id, s.Title, s.IsDone));
        if (!string.IsNullOrWhiteSpace(NewSubtask))
        {
            subtasks = subtasks.Append(new Subtask(Guid.NewGuid(), NewSubtask, false));
        }

        return new TaskDraft
        {
            Title = Title,
            Priority = Priority,
            PlannedDate = _plannedDate,
            DueDate = _dueDate,
            Repeat = _repeat,
            Note = Note,
            Subtasks = subtasks.ToList(),
        };
    }

    private void AddNewSubtask()
    {
        if (!string.IsNullOrWhiteSpace(NewSubtask))
        {
            Subtasks.Add(new SubtaskViewModel(new Subtask(Guid.NewGuid(), NewSubtask.Trim(), false), this));
            NewSubtask = "";
        }
    }

    private void SetPlannedDate(DateOnly? value)
    {
        if (Set(ref _plannedDate, value, nameof(PlannedDate)))
        {
            Raise(nameof(HasPlannedDate));
            Check();
        }
    }

    private void SetDueDate(DateOnly? value)
    {
        if (Set(ref _dueDate, value, nameof(DueDate)))
        {
            Raise(nameof(HasDueDate));
            Check();
        }
    }

    private void Change<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (Set(ref field, value, name))
        {
            Check();
        }
    }

    private sealed record Snapshot(
        string Title, TaskPriority Priority, DateOnly? PlannedDate, DateOnly? DueDate, string? Repeat, string Note, string NewSubtask, string Subtasks);
}
