using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Planlayici.Core;
using ThemeCatalog = Planlayici.App.Themes;

namespace Planlayici.App;

/// <summary>
/// Masaüstü görünümü: kilit, düzenleme ve zemin. Takvim ile görevler uygulama penceresiyle aynı veriyi
/// kullanır. Kilit güvenlik özelliği değildir.
/// </summary>
public sealed class DesktopViewModel : ObservableObject
{
    /// <summary>Düzenlerken pencere öne gelir; altındaki uygulamalar yazılara karışmasın.</summary>
    private const double EditingOpacity = 0.94;

    private readonly DispatcherTimer _dropDone = new() { Interval = TimeSpan.FromSeconds(4) };
    private bool _isLocked = true;
    private bool _isResizing;
    private string? _notice;
    private string? _layerNotice;
    private string? _syncText;
    private AppearanceSettings _settings;
    private PanelLook _look;

    public DesktopViewModel(
        CalendarViewModel calendar, TasksViewModel tasks, PromptHost prompts, ThemePicker themes, AppearanceSettings settings)
    {
        Calendar = calendar;
        Tasks = tasks;
        Prompts = prompts;
        Themes = themes;
        _settings = settings;
        _look = PanelLook.From(settings);
        ApplyContent();
        _dropDone.Tick += (_, _) =>
        {
            _dropDone.Stop();
            Tasks.DropDone();
        };
        Tasks.DoneLingers += () =>
        {
            // Art arda işaretlerken liste elin altında kaymasın: süre son işaretten sayılır.
            _dropDone.Stop();
            _dropDone.Start();
        };

        ToggleResize = new RelayCommand(() => IsResizing = IsEditing && !IsResizing);
        OpenSettings = new RelayCommand(() => SettingsRequested?.Invoke());

        Calendar.TaskRequested += id => Tasks.Open(id);
        Tasks.EventRequested += item => Calendar.Reveal(item);
        Calendar.PropertyChanged += (_, e) => KeepOneEditor(e, Calendar.IsEditing, Tasks.HasUnsavedChanges, Tasks.LeaveEditor);
        Tasks.PropertyChanged += (_, e) => KeepOneEditor(e, Tasks.IsEditing, Calendar.HasUnsavedChanges, Calendar.LeaveEditor);
        ThemeCatalog.Applied += RaiseBrushes;
    }

    /// <summary>Ayarlar uygulama penceresinde açılır.</summary>
    public event Action? SettingsRequested;

    public CalendarViewModel Calendar { get; }

    public TasksViewModel Tasks { get; }

    public PromptHost Prompts { get; }

    public ThemePicker Themes { get; }

    public ICommand ToggleResize { get; }

    public ICommand OpenSettings { get; }

    public AppearanceSettings Settings
    {
        get => _settings;
        set
        {
            if (Set(ref _settings, value))
            {
                _look = PanelLook.From(value);
                ApplyContent();
                Raise(nameof(LookNotice));
                Raise(nameof(TextScale));
                Raise(nameof(CanTick));
                Raise(nameof(LockHint));
                RaiseBrushes();
            }
        }
    }

    public bool IsLocked
    {
        get => _isLocked;
        private set
        {
            if (Set(ref _isLocked, value))
            {
                IsResizing = false;
                Raise(nameof(IsEditing));
                Raise(nameof(CanTick));
                Raise(nameof(LockHint));
                RaiseBrushes();
            }
        }
    }

    public bool IsEditing => !IsLocked;

    public bool CanTick => IsEditing || Settings.TicksWhenLocked;

    public string LockHint => IsEditing ? L.T("Kilitle (Esc)") : L.F($"Kilitli. Düzenlemek için {Settings.Hotkey}");

    /// <summary>Boyut ve yer düzenleme; yalnız kilit açıkken.</summary>
    public bool IsResizing
    {
        get => _isResizing;
        private set => Set(ref _isResizing, value);
    }

    /// <summary>Kısayol çakışması ya da kaydedilemeyen yerleşim.</summary>
    public string? Notice
    {
        get => _notice;
        set => Set(ref _notice, value);
    }

    /// <summary>Panel masaüstüne yerleşemediyse nedeni.</summary>
    public string? LayerNotice
    {
        get => _layerNotice;
        set => Set(ref _layerNotice, value);
    }

    public string? LookNotice => _look.Notice;

    /// <summary>Takvim ile görev listesi aynı alana, bu ölçekte çizilir; saat ve gün sütunları yine sığar.</summary>
    public Transform TextScale
    {
        get
        {
            var scale = new ScaleTransform(Settings.TextSize / 100, Settings.TextSize / 100);
            scale.Freeze();
            return scale;
        }
    }

    /// <summary>Yalnız gerçekten bağlı hesaplar; bağlantı yoksa boş.</summary>
    public string? SyncText
    {
        get => _syncText;
        set => Set(ref _syncText, value);
    }

    public Brush? ImageBrush => _look.Image is { } image
        ? Frozen(new ImageBrush(image) { Stretch = Stretch.UniformToFill })
        : null;

    public Brush TintBrush
    {
        get
        {
            if (IsGlass)
            {
                var film = IsEditing
                    ? GlassLook.Palette(Settings, ThemeCatalog.Current).Color("AppBackground")
                    : GlassLook.Film(Settings);
                film.A = (byte)Math.Round(255 * (IsEditing ? EditingOpacity : GlassLook.FilmOpacity(Settings.Transparency)));
                return Frozen(new SolidColorBrush(film));
            }

            var opacity = _look.TintOpacity(ThemeCatalog.Current, Settings.Transparency);
            var color = ThemeCatalog.Current.Color("AppBackground");
            color.A = (byte)Math.Ceiling(255 * (IsEditing ? Math.Max(opacity, EditingOpacity) : opacity));
            return Frozen(new SolidColorBrush(color));
        }
    }

    public bool IsGlass => Settings.Background == PanelBackground.Glass;

    /// <summary>Camda panelin kendi renkleri; boşsa uygulamanın teması geçerlidir.</summary>
    public ResourceDictionary? PanelResources => IsGlass
        ? GlassLook.Resources(Settings, ThemeCatalog.Current, IsEditing)
        : null;

    /// <summary>Kısayol, kilit simgesi ve tepsi menüsü. Soru açıkken önce o yanıtlanır.</summary>
    public void ToggleLock()
    {
        if (IsLocked)
        {
            IsLocked = false;
        }
        else if (Prompts.IsClosed && CanLeave(Lock))
        {
            Lock();
        }
    }

    /// <summary>Esc sırası: soru, boyut düzenleme, açık düzenleyici, kilit.</summary>
    public void HandleEscape()
    {
        if (Prompts.Dismiss())
        {
            return;
        }

        if (IsResizing)
        {
            IsResizing = false;
        }
        else if (IsEditing && !Calendar.HandleEscape() && !Tasks.HandleEscape())
        {
            Lock();
        }
    }

    /// <summary>Kaydedilmemiş değişiklik varsa sorar ve false döner; karar verilince <paramref name="then"/> çalışır.</summary>
    public bool CanLeave(Action then)
    {
        if (Calendar.HasUnsavedChanges)
        {
            Calendar.LeaveEditor(() => LeaveOther(then));
            return false;
        }

        if (Tasks.HasUnsavedChanges)
        {
            Tasks.LeaveEditor(then);
            return false;
        }

        return true;
    }

    private void LeaveOther(Action then)
    {
        if (CanLeave(then))
        {
            then();
        }
    }

    private void Lock()
    {
        Calendar.LeaveEditor(null);
        Tasks.LeaveEditor(null);
        IsLocked = true;

        // Kilitliyken gezinme yok; panel hep içinde bulunulan haftayı gösterir.
        Calendar.GoToToday.Execute(null);
    }

    /// <summary>İki ayrıntı paneli üst üste binmesin; yazılmış metin varsa ikisi de açık kalır.</summary>
    private static void KeepOneEditor(PropertyChangedEventArgs e, bool isOpen, bool otherIsDirty, Action<Action?> leaveOther)
    {
        if (e.PropertyName == nameof(CalendarViewModel.IsEditing) && isOpen && !otherIsDirty)
        {
            leaveOther(null);
        }
    }

    private void ApplyContent()
    {
        Calendar.HidesDetails = Tasks.HidesDetails = Settings.HidesDetails;
        Calendar.HidesPastDays = Settings.HidesPastDays;
        Calendar.HiddenCalendars = Settings.HiddenCalendars;
        Tasks.HidesDone = Settings.HidesDone;
    }

    private void RaiseBrushes()
    {
        Raise(nameof(ImageBrush));
        Raise(nameof(TintBrush));
        Raise(nameof(IsGlass));
        Raise(nameof(PanelResources));
    }

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
