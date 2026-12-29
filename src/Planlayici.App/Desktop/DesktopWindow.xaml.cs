using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Planlayici.Core;
using static Planlayici.App.NativeMethods;
using Screen = System.Windows.Forms.Screen;

namespace Planlayici.App;

/// <summary>
/// Kilitliyken bütün pencere tıklamaları alttaki masaüstüne bırakır. Görev kutuları ile kilit simgesi,
/// yalnız o noktalarda tıklama alan <see cref="ClickOverlay"/> üzerinden çalışır.
/// </summary>
public partial class DesktopWindow : Window
{
    private const double IconColumnWidth = 112;
    private const double EdgeMargin = 24;
    private const double KeyboardStep = 16;

    private readonly DesktopViewModel _viewModel;
    private readonly Preferences _preferences;
    private readonly bool _forceNormalWindow;
    private readonly ClickOverlay _overlay = new();
    private IDesktopLayer _layer = new NormalWindowLayer();
    private IntPtr _handle;
    private IntPtr _previousForeground;
    private PanelBounds _bounds;
    private MonitorArea _monitor;
    private (PanelEdges Edges, Point Cursor, PanelBounds Bounds)? _drag;

    public DesktopWindow(DesktopViewModel viewModel, Preferences preferences, bool forceNormalWindow)
    {
        _viewModel = viewModel;
        _preferences = preferences;
        _forceNormalWindow = forceNormalWindow;
        DataContext = viewModel;
        InitializeComponent();
        ApplyPlacement();

        viewModel.PropertyChanged += OnViewModelChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.UserPreferenceChanged += OnDisplayChanged;
        LayoutUpdated += (_, _) => UpdateOverlay();
        PreviewKeyDown += OnPreviewKeyDown;
        KeyDown += OnKeyDown;
        PromptLayer.IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(FocusAfterPrompt, DispatcherPriority.Input);
        Panel.EventEditor.IsVisibleChanged += FocusWhenEditorCloses;
        Panel.TaskEditor.IsVisibleChanged += FocusWhenEditorCloses;
        Panel.Header.MouseLeftButtonDown += OnHeaderMouseDown;
    }

    private bool IsDesktopLayerActive => _layer is not NormalWindowLayer;

    /// <summary>
    /// Explorer yeniden başlayınca ya da oturum açılışında masaüstü geç gelince katmanı yeniden kurar.
    /// Masaüstü bulunamazsa panel normal pencere olarak kalır ve false döner.
    /// </summary>
    public bool ConnectToDesktop()
    {
        if (_forceNormalWindow || _handle == IntPtr.Zero)
        {
            return _forceNormalWindow;
        }

        _layer.Dispose();
        var layer = ExplorerDesktopLayer.TryCreate(_handle, _overlay.Handle);
        _layer = layer ?? (IDesktopLayer)new NormalWindowLayer();
        ShowInTaskbar = layer is null;
        ShowLayerNotice();
        ApplyPlacement();
        ApplyLockState();
        return layer is not null;
    }

    /// <summary>Ayarlardan ekran seçimi ya da yerleşim değişti.</summary>
    public void ApplyPlacement()
    {
        _monitor = MonitorArea.Find(_preferences.Current.Monitor);
        var area = _monitor.Area;

        // Kayıtlı yer yoksa solda bir simge sütunu boş kalır. Ekran küçülünce panel içeri çekilir ama
        // kayıt değişmez; ekran geri gelince eski yer de geri gelir.
        var bounds = _preferences.Current.Panel ?? new PanelBounds(
            area.Left + IconColumnWidth,
            area.Top + EdgeMargin,
            Math.Max(0, area.Width - IconColumnWidth - EdgeMargin),
            Math.Max(0, area.Height - 2 * EdgeMargin));
        MoveTo(bounds.FitInto(area));
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        _overlay.Show();
        if (_forceNormalWindow)
        {
            _overlay.Hide();
            ShowLayerNotice();
        }
        else
        {
            ConnectToDesktop();
        }
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        ApplyPlacement();
        ApplyLockState();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(ApplyPlacement);
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        SystemEvents.UserPreferenceChanged -= OnDisplayChanged;
        _viewModel.PropertyChanged -= OnViewModelChanged;
        _layer.Dispose();
        _overlay.Close();
        base.OnClosed(e);
    }

    private void ShowLayerNotice() => _viewModel.LayerNotice = IsDesktopLayerActive
        ? null
        : L.T("Masaüstü katmanı kullanılamıyor. Panel normal pencere olarak açıldı.");

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(ApplyPlacement);

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DesktopViewModel.IsLocked))
        {
            ApplyLockState();
        }
        else if (e.PropertyName == nameof(DesktopViewModel.IsResizing) && _viewModel.IsEditing)
        {
            // Hedef düğme bağlama güncellenince görünür olur; odak ondan sonra verilir.
            var target = _viewModel.IsResizing ? ResizeDoneButton : Panel.ResizeButton;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => target.Focus());
        }
    }

    private void ApplyLockState()
    {
        if (!IsDesktopLayerActive)
        {
            _overlay.Hide();
            if (_viewModel.IsEditing)
            {
                Activate();
            }

            return;
        }

        // Genişletilmiş stilleri WPF de yazar; bu yüzden her geçişte yeniden uygulanır.
        const int lockedStyles = TransparentStyle | NoActivateStyle;
        var style = GetWindowLong(_handle, ExtendedStyleIndex) | ToolWindowStyle;

        if (_viewModel.IsLocked)
        {
            _ = SetWindowLong(_handle, ExtendedStyleIndex, style | lockedStyles);
            _overlay.Show();
            _layer.SendToDesktop();
            if (GetForegroundWindow() == _handle && _previousForeground != IntPtr.Zero)
            {
                SetForegroundWindow(_previousForeground);
            }
        }
        else
        {
            _previousForeground = GetForegroundWindow();
            _ = SetWindowLong(_handle, ExtendedStyleIndex, style & ~lockedStyles);
            _overlay.Hide();
            _layer.BringForward();
            Activate();
            Panel.LockButton.Focus();
        }
    }

    private void UpdateOverlay()
    {
        if (!IsDesktopLayerActive || _viewModel.IsEditing)
        {
            return;
        }

        var viewport = new Rect(Panel.TaskScroll.RenderSize);
        var boxes = !_viewModel.CanTick ? [] : Descendants<CheckBox>(Panel.TaskItems)
            .Where(box => box.TransformToAncestor(Panel.TaskScroll).TransformBounds(new Rect(box.RenderSize)) is var bounds
                          && viewport.Contains(bounds));

        _overlay.Update(this, boxes.Cast<ButtonBase>().Append(Panel.LockButton), OnOverlayClick);
    }

    private void OnOverlayClick(ButtonBase target)
    {
        if (target is CheckBox box)
        {
            box.IsChecked = box.IsChecked != true;
        }
        else
        {
            _viewModel.ToggleLock();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Sürükleme sürerken Esc yalnız sürüklemeyi bırakır.
        if (e.Key == Key.Escape && Panel.Week.CancelDrag())
        {
            e.Handled = true;
        }
        else if (_viewModel.IsResizing && _drag is null && ArrowDirection(e.Key) is { } step)
        {
            e.Handled = true;
            var edges = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? PanelEdges.Right | PanelEdges.Bottom : PanelEdges.None;
            MoveTo(_bounds.Drag(edges, step.X * KeyboardStep, step.Y * KeyboardStep, _monitor.Area));
            SavePlacement(_bounds);
        }
    }

    /// <summary>Açık bir liste ya da takvim açılırı Esc'i kendisi kullanır; buraya yalnız artan tuş gelir.</summary>
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled || _viewModel.IsLocked)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            _viewModel.HandleEscape();
        }
        else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control
            && _viewModel.Prompts.IsClosed && Keyboard.FocusedElement is not TextBoxBase)
        {
            e.Handled = true;
            _viewModel.Calendar.Undo.Execute(null);
        }
    }

    private static Vector? ArrowDirection(Key key) => key switch
    {
        Key.Left => new Vector(-1, 0),
        Key.Right => new Vector(1, 0),
        Key.Up => new Vector(0, -1),
        Key.Down => new Vector(0, 1),
        _ => null,
    };

    private void FocusWhenEditorCloses(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false && _viewModel.IsEditing && _viewModel.Prompts.IsClosed)
        {
            Dispatcher.BeginInvoke(Panel.Week.FocusCalendar, DispatcherPriority.Input);
        }
    }

    private void FocusAfterPrompt()
    {
        if (PromptLayer.IsVisible)
        {
            PromptLayer.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
        else if (Panel.EventEditor.IsVisible)
        {
            Panel.EventEditor.FocusTitle();
        }
        else if (Panel.TaskEditor.IsVisible)
        {
            Panel.TaskEditor.FocusTitle();
        }
        else if (_viewModel.IsEditing)
        {
            Panel.LockButton.Focus();
        }
    }

    /// <summary>Yedek normal pencere başlığından taşınır.</summary>
    private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsDesktopLayerActive && !_viewModel.IsResizing)
        {
            DragMove();
            MoveTo(_monitor.ToLocal(this).FitInto(_monitor.Area));
            SavePlacement(_bounds);
        }
    }

    private void OnDefaultPlacementClick(object sender, RoutedEventArgs e)
    {
        SavePlacement(null);
        ApplyPlacement();
    }

    private void OnResizeMouseDown(object sender, MouseButtonEventArgs e)
    {
        var edges = e.Source is FrameworkElement { Tag: string name } ? Enum.Parse<PanelEdges>(name) : PanelEdges.None;
        _monitor = MonitorArea.Find(_preferences.Current.Monitor);
        _drag = (edges, MessageCursor(), _bounds);
        ResizeLayer.CaptureMouse();
        e.Handled = true;
    }

    private void OnResizeMouseMove(object sender, MouseEventArgs e)
    {
        if (_drag is { } drag)
        {
            // Pencere sürüklenirken kaydığı için fark, pencereye göre değil ekrana göre alınır.
            var delta = MessageCursor() - drag.Cursor;
            MoveTo(drag.Bounds.Drag(drag.Edges, delta.X / _monitor.Scale, delta.Y / _monitor.Scale, _monitor.Area));
        }
    }

    private void OnResizeMouseUp(object sender, MouseButtonEventArgs e) => ResizeLayer.ReleaseMouseCapture();

    /// <summary>Bırakma, Esc ve kilitleme dahil sürüklemenin her bitişi buradan geçer.</summary>
    private void OnResizeCaptureLost(object sender, MouseEventArgs e)
    {
        if (_drag is { } drag)
        {
            _drag = null;
            if (_bounds != drag.Bounds)
            {
                SavePlacement(_bounds);
            }
        }
    }

    private static Point MessageCursor()
    {
        var position = GetMessagePos();
        return new Point(unchecked((short)position), unchecked((short)(position >> 16)));
    }

    private void MoveTo(PanelBounds bounds)
    {
        _bounds = bounds;
        var (left, top, width, height) = _monitor.ToPixels(bounds);
        if (_handle == IntPtr.Zero)
        {
            (Left, Top, Width, Height) = (left / _monitor.Scale, top / _monitor.Scale, bounds.Width, bounds.Height);
            return;
        }

        // Yer ve boyut tek çağrıda değişir; ayrı ayrı yazılırsa sol/üst kenar çekilirken panel titrer.
        SetWindowPos(_handle, IntPtr.Zero, left, top, width, height, PlacementOnly);
        SetWindowPos(_overlay.Handle, IntPtr.Zero, left, top, width, height, PlacementOnly);
    }

    private void SavePlacement(PanelBounds? bounds)
    {
        if (!_preferences.Update(s => s with { Panel = bounds }))
        {
            _viewModel.Notice = L.T("Boyut ve yer kaydedilemedi. Uygulama yeniden açılınca önceki yerleşim gelir.");
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }
}

/// <summary>Panelin durduğu ekran. Panel yeri bu ekranın sol üst köşesine göre, DIP cinsinden saklanır.</summary>
internal readonly record struct MonitorArea(int Left, int Top, double Scale, PanelBounds Area)
{
    /// <summary>Seçilen ekran takılı değilse ana ekran kullanılır; seçim unutulmaz.</summary>
    public static MonitorArea Find(string? deviceName)
    {
        var screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == deviceName) ?? Screen.PrimaryScreen!;
        var (origin, work) = (screen.Bounds.Location, screen.WorkingArea);
        var scale = GetDpiForMonitor(MonitorFromPoint(origin, 2), 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;
        var area = new PanelBounds(
            (work.Left - origin.X) / scale, (work.Top - origin.Y) / scale, work.Width / scale, work.Height / scale);
        return new MonitorArea(origin.X, origin.Y, scale, screen.Primary ? LeaveTaskbar(area, scale) : area);
    }

    public (int Left, int Top, int Width, int Height) ToPixels(PanelBounds bounds)
    {
        var (left, top) = ((int)Math.Round(bounds.Left * Scale), (int)Math.Round(bounds.Top * Scale));
        return (
            Left + left,
            Top + top,
            (int)Math.Round(bounds.Right * Scale) - left,
            (int)Math.Round(bounds.Bottom * Scale) - top);
    }

    public PanelBounds ToLocal(Window window) =>
        new(window.Left - (Left / Scale), window.Top - (Top / Scale), window.Width, window.Height);

    /// <summary>
    /// Otomatik gizlenen görev çubuğu Windows'un çalışma alanından düşmez; çubuk açılınca alt tutamaçları
    /// örtmesin diye yeri burada ayrılır.
    /// </summary>
    private static PanelBounds LeaveTaskbar(PanelBounds area, double scale)
    {
        var data = new AppBarData { Size = Marshal.SizeOf<AppBarData>() };
        if (((int)SHAppBarMessage(TaskbarStateQuery, ref data) & TaskbarAutoHides) == 0
            || SHAppBarMessage(TaskbarPositionQuery, ref data) == 0)
        {
            return area;
        }

        var width = (data.Right - data.Left) / scale;
        var height = (data.Bottom - data.Top) / scale;
        return data.Edge switch
        {
            0 => area with { Left = area.Left + width, Width = area.Width - width },
            1 => area with { Top = area.Top + height, Height = area.Height - height },
            2 => area with { Width = area.Width - width },
            _ => area with { Height = area.Height - height },
        };
    }
}
