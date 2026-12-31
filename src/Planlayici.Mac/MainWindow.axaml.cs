using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Planlayici.App;
using CalendarMode = Planlayici.App.CalendarMode;

namespace Planlayici.Mac;

public partial class MainWindow : Window
{
    /// <summary>Bundan dar sayfada ayrıntı paneli takvimi daraltmaz, üstüne biner.</summary>
    private const double SideBySideWidth = 860;

    private readonly MainViewModel _main;

    /// <summary>XAML derleyicisi parametresiz kurucu ister; uygulama diğerini kullanır.</summary>
    public MainWindow() => throw new NotSupportedException();

    public MainWindow(MainViewModel viewModel)
    {
        _main = viewModel;
        DataContext = viewModel;
        InitializeComponent();

        var calendar = viewModel.Calendar;
        Hours.EventActivated += calendar.Open;
        Hours.EventMoved += calendar.Move;
        Hours.RangeRequested += calendar.Add;
        Hours.DayRequested += calendar.ShowDay;
        Month.EventActivated += calendar.Open;
        Month.EventMoved += calendar.Move;
        Month.RangeRequested += calendar.Add;
        Month.DayRequested += calendar.ShowDay;
        Hours.CopyRequested += calendar.Copy;
        Hours.DeleteRequested += calendar.Remove;
        Month.DeleteRequested += calendar.Remove;
        Hours.ColorRequested += calendar.Recolor;
        Hours.PasteRequested += calendar.Paste;
        Hours.CanPaste = () => calendar.CanPaste;
        Month.CopyRequested += calendar.Copy;
        Month.ColorRequested += calendar.Recolor;
        Month.PasteRequested += calendar.PasteOn;
        Month.CanPaste = () => calendar.CanPaste;

        Activated += (_, _) => _main.Reload();
        CalendarPage.SizeChanged += (_, _) => PlaceEditor();
        EditorPanel.PropertyChanged += OnSidePanel;
        SearchPanel.PropertyChanged += OnSidePanel;
        PromptLayer.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
            {
                Dispatcher.UIThread.Post(FocusAfterPrompt, DispatcherPriority.Input);
            }
        };

        // Sürükleme sürerken Esc yalnız sürüklemeyi bırakır.
        AddHandler(KeyDownEvent, (_, e) => e.Handled = e.Key == Key.Escape && (Hours.CancelDrag() || Month.CancelDrag()), RoutingStrategies.Tunnel);
    }

    internal ReminderCards? Reminders
    {
        set => ReminderLayer.DataContext = value;
    }

    /// <summary>Uygulamadan çıkılıyor; pencere gizlenmek yerine gerçekten kapanır.</summary>
    public bool IsExiting { get; set; }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = _main.HandleEscape();
        }
        else if (_main.Prompts.IsClosed && e.IsCommand(this, Key.K))
        {
            e.Handled = true;
            _main.QuickAdd.Open.Execute(null);
        }
        else if (e.IsCommand(this, Key.N))
        {
            e.Handled = true;
            _main.New.Execute(null);
        }
        else if (_main.Prompts.IsClosed && FocusManager?.GetFocusedElement() is not TextBox && e.IsCommand(this, Key.Z))
        {
            // Yazı alanında ⌘Z yazıyı geri alır, kayıtları değil.
            e.Handled = true;
            _main.Undo.Execute(null);
        }
        else if (_main is { IsTasks: true, Prompts.IsClosed: true } && e.IsCommand(this, Key.F))
        {
            e.Handled = true;
            TasksPage.FocusSearch();
        }
        else if (_main is { IsCalendar: true, Prompts.IsClosed: true })
        {
            e.Handled = HandleCalendarShortcut(e);
        }
    }

    private bool HandleCalendarShortcut(KeyEventArgs e)
    {
        var calendar = _main.Calendar;
        if (e.IsCommand(this, Key.F) && SearchPanel.IsVisible)
        {
            SearchPanel.FocusBox();
            return true;
        }

        foreach (var (key, mode) in new[] { (Key.D1, CalendarMode.Day), (Key.D2, CalendarMode.Week), (Key.D3, CalendarMode.Month) })
        {
            if (e.IsCommand(this, key))
            {
                calendar.Mode = mode;
                return true;
            }
        }

        var command = e.IsCommand(this, Key.F) ? calendar.OpenSearch
            : e.IsCommand(this, Key.T) ? calendar.GoToToday
            : FocusManager?.GetFocusedElement() is TextBox ? null // Orada ⌘← satır başına gider.
            : e.IsCommand(this, Key.Left) ? calendar.Previous
            : e.IsCommand(this, Key.Right) ? calendar.Next
            : null;
        command?.Execute(null);
        return command is not null;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (!IsExiting && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            if (_main.CanLeave(() => Dispatcher.UIThread.Post(Close)))
            {
                Hide();
            }
        }
    }

    private void OnSidePanel(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != IsVisibleProperty)
        {
            return;
        }

        PlaceEditor();
        if (!EditorPanel.IsVisible && !SearchPanel.IsVisible && _main is { IsCalendar: true, Prompts.IsClosed: true })
        {
            Dispatcher.UIThread.Post(Hours.FocusCalendar, DispatcherPriority.Input);
        }
    }

    private void PlaceEditor()
    {
        var sideBySide = (EditorPanel.IsVisible || SearchPanel.IsVisible) && CalendarPage.Bounds.Width >= SideBySideWidth;
        Views.Margin = new Thickness(0, 0, sideBySide ? EditorPanel.Width + EditorPanel.Margin.Right + 8 : 0, 0);
    }

    private void FocusAfterPrompt()
    {
        if (PromptLayer.IsVisible)
        {
            (KeyboardNavigationHandler.GetNext(PromptLayer, NavigationDirection.Next) ?? PromptLayer).Focus();
        }
        else if (_main.QuickAdd.IsOpen)
        {
            QuickAddLayer.Focus();
        }
        else if (_main.IsTasks)
        {
            TasksPage.FocusPage();
        }
        else if (EditorPanel.IsVisible)
        {
            EditorPanel.FocusTitle();
        }
        else if (SearchPanel.IsVisible)
        {
            SearchPanel.FocusBox();
        }
        else
        {
            Hours.FocusCalendar();
        }
    }
}
