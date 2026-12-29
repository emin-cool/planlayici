using Planlayici.Core;
using System.Windows.Input;

namespace Planlayici.App;

public enum Section
{
    Calendar,
    Tasks,
    Accounts,
    Settings,
}

/// <summary>Sayfalar arası geçiş ve sayfaya göre değişen kısayollar.</summary>
public sealed class MainViewModel : ObservableObject
{
    private Section _section = Section.Calendar;

    public MainViewModel(
        CalendarViewModel calendar, TasksViewModel tasks, PromptHost prompts,
        AccountsViewModel accounts, ObservableObject settings, bool isDemo)
    {
        Calendar = calendar;
        Tasks = tasks;
        Prompts = prompts;
        Accounts = accounts;
        Settings = settings;
        IsDemo = isDemo;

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
        Calendar.TaskRequested += id =>
        {
            IsTasks = true;
            Tasks.Open(id);
        };
    }

    public CalendarViewModel Calendar { get; }

    public TasksViewModel Tasks { get; }

    public PromptHost Prompts { get; }

    public AccountsViewModel Accounts { get; }

    /// <summary>Ayar sayfası her işletim sisteminde kendi modelini kullanır.</summary>
    public ObservableObject Settings { get; }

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
        Prompts.Dismiss() || (IsCalendar && Calendar.HandleEscape()) || (IsTasks && Tasks.HandleEscape());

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

    private void Select(bool selected, Section section)
    {
        // RadioButton eski bölüm için de false yazar; yalnız seçileni dikkate al.
        if (!selected || _section == section)
        {
            return;
        }

        _section = section;
        Raise(nameof(IsCalendar));
        Raise(nameof(IsTasks));
        Raise(nameof(IsAccounts));
        Raise(nameof(IsSettings));
    }
}
