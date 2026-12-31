using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Listedeki görev. Satıra tıklamak ayrıntıyı açar, yalnız kutu tamamlar.</summary>
public sealed class TaskRowViewModel : ObservableObject
{
    private readonly Action<Guid, bool> _setDone;
    private string _title = "";
    private string _detail = "";
    private bool _isDone;
    private bool _isOverdue;
    private bool _isSelected;

    public TaskRowViewModel(Guid id, Action<Guid> open, Action<Guid, bool> setDone)
    {
        _setDone = setDone;
        Id = id;
        Open = new RelayCommand(() => open(id));
    }

    public Guid Id { get; }

    public ICommand Open { get; }

    public string Title
    {
        get => _title;
        private set => Set(ref _title, value);
    }

    /// <summary>Tarih, öncelik, alt görev ve ayrılan zaman; hiçbiri yoksa boş.</summary>
    public string Detail
    {
        get => _detail;
        private set => Set(ref _detail, value);
    }

    public string Description => Detail.Length == 0 ? Title : $"{Title}, {Detail}";

    public string DoneName => L.F($"{Title}: tamamlandı");

    public bool IsDone
    {
        get => _isDone;
        set
        {
            // Durumu kayıt belirler; yazılamazsa kutu eski haline döner.
            _setDone(Id, value);
            Raise();
        }
    }

    public bool IsOverdue
    {
        get => _isOverdue;
        private set => Set(ref _isOverdue, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    /// <param name="hidesTitle">Gizlilik açıkken yalnız tarih ve öncelik görünür.</param>
    public void Show(PlannerTask task, CalendarEvent? nextBlock, DateOnly today, bool hidesTitle)
    {
        Title = hidesTitle ? L.T("Görev") : task.Title;
        IsOverdue = !task.IsDone && task.DueDate < today;
        Detail = string.Join(" · ", Details(task, nextBlock, today));
        Set(ref _isDone, task.IsDone, nameof(IsDone));
        Raise(nameof(Description));
        Raise(nameof(DoneName));
    }

    private static IEnumerable<string> Details(PlannerTask task, CalendarEvent? nextBlock, DateOnly today)
    {
        if (!task.IsDone && task.PlannedDate is { } planned)
        {
            var day = (planned.DayNumber - today.DayNumber) switch
            {
                0 => L.T("bugün"),
                1 => L.T("yarın"),
                _ => planned.ToString(planned.Year == today.Year ? L.T("d MMM ddd") : "d MMM yyyy", L.Culture),
            };
            yield return L.F($"Yapılacak: {day}");
        }

        if (task.DueDate is { } due)
        {
            var text = due.ToString(due.Year == today.Year ? L.T("d MMM ddd") : "d MMM yyyy", L.Culture);
            yield return (due.DayNumber - today.DayNumber) switch
            {
                < 0 when !task.IsDone => L.F($"Gecikti: {text}"),
                0 => L.T("Bugün"),
                1 => L.T("Yarın"),
                _ => text,
            };
        }

        if (task.Repeat is { } rule)
        {
            yield return RepeatRules.Describe(rule);
        }

        if (task.Priority != TaskPriority.Normal)
        {
            yield return task.Priority == TaskPriority.High ? L.T("Yüksek öncelik") : L.T("Düşük öncelik");
        }

        if (task.Subtasks.Count > 0)
        {
            yield return L.F($"{task.Subtasks.Count(s => s.IsDone)}/{task.Subtasks.Count} alt görev");
        }

        if (nextBlock is not null)
        {
            yield return L.F($"Takvimde {nextBlock.Start.ToString("d MMM HH:mm", L.Culture)}");
        }
    }
}

/// <summary>Yapılacaklar sayfası: liste, arama, ayrıntı paneli, zaman ayırma ve geri alma.</summary>
public sealed class TasksViewModel : ObservableObject
{
    private readonly TaskStore _store;
    private readonly CalendarStore _calendar;
    private readonly TimeProvider _clock;
    private readonly PromptHost _prompts;
    private string _searchText = "";
    private TaskFilter _filter;
    private TaskSort _sort;
    private TaskEditorViewModel? _editor;
    private readonly HashSet<Guid> _justDone = [];
    private bool _hidesDetails;
    private bool _hidesDone;
    private string? _emptyText;
    private string? _message;

    public TasksViewModel(TaskStore store, CalendarStore calendar, TimeProvider clock, PromptHost prompts)
    {
        _store = store;
        _calendar = calendar;
        _clock = clock;
        _prompts = prompts;

        NewTask = new RelayCommand(() => LeaveEditor(() => Editor = Edit(null)));
        Save = new RelayCommand(() => SaveEditor(null));
        Delete = new RelayCommand(DeleteEdited);
        CloseEditor = new RelayCommand(() => LeaveEditor(null));
        PlanTime = new RelayCommand(StartPlanning);
        Cancel = new RelayCommand(() => HandleEscape());
        ClearSearch = new RelayCommand(() => SearchText = "");
        Undo = new RelayCommand(() =>
        {
            if (HasUnsavedChanges)
            {
                LeaveEditor(UndoLast);
            }
            else
            {
                UndoLast(); // Açık panel kapanmaz, geri gelen kaydı gösterir.
            }
        });
        _store.Changed += ShowChanges;
        Refresh();
    }

    /// <summary>Göreve ayrılan zaman takvimde açılsın.</summary>
    public event Action<CalendarEvent>? EventRequested;

    /// <summary>
    /// Görev burada işaretlendi ve listeden kalkacak. Yanlış tıklama geri alınabilsin diye satır,
    /// dinleyen <see cref="DropDone"/> diyene kadar durur.
    /// </summary>
    public event Action? DoneLingers;

    public static IReadOnlyList<Choice<TaskFilter>> FilterChoices { get; } =
    [
        new(TaskFilter.All, L.T("Tüm görevler")),
        new(TaskFilter.Open, L.T("Açık görevler")),
        new(TaskFilter.Due, L.T("Bugün ve geciken")),
        new(TaskFilter.HighPriority, L.T("Yüksek öncelik")),
        new(TaskFilter.Done, L.T("Tamamlananlar")),
    ];

    public static IReadOnlyList<Choice<TaskSort>> SortChoices { get; } =
    [
        new(TaskSort.Added, L.T("Son eklenen")),
        new(TaskSort.DueDate, L.T("Son tarihe göre")),
        new(TaskSort.Priority, L.T("Önceliğe göre")),
    ];

    public ICommand NewTask { get; }
    public ICommand Save { get; }
    public ICommand Delete { get; }
    public ICommand CloseEditor { get; }
    public ICommand PlanTime { get; }

    /// <summary>Zaman ayırma açıksa yalnız onu, değilse paneli kapatır.</summary>
    public ICommand Cancel { get; }
    public ICommand ClearSearch { get; }
    public ICommand Undo { get; }

    public ObservableCollection<TaskRowViewModel> Rows { get; } = [];

    public string SearchText
    {
        get => _searchText;
        set
        {
            Requery(ref _searchText, value);
            Raise(nameof(IsSearching));
        }
    }

    public bool IsSearching => SearchText.Length > 0;

    public TaskFilter Filter
    {
        get => _filter;
        set => Requery(ref _filter, value);
    }

    public TaskSort Sort
    {
        get => _sort;
        set => Requery(ref _sort, value);
    }

    public TaskEditorViewModel? Editor
    {
        get => _editor;
        private set
        {
            if (Set(ref _editor, value))
            {
                Raise(nameof(IsEditing));
                MarkSelected();
            }
        }
    }

    public bool IsEditing => Editor is not null;

    public bool HasUnsavedChanges => Editor is { IsDirty: true };

    /// <summary>Gizlilik: listedeki metinler maskelenir. Açılan görevin ayrıntısı görünür.</summary>
    public bool HidesDetails
    {
        get => _hidesDetails;
        set
        {
            if (Set(ref _hidesDetails, value))
            {
                Message = null;
                Refresh();
            }
        }
    }

    /// <summary>Yapılan görevler listede yer tutmaz; kayıt silinmez.</summary>
    public bool HidesDone
    {
        get => _hidesDone;
        set => Requery(ref _hidesDone, value);
    }

    /// <summary>Liste boşken neden boş olduğu.</summary>
    public string? EmptyText
    {
        get => _emptyText;
        private set => Set(ref _emptyText, value);
    }

    /// <summary>Son işlemin sonucu.</summary>
    public string? Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    public bool CanUndo => _store.CanUndo;

    private DateTime Now => _clock.GetLocalNow().DateTime;

    private DateOnly Today => DateOnly.FromDateTime(Now);

    /// <summary>Gün değişince "Bugün" ve "Gecikti" bilgisi de değişir.</summary>
    public void Refresh()
    {
        var tasks = TaskQuery.Apply(_store.Tasks, SearchText, Filter, Sort, Today)
            .Where(t => !HidesDone || !t.IsDone || _justDone.Contains(t.Id)).ToList();
        foreach (var (index, task) in tasks.Index())
        {
            // Satırlar yeniden kurulmaz, yalnız yer değiştirir.
            var row = Rows.FirstOrDefault(r => r.Id == task.Id);
            if (row is null)
            {
                Rows.Insert(index, row = new TaskRowViewModel(task.Id, Open, SetDone));
            }
            else if (Rows.IndexOf(row) is var old && old != index)
            {
                Rows.Move(old, index);
            }

            row.Show(task, _calendar.LinkedTo(task.Id).FirstOrDefault(e => e.End > Now), Today, HidesDetails);
        }

        while (Rows.Count > tasks.Count)
        {
            Rows.RemoveAt(Rows.Count - 1);
        }

        EmptyText = Rows.Count > 0 ? null
            : _store.Tasks.Count == 0 ? L.T("Henüz görev yok")
            : IsSearching ? L.T("Aramaya uyan görev yok")
            : HidesDone && Filter == TaskFilter.All ? L.T("Yapılacak görev kalmadı")
            : L.T("Bu filtrede görev yok");
        MarkSelected();
    }

    /// <summary>Az önce işaretlenenleri de listeden kaldırır.</summary>
    public void DropDone()
    {
        _justDone.Clear();
        Refresh();
    }

    /// <summary>Pencere öne gelince başka bir pencerenin yazdıkları da görünsün.</summary>
    public void Reload()
    {
        if (Try(_store.Reload))
        {
            Refresh();
            RefreshEditor();
        }
    }

    public void Open(Guid id)
    {
        if (Editor?.Item?.Id == id)
        {
            return;
        }

        LeaveEditor(() =>
        {
            if (_store.Find(id) is { } task)
            {
                Editor = Edit(task);
            }
        });
    }

    /// <summary>Hızlı ekleme: panel açılmadan kaydeder.</summary>
    public bool AddNow(TaskDraft draft)
    {
        if (!Try(() => _store.Add(Guid.NewGuid(), draft)))
        {
            return false;
        }

        // Yeni görev arama ya da filtre yüzünden görünmezse kaydedilmemiş sanılır.
        SearchText = "";
        Filter = TaskFilter.All;
        Message = $"{Shown(draft.Title)} {L.T("eklendi")}.";
        return true;
    }

    /// <summary>
    /// Açık paneli kapatır, sonra <paramref name="then"/> çalışır. Kaydedilmemiş değişiklik varsa önce sorar.
    /// </summary>
    public void LeaveEditor(Action? then)
    {
        void Leave()
        {
            Editor = null;
            then?.Invoke();
        }

        if (HasUnsavedChanges)
        {
            _prompts.AskUnsaved(() => SaveEditor(then ?? (() => { })), Leave);
        }
        else
        {
            Leave();
        }
    }

    /// <summary>Esc sırası: zaman ayırma, ayrıntı paneli, arama. Kapatacak bir şey yoksa false.</summary>
    public bool HandleEscape()
    {
        if (Editor is { IsPlanning: true } editor)
        {
            editor.TimeBlock = null;
        }
        else if (IsEditing)
        {
            LeaveEditor(null);
        }
        else if (IsSearching)
        {
            SearchText = "";
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Görevi, zaman ayırma açıksa bağlı etkinliği de kaydeder. <paramref name="then"/> verilmişse panelden
    /// çıkılıyordur; verilmemişse zaman ayrıldıktan sonra panel açık kalır.
    /// </summary>
    private void SaveEditor(Action? then)
    {
        if (Editor is not { } editor || editor.Read() is not { } draft)
        {
            return;
        }

        var block = editor.TimeBlock;
        var time = block?.Read(draft.Title, editor.Id);
        if (block is not null && time is null)
        {
            return;
        }

        var isNew = editor.Item is null;
        var changed = isNew || editor.HasTaskChanges;
        if (changed && !Try(() => Store(editor, draft)))
        {
            return;
        }

        var title = Shown(draft.Title);
        var result = isNew ? $"{title} {L.T("eklendi")}." : changed ? $"{title} {L.T("kaydedildi")}." : null;
        if (block is not null && time is not null)
        {
            // Görev artık kayıtlı. Etkinlik yazılamazsa seçilen zaman panelde kalır, yeniden denenebilir.
            Editor = Edit(_store.Find(editor.Id));
            Editor.TimeBlock = block;
            var overlap = _calendar.FindOverlap(time, null, EditScope.Series);
            if (!Try(() => _calendar.Add(block.Id, time)))
            {
                return;
            }

            Editor.TimeBlock = null;
            result = L.F($"{title} için {block.Summary} ayrıldı")
                + (overlap is null ? "."
                    : L.F($"; {EventText.DescribeShort(HidesDetails ? overlap.Masked() : overlap)} ile çakışıyor."));
        }

        if (block is null || then is not null)
        {
            Editor = null;
        }

        if (result is not null)
        {
            Message = result;
        }

        then?.Invoke();
    }

    private void Store(TaskEditorViewModel editor, TaskDraft draft)
    {
        if (editor.Item is not null)
        {
            _store.Change(editor.Id, draft);
            return;
        }

        _store.Add(editor.Id, draft);
        if (Rows.All(r => r.Id != editor.Id))
        {
            // Yeni görev arama ya da filtre yüzünden görünmezse kaydedilmemiş sanılır.
            SearchText = "";
            Filter = TaskFilter.All;
        }
    }

    private void DeleteEdited()
    {
        if (Editor?.Item is not { } task)
        {
            return;
        }

        void DeleteTask(bool withEvents)
        {
            if (Try(() => _store.Delete(task.Id, withEvents)))
            {
                Editor = null;
                Message = $"{Shown(task.Title)} {L.T("silindi")}.";
            }
        }

        var linked = _store.CountLinkedEvents(task.Id);
        if (linked == 0)
        {
            DeleteTask(withEvents: false);
            return;
        }

        _prompts.Ask(
            L.T("Göreve ayrılmış zaman var"),
            L.F($"“{task.Title}” takvimde {linked} kayda bağlı. Takvimdeki zaman da silinsin mi?"),
            L.T("Vazgeç"),
            (L.T("Görevi ve zamanı sil"), () => DeleteTask(withEvents: true)),
            (L.T("Yalnız görevi sil"), () => DeleteTask(withEvents: false)));
    }

    private void SetDone(Guid id, bool isDone)
    {
        if (_store.Find(id) is not { } task || task.IsDone == isDone)
        {
            return;
        }

        if (isDone && HidesDone)
        {
            _justDone.Add(id);
        }

        PlannerTask? next = null;
        if (Try(() => next = _store.SetDone(id, isDone)))
        {
            if (isDone && HidesDone)
            {
                DoneLingers?.Invoke();
            }

            Message = $"{Shown(task.Title)} {(isDone ? L.T("tamamlandı") : L.T("yeniden açıldı"))}."
                + ((next?.PlannedDate ?? next?.DueDate) is { } day ? " " + L.F($"Sıradaki: {day.ToString(L.T("d MMM ddd"), L.Culture)}.") : "");
        }
    }

    private void UndoLast()
    {
        string? undone = null;
        if (Try(() => undone = _store.Undo()) && undone is not null)
        {
            Message = HidesDetails ? L.T("Son değişiklik geri alındı.") : L.F($"Geri alındı: {undone}.");
        }
    }

    private void StartPlanning()
    {
        if (Editor is not { } editor)
        {
            return;
        }

        // Yapılacağı gün, yoksa son tarih ilerideyse o günün sabahı; değilse sıradaki yarım saat.
        var now = Now;
        DateOnly? day = editor.HasPlannedDate ? editor.PlannedDate : editor.HasDueDate ? editor.DueDate : null;
        var start = day > Today
            ? day.Value.ToDateTime(new TimeOnly(9, 0))
            : now.Date.AddMinutes((Math.Floor(now.TimeOfDay.TotalMinutes / 30) + 1) * 30);
        editor.TimeBlock = new TimeBlockViewModel(start, draft =>
        {
            var overlap = _calendar.FindOverlap(draft, null, EditScope.Series);
            return HidesDetails ? overlap?.Masked() : overlap;
        });
    }

    private TaskEditorViewModel Edit(PlannerTask? task) =>
        new(task, Today, (id, subtask, isDone) => Try(() => _store.SetSubtaskDone(id, subtask, isDone)))
        {
            LinkedEvents = task is null ? [] : DescribeLinked(task.Id),
        };

    private IReadOnlyList<LinkedEvent> DescribeLinked(Guid taskId) => _calendar.LinkedTo(taskId)
        .Select(e => new LinkedEvent(
            EventText.When(e), new RelayCommand(() => LeaveEditor(() => EventRequested?.Invoke(e)))))
        .ToList();

    /// <summary>Değişiklik takvimden de gelmiş olabilir.</summary>
    private void ShowChanges()
    {
        Message = null;
        Refresh();
        RefreshEditor();
        Raise(nameof(CanUndo));
    }

    /// <summary>Panel eski kaydı göstermesin; yazılmakta olan metne ise dokunulmaz.</summary>
    private void RefreshEditor()
    {
        if (Editor is not { Item: { } item } editor)
        {
            return;
        }

        var task = _store.Find(item.Id);
        if (task is not null && (editor.IsDirty || editor.Shows(task)))
        {
            editor.LinkedEvents = DescribeLinked(task.Id);
        }
        else if (!editor.IsDirty)
        {
            Editor = task is null ? null : Edit(task);
        }
    }

    private string Shown(string title) => HidesDetails ? L.T("Görev") : $"“{title.Trim()}”";

    private void MarkSelected()
    {
        foreach (var row in Rows)
        {
            row.IsSelected = row.Id == Editor?.Item?.Id;
        }
    }

    private void Requery<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (Set(ref field, value, name))
        {
            Refresh();
        }
    }

    /// <summary>Veri hatasını kullanıcıya gösterir; yazılan alanlar kaybolmaz.</summary>
    private bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (PlannerDataException e)
        {
            if (Editor is { } editor)
            {
                editor.Error = e.Message;
            }

            Message = e.Message;
            return false;
        }
    }
}
