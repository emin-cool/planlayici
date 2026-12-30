using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Planlayici.App;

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
        Hours.ColorRequested += calendar.Recolor;
        Hours.PasteRequested += calendar.Paste;
        Hours.CanPaste = () => calendar.CanPaste;
        Month.CopyRequested += calendar.Copy;
        Month.ColorRequested += calendar.Recolor;
        Month.PasteRequested += calendar.PasteOn;
        Month.CanPaste = () => calendar.CanPaste;

        Activated += (_, _) => _main.Reload();
        CalendarPage.SizeChanged += (_, _) => PlaceEditor();
        EditorPanel.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
            {
                PlaceEditor();
                if (!EditorPanel.IsVisible && _main is { IsCalendar: true, Prompts.IsClosed: true })
                {
                    Dispatcher.UIThread.Post(Hours.FocusCalendar, DispatcherPriority.Input);
                }
            }
        };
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

    private void PlaceEditor()
    {
        var sideBySide = EditorPanel.IsVisible && CalendarPage.Bounds.Width >= SideBySideWidth;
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
        else
        {
            Hours.FocusCalendar();
        }
    }
}
