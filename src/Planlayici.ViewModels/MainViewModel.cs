using Planlayici.Core;
using System.Windows.Input;

namespace Planlayici.App;

public enum Section
{
    Calendar,
    Tasks,
    Summary,
    Accounts,
    Settings,
}

/// <summary>Sayfalar arası geçiş ve sayfaya göre değişen kısayollar.</summary>
public sealed class MainViewModel : ObservableObject
{
    private Section _section = Section.Calendar;

    public MainViewModel(
        CalendarViewModel calendar, TasksViewModel tasks, PromptHost prompts,
        AccountsViewModel accounts, ObservableObject settings, bool isDemo, TimeProvider? clock = null,
        SummaryViewModel? summary = null, CalendarListViewModel? calendars = null, DataViewModel? data = null)
    {
        Calendar = calendar;
        Tasks = tasks;
        Prompts = prompts;
        Accounts = accounts;
        Settings = settings;
        IsDemo = isDemo;
        Summary = summary;
        Calendars = calendars;
        Data = data;

        Tasks.IsGrouped = true;
        MiniMonth = new MiniMonthViewModel(calendar, day =>
        {
            IsCalendar = true;
            Calendar.GoTo(day);
        });
        QuickAdd = new QuickAddViewModel(clock ?? TimeProvider.System, AddQuickly);
        New = new RelayCommand(() =>
        {
            if (Prompts.IsClosed)
            {
                (IsTasks ? Tasks.NewTask : IsCalendar ? Calendar.NewEvent : null)?.Execute(null);
            }
        });
        Undo = new RelayCommand(() => (IsTasks ? Tasks.Undo : IsCalendar ? Calendar.Undo : null)?.Execute(null));
        Tasks.EventRequested += item =>
        {
            IsCalendar = true;
            Calendar.Reveal(item);
        };
        Calendar.TaskRequested += OpenTask;
        if (Summary is not null)
        {
            Summary.TaskRequested += OpenTask;
        }
    }

    public CalendarViewModel Calendar { get; }

    public TasksViewModel Tasks { get; }

    public PromptHost Prompts { get; }

    public AccountsViewModel Accounts { get; }

    /// <summary>Ayar sayfası her işletim sisteminde kendi modelini kullanır.</summary>
    public ObservableObject Settings { get; }

    public SummaryViewModel? Summary { get; }

    public MiniMonthViewModel MiniMonth { get; }

    /// <summary>Birden çok Google takvimi eşitleniyorsa hangilerinin görüneceği.</summary>
    public CalendarListViewModel? Calendars { get; }

    /// <summary>Menüdeki "yeni sürüm" satırı buradan okur.</summary>
    public DataViewModel? Data { get; }

    public QuickAddViewModel QuickAdd { get; }

    public bool IsDemo { get; }

    public string WindowTitle => IsDemo ? L.T("Planlayıcı – demo") : L.T("Planlayıcı");

    /// <summary>Açık sayfaya göre yeni etkinlik ya da yeni görev.</summary>
    public ICommand New { get; }

    public ICommand Undo { get; }

    public bool IsCalendar
    {
        get => _section == Section.Calendar;
        set => Select(value, Section.Calendar);
    }

    public bool IsTasks
    {
        get => _section == Section.Tasks;
        set => Select(value, Section.Tasks);
    }

    public bool IsSummary
    {
        get => _section == Section.Summary;
        set => Select(value, Section.Summary);
    }

    public bool IsAccounts
    {
        get => _section == Section.Accounts;
        set => Select(value, Section.Accounts);
    }

    public bool IsSettings
    {
        get => _section == Section.Settings;
        set => Select(value, Section.Settings);
    }

    /// <summary>Gece yarısı ve saat dilimi değişikliği.</summary>
    public void RefreshToday()
    {
        var before = Calendar.Today;
        Calendar.RefreshToday();
        Summary?.RefreshToday();
        if (Calendar.Today != before)
        {
            Tasks.Refresh();
        }
    }

    /// <summary>Başka bir pencerenin yazdıkları da görünsün.</summary>
    public void Reload()
    {
        Calendar.Reload();
        Tasks.Reload();
    }

    /// <summary>Esc önce soruyu, sonra açık sayfadaki paneli kapatır.</summary>
    public bool HandleEscape() =>
        Prompts.Dismiss() || CloseQuickAdd() || (IsCalendar && Calendar.HandleEscape()) || (IsTasks && Tasks.HandleEscape());

    /// <summary>İlk açılışta bir kez; ne yapılacağını üç cümlede anlatır.</summary>
    /// <param name="panelTip">Yalnız masaüstü paneli olan sürümde.</param>
    public void Welcome(Preferences preferences, string? panelTip)
    {
        if (IsDemo || preferences.Current.WelcomeShown)
        {
            return;
        }

        preferences.Update(s => s with { WelcomeShown = true });
        var shortcut = OperatingSystem.IsMacOS() ? "⌘K" : "Ctrl+K";
        Prompts.Ask(
            L.T("Planlayıcı'ya hoş geldin"),
            L.F($"{shortcut} ile tek satır yaz: “yarın 15:00 diş hekimi”. Takvimde boş bir saate çift tıklayınca da etkinlik eklenir.")
                + (panelTip is null ? "" : "\n\n" + panelTip)
                + "\n\n" + L.T("Hesap gerekmez; kayıtların yalnız bu bilgisayarda durur. İstersen Hesaplar'dan Google bağlayabilirsin."),
            L.T("Başla"),
            (L.T("Hızlı ekle"), () => QuickAdd.Open.Execute(null)));
    }

    /// <summary>
    /// Kapanmadan önce kaydedilmemiş değişiklikleri sorar. Sorulacak bir şey yoksa true döner;
    /// varsa false döner ve kullanıcı karar verince <paramref name="then"/> çalışır.
    /// </summary>
    public bool CanLeave(Action then)
    {
        if (Calendar.HasUnsavedChanges)
        {
            IsCalendar = true;
            Calendar.LeaveEditor(then);
            return false;
        }

        if (Tasks.HasUnsavedChanges)
        {
            IsTasks = true;
            Tasks.LeaveEditor(then);
            return false;
        }

        return true;
    }

    private void OpenTask(Guid id)
    {
        IsTasks = true;
        Tasks.Open(id);
    }

    private bool AddQuickly(QuickEntry entry)
    {
        // Açık panelde yazılmış bir şey varsa önce o sorulur; hızlı ekleme arkasından tamamlanır.
        if (!CanLeave(() => AddQuickly(entry)))
        {
            return true;
        }

        Calendar.LeaveEditor(null);
        Tasks.LeaveEditor(null);
        if (entry.IsEvent)
        {
            IsCalendar = true;
            return Calendar.AddNow(entry.ToEvent());
        }

        IsTasks = true;
        return Tasks.AddNow(entry.ToTask());
    }

    private bool CloseQuickAdd()
    {
        var wasOpen = QuickAdd.IsOpen;
        QuickAdd.Close.Execute(null);
        return wasOpen;
    }

    private void Select(bool selected, Section section)
    {
        // RadioButton eski bölüm için de false yazar; yalnız seçileni dikkate al.
        if (!selected || _section == section)
        {
            return;
        }

        _section = section;
        Calendar.CloseCard.Execute(null);
        if (Summary is not null)
        {
            Summary.IsOpen = section == Section.Summary;
        }

        Raise(nameof(IsCalendar));
        Raise(nameof(IsTasks));
        Raise(nameof(IsSummary));
        Raise(nameof(IsAccounts));
        Raise(nameof(IsSettings));
    }
}
