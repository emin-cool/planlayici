using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Planlayici.Core;

namespace Planlayici.App;

public partial class MainWindow : Window
{
    /// <summary>Bundan dar sayfada ayrıntı paneli takvimi daraltmaz, üstüne biner.</summary>
    private const double SideBySideWidth = 860;

    /// <summary>Küçük ay en az bu kadar boş yer varsa görünür; yoksa menüdeki takvim listesine yer kalmaz.</summary>
    private const double MiniMonthHeight = 224;

    /// <summary>Kartın gölgesi için bıraktığı pay; yer hesabına katılmaz.</summary>
    private static readonly Thickness CardShadow = new(12, 8, 12, 16);

    private readonly MainViewModel _main;
    private readonly CalendarViewModel _calendar;
    private CalendarEvent? _cardItem;

    public MainWindow(MainViewModel viewModel)
    {
        _main = viewModel;
        _calendar = viewModel.Calendar;
        DataContext = viewModel;
        InitializeComponent();

        // Küçük ekranda pencere çalışma alanından taşmasın.
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);

        Hours.EventActivated += _calendar.ShowCard;
        Hours.EventMoved += _calendar.Move;
        Hours.RangeRequested += _calendar.Add;
        Hours.DayRequested += _calendar.ShowDay;
        Month.EventActivated += _calendar.ShowCard;
        Month.EventMoved += _calendar.Move;
        Month.RangeRequested += _calendar.Add;
        Month.DayRequested += _calendar.ShowDay;
        Hours.CopyRequested += _calendar.Copy;
        Hours.DeleteRequested += _calendar.Remove;
        Month.DeleteRequested += _calendar.Remove;
        Hours.ColorRequested += _calendar.Recolor;
        Hours.PasteRequested += _calendar.Paste;
        Hours.CanPaste = () => _calendar.CanPaste;
        Month.CopyRequested += _calendar.Copy;
        Month.ColorRequested += _calendar.Recolor;
        Month.PasteRequested += _calendar.PasteOn;
        Month.CanPaste = () => _calendar.CanPaste;

        Activated += (_, _) => _main.Reload();
        CalendarPage.SizeChanged += (_, _) => PlaceEditor();
        MenuRest.SizeChanged += (_, _) => MiniMonth.Visibility =
            MenuRest.ActualHeight >= MiniMonthHeight ? Visibility.Visible : Visibility.Collapsed;
        _calendar.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CalendarViewModel.Card))
            {
                OnCard();
            }
        };
        Area.SizeChanged += (_, _) => PlaceCard();
        Views.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => PlaceCard()));
        EditorPanel.IsVisibleChanged += (_, _) => OnSidePanel();
        SearchPanel.IsVisibleChanged += (_, _) => OnSidePanel();
        PromptLayer.IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(FocusAfterPrompt, DispatcherPriority.Input);

        Themes.Applied += ColorCaption;
        Closed += (_, _) => Themes.Applied -= ColorCaption;
    }

    /// <summary>Uygulamadan çıkılıyor; pencere tepsiye inmek yerine gerçekten kapanır.</summary>
    public bool IsExiting { get; set; }

    /// <summary>Pencere kapatıldı ama uygulama tepside çalışıyor.</summary>
    public event Action? HiddenToTray;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ColorCaption();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        // Sürükleme sürerken Esc yalnız sürüklemeyi bırakır.
        if (e.Key == Key.Escape && (Hours.CancelDrag() || Month.CancelDrag()))
        {
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }

    /// <summary>Kartın dışına basınca kart kapanır; basılan yer yine de işini yapar.</summary>
    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        if (_calendar.HasCard && !CardPanel.IsMouseOver && WeekView.FindBlock(e.OriginalSource) is null)
        {
            _calendar.CloseCard.Execute(null);
        }

        base.OnPreviewMouseDown(e);
    }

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
        else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control
            && _main.Prompts.IsClosed && Keyboard.FocusedElement is not TextBoxBase)
        {
            // Yazı alanında Ctrl+Z yazıyı geri alır, kayıtları değil.
            e.Handled = true;
            _main.Undo.Execute(null);
        }
        else if (_main.Prompts.IsClosed)
        {
            e.Handled = HandleShortcut(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);
        }
    }

    private bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if ((key, modifiers) == (Key.F, ModifierKeys.Control) && _main.IsTasks)
        {
            TasksPage.FocusSearch();
            return true;
        }

        if (!_main.IsCalendar)
        {
            return false;
        }

        if ((key, modifiers) == (Key.F, ModifierKeys.Control))
        {
            if (SearchPanel.IsVisible)
            {
                SearchPanel.FocusBox();
            }
            else
            {
                _calendar.OpenSearch.Execute(null);
            }

            return true;
        }

        CalendarMode? mode = modifiers != ModifierKeys.Control ? null : key switch
        {
            Key.D1 or Key.NumPad1 => CalendarMode.Day,
            Key.D2 or Key.NumPad2 => CalendarMode.Week,
            Key.D3 or Key.NumPad3 => CalendarMode.Month,
            _ => null,
        };
        if (mode is { } next)
        {
            _calendar.Mode = next;
            return true;
        }

        var command = (key, modifiers) switch
        {
            (Key.T, ModifierKeys.Control) => _calendar.GoToToday,
            (Key.Left, ModifierKeys.Alt) when Keyboard.FocusedElement is not TextBoxBase => _calendar.Previous,
            (Key.Right, ModifierKeys.Alt) when Keyboard.FocusedElement is not TextBoxBase => _calendar.Next,
            _ => null,
        };
        command?.Execute(null);
        return command is not null;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);

        if (IsExiting)
        {
            return;
        }

        e.Cancel = true;
        if (_main.CanLeave(() => Dispatcher.BeginInvoke(Close)))
        {
            Hide();
            HiddenToTray?.Invoke();
        }
    }

    private void OnSidePanel()
    {
        PlaceEditor();
        if (CalendarPage.IsVisible && !EditorPanel.IsVisible && !SearchPanel.IsVisible && _main.Prompts.IsClosed)
        {
            Dispatcher.BeginInvoke(Hours.FocusCalendar, DispatcherPriority.Input);
        }
    }

    /// <summary>Seçim değişince kutular yeniden kurulur; yer ve odak ancak ondan sonra bellidir.</summary>
    private void OnCard()
    {
        if (_calendar.Card is { } card)
        {
            _cardItem = card.Item;
            Dispatcher.BeginInvoke(
                () =>
                {
                    Area.UpdateLayout(); // PlaceCard'da olmaz: yerleşim kaydırmayı, kaydırma da PlaceCard'ı çağırır.
                    PlaceCard();
                    if (_calendar.HasCard)
                    {
                        CardPanel.FocusEdit();
                    }
                },
                DispatcherPriority.Input);
        }
        else
        {
            Dispatcher.BeginInvoke(FocusAfterCard, DispatcherPriority.Input);
        }
    }

    /// <summary>Kart kapanınca klavye kaldığı etkinliğe döner.</summary>
    private void FocusAfterCard()
    {
        if (_calendar.HasCard || _calendar.IsEditing || _calendar.ShowsSearch || !_main.IsCalendar || !_main.Prompts.IsClosed
            || Keyboard.FocusedElement is UIElement { IsVisible: true } focused && focused != this)
        {
            return;
        }

        if (_cardItem is null || EventBlock.FindIn(Views, _cardItem)?.Focus() != true)
        {
            Hours.FocusCalendar();
        }
    }

    private void PlaceCard()
    {
        if (_calendar.Card is not { } card || EventBlock.FindIn(Views, card.Item) is not { } block)
        {
            return;
        }

        var at = block.TransformToAncestor(Area).TransformBounds(new Rect(block.RenderSize));
        var (x, y) = CardPlace.Beside(
            at.Left, at.Top, at.Right, Area.ActualWidth, Area.ActualHeight,
            CardPanel.ActualWidth - CardShadow.Left - CardShadow.Right, CardPanel.ActualHeight - CardShadow.Top - CardShadow.Bottom);
        Canvas.SetLeft(CardPanel, x - CardShadow.Left);
        Canvas.SetTop(CardPanel, y - CardShadow.Top);
    }

    private void PlaceEditor()
    {
        var sideBySide = (EditorPanel.IsVisible || SearchPanel.IsVisible) && CalendarPage.ActualWidth >= SideBySideWidth;
        Views.Margin = new Thickness(0, 0, sideBySide ? EditorPanel.Width + EditorPanel.Margin.Right + 8 : 0, 0);
    }

    private void FocusAfterPrompt()
    {
        if (PromptLayer.IsVisible)
        {
            PromptLayer.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
        else if (TasksPage.IsVisible)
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

    private void ColorCaption()
    {
        // Belgelenmiş DWM öznitelikleri; desteklenmezse başlık çubuğu sistem renginde kalır.
        const int useImmersiveDarkMode = 20;
        const int captionColor = 35;
        var handle = new WindowInteropHelper(this).Handle;
        var color = Themes.Current.Colors["AppBackground"];
        var isDark = Themes.Current.IsLight ? 0 : 1;
        var background = color.R | color.G << 8 | color.B << 16; // COLORREF (BGR)
        _ = DwmSetWindowAttribute(handle, useImmersiveDarkMode, ref isDark, sizeof(int));
        _ = DwmSetWindowAttribute(handle, captionColor, ref background, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
