using System.Windows.Input;
using Planlayici.Core;

namespace Planlayici.App;

public enum CalendarMode
{
    Day,
    Week,
    Month,
}

/// <summary>Arama panelindeki satır.</summary>
public sealed class SearchResult(CalendarEvent item, CalendarEvent shown, DateTime now, Action open)
{
    public string Title { get; } = shown.Title;

    public string When { get; } = EventText.When(item);

    public string? Place { get; } = shown.Location;

    public string BrushKey { get; } = $"{item.Color}Strip";

    /// <summary>Geçmiş etkinlik soluk görünür.</summary>
    public bool IsPast { get; } = item.End <= now;

    public string Description { get; } = EventText.Describe(shown);

    public ICommand Open { get; } = new RelayCommand(open);
}

/// <summary>Etkinliğe basınca yanında açılan küçük kart; düzenleme ayrı bir adımdır.</summary>
public sealed class EventCard(CalendarEvent item)
{
    public CalendarEvent Item { get; } = item;

    public string Title => Item.Title;

    public string When => EventText.When(Item);

    public string? Place => Item.Location;

    public string? Reminder => EventEditorViewModel.ReminderText(Item.ReminderMinutes);

    public string BrushKey => $"{Item.Color}Strip";
}

/// <summary>Takvim sayfası: gezinti, ayrıntı paneli, kaydetme, sorular ve geri alma.</summary>
public sealed class CalendarViewModel : ObservableObject
{
    private const int MostResults = 60;

    private readonly CalendarStore _store;
    private readonly TimeProvider _clock;
    private readonly PromptHost _prompts;
    private CalendarMode _mode = CalendarMode.Week;
    private DateOnly _today;
    private DateOnly _date;
    private IReadOnlyList<CalendarEvent> _events = [];
    private EventEditorViewModel? _editor;
    private EventCard? _card;
    private IReadOnlyList<CalendarEvent> _items = [];
    private bool _hidesDetails;
    private bool _hidesPastDays;
    private string? _message;
    private DateTime _now;
    private IReadOnlySet<string> _hiddenCalendars = new HashSet<string>();
    private bool _isSearching;
    private string _searchText = "";

    public CalendarViewModel(CalendarStore store, TimeProvider clock, PromptHost prompts)
    {
        _store = store;
        _clock = clock;
        _prompts = prompts;
        _today = _date = ReadToday();
        _now = ReadNow();

        Previous = new RelayCommand(() => Step(-1));
        Next = new RelayCommand(() => Step(1));
        GoToToday = new RelayCommand(() =>
        {
            RefreshToday();
            Date = Today;
        });
        NewEvent = new RelayCommand(AddAtDefaultTime);
        Save = new RelayCommand(() => SaveEditor(null));
        Delete = new RelayCommand(DeleteEdited);
        CloseEditor = new RelayCommand(() => LeaveEditor(null));
        Undo = new RelayCommand(() => LeaveEditor(UndoLast));
        OpenTask = new RelayCommand(() =>
        {
            if (Editor?.Task is { } task)
            {
                LeaveEditor(() => TaskRequested?.Invoke(task.Id));
            }
        });
        OpenSearch = new RelayCommand(() => LeaveEditor(() => IsSearching = true));
        CloseSearch = new RelayCommand(() => IsSearching = false);
        EditCard = new RelayCommand(() => WithCard(Open));
        CopyCard = new RelayCommand(() => WithCard(item =>
        {
            Card = null;
            Copy(item);
        }));
        DeleteCard = new RelayCommand(() => WithCard(Remove));
        CloseCard = new RelayCommand(() => Card = null);
        _store.Changed += ShowChanges;
        ShowEvents();
    }

    /// <summary>Etkinliğin bağlı olduğu görev görev sayfasında açılsın.</summary>
    public event Action<Guid>? TaskRequested;

    public ICommand Previous { get; }
    public ICommand Next { get; }
    public ICommand GoToToday { get; }
    public ICommand NewEvent { get; }
    public ICommand Save { get; }
    public ICommand Delete { get; }
    public ICommand CloseEditor { get; }
    public ICommand Undo { get; }
    public ICommand OpenTask { get; }
    public ICommand OpenSearch { get; }
    public ICommand CloseSearch { get; }
    public ICommand EditCard { get; }
    public ICommand CopyCard { get; }
    public ICommand DeleteCard { get; }
    public ICommand CloseCard { get; }

    public CalendarMode Mode
    {
        get => _mode;
        set
        {
            if (Set(ref _mode, value))
            {
                RaiseRange();
            }
        }
    }

    public bool ShowsHours => Mode != CalendarMode.Month;

    public bool ShowsMonth => Mode == CalendarMode.Month;

    public DateOnly Today
    {
        get => _today;
        private set => Set(ref _today, value);
    }

    /// <summary>Dakikasıyla şu an; bugünün sütunundaki çizgi buradadır.</summary>
    public DateTime Now
    {
        get => _now;
        private set => Set(ref _now, value);
    }

    /// <summary>Bakılan gün; hafta ve ay bu günü içerir.</summary>
    public DateOnly Date
    {
        get => _date;
        private set
        {
            if (Set(ref _date, value))
            {
                RaiseRange();
            }
        }
    }

    public IReadOnlyList<DateOnly> Days => Mode switch
    {
        CalendarMode.Day => [Date],
        CalendarMode.Week => WeekRange.Containing(Date).Days,
        _ => MonthGrid.Days(Date),
    };

    public string RangeTitle => Mode switch
    {
        CalendarMode.Day => Date.ToString(L.T("d MMMM dddd"), L.Culture),
        CalendarMode.Week => WeekRange.Containing(Date).ShortTitle,
        _ => Date.ToString("MMMM", L.Culture),
    };

    public string YearTitle => Mode == CalendarMode.Week
        ? WeekRange.Containing(Date).YearTitle
        : Date.Year.ToString(L.Culture);

    public string PreviousName => L.F($"Önceki {RangeName}");

    public string NextName => L.F($"Sonraki {RangeName}");

    /// <summary>Gizlilik: metinler maskelenir, zaman ve renk kalır. Açılan etkinliğin ayrıntısı görünür.</summary>
    public bool HidesDetails
    {
        get => _hidesDetails;
        set
        {
            if (Set(ref _hidesDetails, value))
            {
                _message = null;
                ShowEvents();
            }
        }
    }

    /// <summary>
    /// Haftada bugünden önceki günlerin sütunu yerinde kalır ama boş görünür. Önceki haftalar ve özellikle
    /// açılan geçmiş bir günün haftası dolu görünür.
    /// </summary>
    public bool HidesPastDays
    {
        get => _hidesPastDays;
        set
        {
            if (Set(ref _hidesPastDays, value))
            {
                RaiseRange();
            }
        }
    }

    /// <summary>Gizlenen takvimler; ana takvimin anahtarı "" dir. Yalnız gösterimi etkiler.</summary>
    public IReadOnlyList<string>? HiddenCalendars
    {
        set
        {
            var next = (value ?? []).ToHashSet();
            if (!next.SetEquals(_hiddenCalendars))
            {
                _hiddenCalendars = next;
                _message = null;
                ShowEvents();
                Raise(nameof(SearchResults));
            }
        }
    }

    /// <summary>Arama paneli; açılan sonuç ayrıntı panelini üstüne getirir, kapanınca arama geri görünür.</summary>
    public bool IsSearching
    {
        get => _isSearching;
        private set
        {
            if (Set(ref _isSearching, value))
            {
                Raise(nameof(ShowsSearch));
                SearchText = "";
            }
        }
    }

    public bool ShowsSearch => IsSearching && !IsEditing;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value))
            {
                RaiseSearch();
            }
        }
    }

    public IReadOnlyList<SearchResult> SearchResults => !IsSearching ? [] : _store.Search(SearchText, MostResults * 2)
        .Where(IsShown).Take(MostResults)
        .Select(e => new SearchResult(e, HidesDetails ? e.Masked() : e, Now, () => Reveal(e))).ToList();

    /// <summary>Sonuç yokken ne yapılacağı ya da neden boş olduğu.</summary>
    public string? SearchHint => string.IsNullOrWhiteSpace(SearchText)
        ? L.T("Başlık, yer ya da nottan bir sözcük yaz.")
        : SearchResults.Count == 0 ? L.F($"“{SearchText.Trim()}” ile eşleşen etkinlik yok.") : null;

    /// <summary>Görünen günlerdeki etkinlikler.</summary>
    public IReadOnlyList<CalendarEvent> Events
    {
        get => _events;
        private set
        {
            // Değişmeyen liste yeniden çizilmez; klavye odağı ve sürükleme yerinde kalır.
            if (!_events.SequenceEqual(value))
            {
                _events = value;
                Raise();
            }
        }
    }

    public EventEditorViewModel? Editor
    {
        get => _editor;
        private set
        {
            if (Set(ref _editor, value))
            {
                Raise(nameof(IsEditing));
                Raise(nameof(Selected));
                Raise(nameof(ShowsSearch));
            }
        }
    }

    public bool IsEditing => Editor is not null;

    /// <summary>Basılan etkinliğin kartı; ayrıntı paneliyle birlikte açık olmaz.</summary>
    public EventCard? Card
    {
        get => _card;
        private set
        {
            if (Set(ref _card, value))
            {
                Raise(nameof(HasCard));
                Raise(nameof(Selected));
            }
        }
    }

    public bool HasCard => Card is not null;

    /// <summary>Ayrıntısı ya da kartı açık olan etkinlik.</summary>
    public CalendarEvent? Selected => Editor?.Item ?? Card?.Item;

    public bool HasUnsavedChanges => Editor is { IsDirty: true };

    /// <summary>Son işlemin sonucu; yoksa boş aralık bilgisi.</summary>
    public string? Message => _message
        ?? (Events.Count > 0 ? null
            : EmptyBefore > Days[0] ? L.T("Kalan günlerde kayıt yok")
            : L.F($"Bu {RangeName} kayıt yok"));

    public bool CanUndo => _store.CanUndo;

    /// <summary>Geçen günler gizliyken bugün: ondan önceki sütunlar boş çizilir. Gizlenmiyorsa null.</summary>
    public DateOnly? EmptyBefore =>
        HidesPastDays && Mode == CalendarMode.Week && Date >= Today && WeekRange.Containing(Date).Contains(Today) ? Today : null;

    public bool CanPaste => _store.Copied is not null;

    private string RangeName => Mode switch
    {
        CalendarMode.Day => L.T("gün"),
        CalendarMode.Week => L.T("hafta"),
        _ => L.T("ay"),
    };

    /// <summary>Gece yarısı ve saat dilimi değişikliğini yakalar; bakılan aralık değişmez.</summary>
    public void RefreshToday()
    {
        var before = Today;
        Today = ReadToday();
        Now = ReadNow();
        if (!HidesPastDays || before == Today)
        {
            ShowEvents();
            return;
        }

        // Dün de artık geçen gün: bugüne bakılıyorsa aynı haftada yeni güne geçilir.
        if (_date == before && WeekRange.Containing(before).Contains(Today))
        {
            _date = Today;
            Raise(nameof(Date));
        }

        RaiseRange();
    }

    /// <summary>Pencere öne gelince başka bir pencerenin yazdıkları da görünsün.</summary>
    public void Reload()
    {
        if (Try(_store.Reload))
        {
            RefreshToday();
        }
    }

    public void ShowDay(DateOnly day)
    {
        _mode = CalendarMode.Day;
        _date = day;
        Raise(nameof(Mode));
        Raise(nameof(Date));
        RaiseRange();
    }

    /// <summary>Haftayı ya da ayı verilen güne götürür; görünüm değişmez.</summary>
    public void GoTo(DateOnly day) => LeaveEditor(() => Date = day);

    /// <summary>Etkinliğin kartını açar; kartı açık etkinliğe yeniden basınca (çift tıklama) düzenleme açılır.</summary>
    public void ShowCard(CalendarEvent item)
    {
        if (item.IsSameAs(Selected))
        {
            Open(item);
            return;
        }

        LeaveEditor(() => Card = Find(item) is { } current ? new EventCard(current) : null);
    }

    public void Open(CalendarEvent item)
    {
        if (item.IsSameAs(Editor?.Item))
        {
            return;
        }

        LeaveEditor(() =>
        {
            if (Find(item) is { } current)
            {
                Editor = new EventEditorViewModel(
                    EventDraft.From(current),
                    current,
                    draft => Shown(_store.FindOverlap(draft, current, EditScope.Occurrence)),
                    _store.Calendars)
                {
                    Task = _store.TaskOf(current),
                };
            }
        });
    }

    /// <summary>Etkinliğin gününe gider ve ayrıntısını açar.</summary>
    public void Reveal(CalendarEvent item) => LeaveEditor(() =>
    {
        Date = DateOnly.FromDateTime(item.Start);
        Open(item);
    });

    public void Add(DateTime start, DateTime end) => LeaveEditor(() =>
        Editor = new EventEditorViewModel(
            new EventDraft { Title = "", Start = start, End = end },
            null,
            draft => Shown(_store.FindOverlap(draft, null, EditScope.Series)),
            _store.Calendars));

    /// <summary>Hızlı ekleme: panel açılmadan kaydeder ve etkinliğin gününe gider.</summary>
    public bool AddNow(EventDraft draft)
    {
        var overlap = _store.FindOverlap(draft, null, EditScope.Series);
        if (!Try(() => _store.Add(Guid.NewGuid(), draft)))
        {
            return false;
        }

        Date = DateOnly.FromDateTime(draft.Start);
        Finish(draft.Title, L.T("eklendi"), overlap);
        return true;
    }

    /// <summary>Sürükleme ve boyutlandırmanın sonucu.</summary>
    public void Move(CalendarEvent item, DateTime start, DateTime end)
    {
        if ((item.Start, item.End) == (start, end))
        {
            return;
        }

        LeaveEditor(() =>
        {
            // Açık değişiklikler az önce kaydedilmiş olabilir; eski başlığı geri yazma.
            if (Find(item) is not { } current)
            {
                return;
            }

            var draft = EventDraft.From(current) with { Start = start, End = end };
            ChooseScope(
                current,
                L.T("Tekrarlayan etkinliği taşı"),
                L.T("Yalnız bu etkinlik mi, serinin tamamı mı değişsin?"),
                scope => Commit(current, draft, scope, L.T("taşındı")));
        });
    }

    /// <summary>Ayrıntı açılmadan renk değiştirir; tekrarlayan etkinlikte kapsamı sorar.</summary>
    public void Recolor(CalendarEvent item, EventColor color) => LeaveEditor(() =>
    {
        if (Find(item) is not { } current || current.Color == color)
        {
            return;
        }

        var draft = EventDraft.From(current) with { Color = color };
        ChooseScope(
            current,
            L.T("Tekrarlayan etkinliğin rengi"),
            L.T("Yalnız bu etkinlik mi, serinin tamamı mı değişsin?"),
            scope =>
            {
                if (Try(() => _store.Change(current, draft, scope)))
                {
                    Finish(current.Title, L.T("yeni renginde"), null);
                }
            });
    });

    public void Copy(CalendarEvent item)
    {
        // Ekrandaki kayıt maskeli olabilir; gerçeği kopyalanır.
        if (Find(item) is { } current)
        {
            _store.Copied = current;
            Report($"{Named(current.Title)} {L.T("kopyalandı. Yapıştırmak için boş bir yere sağ tıkla.")}");
        }
    }

    /// <summary>
    /// Kopyayı verilen saate ekler; süresi, rengi, yeri, notu ve hatırlatması aynı kalır.
    /// Seriden kopyalanan tek etkinliktir, görev bağı da taşınmaz.
    /// </summary>
    public void Paste(DateTime start) => LeaveEditor(() =>
    {
        if (_store.Copied is not { } copied)
        {
            return;
        }

        start = copied.IsAllDay ? start.Date : start;
        var draft = EventDraft.From(copied) with
        {
            Start = start,
            End = start + (copied.End - copied.Start),
            Repeat = Repeat.None,
            RepeatUntil = null,
            Rule = null,
        };
        var overlap = _store.FindOverlap(draft, null, EditScope.Series);
        if (Try(() => _store.Add(Guid.NewGuid(), draft)))
        {
            ShowDayOf(draft);
            Finish(draft.Title, L.T("yapıştırıldı"), overlap);
        }
    });

    /// <summary>Ay görünümünde saat seçilmez; etkinliğin kendi saati kalır.</summary>
    public void PasteOn(DateOnly day)
    {
        if (_store.Copied is { } copied)
        {
            Paste(day.ToDateTime(TimeOnly.FromDateTime(copied.Start)));
        }
    }

    /// <summary>
    /// Açık paneli kapatır, sonra <paramref name="then"/> çalışır. Kaydedilmemiş değişiklik varsa önce sorar.
    /// </summary>
    public void LeaveEditor(Action? then)
    {
        if (!HasUnsavedChanges)
        {
            Editor = null;
            Card = null;
            then?.Invoke();
            return;
        }

        _prompts.AskUnsaved(() => SaveEditor(then), () =>
        {
            Editor = null;
            then?.Invoke();
        });
    }

    /// <summary>Esc önce kartı, sonra ayrıntı panelini, sonra aramayı kapatır. Kapatacak bir şey yoksa false.</summary>
    public bool HandleEscape()
    {
        if (HasCard)
        {
            Card = null;
            return true;
        }

        if (IsEditing)
        {
            LeaveEditor(null);
            return true;
        }

        if (IsSearching)
        {
            IsSearching = false;
            return true;
        }

        return false;
    }

    private void SaveEditor(Action? then)
    {
        if (Editor is not { } editor || editor.Read() is not { } draft)
        {
            return;
        }

        if (editor.Item is not { } item)
        {
            var overlap = _store.FindOverlap(draft, null, EditScope.Series);
            if (Try(() => _store.Add(editor.NewId, draft)))
            {
                ShowDayOf(draft);
                Finish(draft.Title, L.T("eklendi"), overlap);
                then?.Invoke();
            }

            return;
        }

        if (!editor.IsDirty)
        {
            Editor = null;
            then?.Invoke();
            return;
        }

        void CommitWith(EditScope scope)
        {
            if (Commit(item, draft, scope, L.T("kaydedildi")))
            {
                then?.Invoke();
            }
        }

        if (item.Repeat != Repeat.None && (editor.ChangesRepeat || editor.ChangesCalendar))
        {
            _prompts.Ask(
                L.T("Bütün seri değişecek"),
                editor.ChangesRepeat
                    ? L.T("Tekrar ayarı tek bir etkinlik için değiştirilemez.")
                    : L.T("Takvim tek bir etkinlik için değiştirilemez."),
                L.T("Vazgeç"),
                (L.T("Seriyi değiştir"), () => CommitWith(EditScope.Series)));
        }
        else
        {
            ChooseScope(
                item,
                L.T("Tekrarlayan etkinliği kaydet"),
                L.T("Yalnız bu etkinlik mi, serinin tamamı mı değişsin?"),
                CommitWith);
        }
    }

    private void DeleteEdited()
    {
        if (Editor?.Item is { } item)
        {
            DeleteNow(item);
        }
    }

    /// <summary>Ayrıntı açılmadan siler (Delete tuşu); Geri al ile döner.</summary>
    public void Remove(CalendarEvent item) => LeaveEditor(() =>
    {
        if (Find(item) is { } current)
        {
            DeleteNow(current);
        }
    });

    private void DeleteNow(CalendarEvent item) =>
        ChooseScope(
            item,
            L.T("Tekrarlayan etkinliği sil"),
            L.T("Yalnız bu etkinlik mi, serinin tamamı mı silinsin?"),
            scope =>
            {
                if (Try(() => _store.Delete(item, scope)))
                {
                    Finish(item.Title, scope == EditScope.Series ? L.T("serisi silindi") : L.T("silindi"), null);
                }
            });

    private void UndoLast()
    {
        string? undone = null;
        if (Try(() => undone = _store.Undo()) && undone is not null)
        {
            Report(HidesDetails ? L.T("Son değişiklik geri alındı.") : L.F($"Geri alındı: {undone}."));
        }
    }

    /// <summary>Değişiklik görev sayfasından da gelmiş olabilir; açık panel eski kaydı göstermesin.</summary>
    private void ShowChanges()
    {
        _message = null;
        ShowEvents();
        Raise(nameof(CanUndo));
        if (IsSearching)
        {
            RaiseSearch();
        }

        if (Editor is { IsDirty: false, Item: { } item } && Find(item) != item)
        {
            Editor = null;
        }
    }

    private bool Commit(CalendarEvent item, EventDraft draft, EditScope scope, string done)
    {
        var overlap = _store.FindOverlap(draft, item, scope);
        if (!Try(() => _store.Change(item, draft, scope)))
        {
            return false;
        }

        ShowDayOf(draft);
        Finish(draft.Title, done, overlap);
        return true;
    }

    private void Finish(string title, string done, CalendarEvent? overlap)
    {
        Editor = null;
        var text = $"{Named(title)} {done}";
        Report(Shown(overlap) is not { } other ? $"{text}." : L.F($"{text}; {EventText.DescribeShort(other)} ile çakışıyor."));
    }

    private string Named(string title) => HidesDetails ? L.T("Etkinlik") : $"“{title.Trim()}”";

    /// <summary>Boş görünen bir güne yazılan kayıt kaybolmuş sanılmasın; o hafta dolu gösterilir.</summary>
    private void ShowDayOf(EventDraft draft)
    {
        if (DateOnly.FromDateTime(draft.Start) is var day && day < EmptyBefore)
        {
            Date = day;
        }
    }

    private void Report(string message)
    {
        _message = message;
        ShowEvents();
        Raise(nameof(CanUndo));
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

            Report(e.Message);
            return false;
        }
    }

    private void ChooseScope(CalendarEvent item, string title, string detail, Action<EditScope> action)
    {
        if (item.Repeat == Repeat.None)
        {
            action(EditScope.Occurrence);
            return;
        }

        _prompts.Ask(
            title,
            detail,
            L.T("Vazgeç"),
            (L.T("Yalnız bu etkinlik"), () => action(EditScope.Occurrence)),
            (L.T("Tüm seri"), () => action(EditScope.Series)));
    }

    private CalendarEvent? Find(CalendarEvent item) => _items.FirstOrDefault(item.IsSameAs);

    private void AddAtDefaultTime()
    {
        var start = Date.ToDateTime(new TimeOnly(9, 0));
        if (Days.Contains(Today))
        {
            // Bugün görünüyorsa sıradaki yarım saat.
            var now = _clock.GetLocalNow().DateTime;
            start = now.Date.AddMinutes((Math.Floor(now.TimeOfDay.TotalMinutes / 30) + 1) * 30);
        }

        Add(start, start.AddHours(1));
    }

    private void Step(int direction) => Date = Mode switch
    {
        CalendarMode.Day => Date.AddDays(direction),
        CalendarMode.Week => Date.AddDays(7 * direction),
        _ => new DateOnly(Date.Year, Date.Month, 1).AddMonths(direction),
    };

    private void WithCard(Action<CalendarEvent> action)
    {
        if (Card is { } card)
        {
            action(card.Item);
        }
    }

    private void RaiseRange()
    {
        _message = null;
        Card = null;
        ShowEvents();
        Raise(nameof(Days));
        Raise(nameof(EmptyBefore));
        Raise(nameof(RangeTitle));
        Raise(nameof(YearTitle));
        Raise(nameof(PreviousName));
        Raise(nameof(NextName));
        Raise(nameof(ShowsHours));
        Raise(nameof(ShowsMonth));
    }

    private void ShowEvents()
    {
        var days = Days;
        _items = _store.Between(EmptyBefore ?? days[0], days[^1].AddDays(1));
        if (_hiddenCalendars.Count > 0)
        {
            _items = _items.Where(IsShown).ToList();
        }

        Events = HidesDetails ? _items.Select(e => e.Masked()).ToList() : _items;
        if (Card is { } card && Find(card.Item) is var current && current != card.Item)
        {
            // Etkinlik başka yerden değişmiş ya da silinmiş olabilir.
            Card = current is null ? null : new EventCard(current);
        }

        Raise(nameof(Message));
    }

    private bool IsShown(CalendarEvent item) => !_hiddenCalendars.Contains(item.Calendar ?? "");

    private void RaiseSearch()
    {
        Raise(nameof(SearchResults));
        Raise(nameof(SearchHint));
    }

    private CalendarEvent? Shown(CalendarEvent? item) => HidesDetails ? item?.Masked() : item;

    private DateTime ReadNow()
    {
        var now = _clock.GetLocalNow().DateTime;
        return now.Date.AddMinutes(Math.Floor(now.TimeOfDay.TotalMinutes));
    }

    private DateOnly ReadToday()
    {
        TimeZoneInfo.ClearCachedData();
        return DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
    }
}
