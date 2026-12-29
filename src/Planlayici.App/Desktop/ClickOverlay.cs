using Planlayici.Core;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using static Planlayici.App.NativeMethods;

namespace Planlayici.App;

/// <summary>
/// Panelin üstünde duran, görünmeyen tıklama katmanı. Windows katmanlı pencerede alfa 0 noktaları alttaki
/// pencereye geçirir; yalnız düğmelerin alfa 1 zeminleri tıklama alır.
/// </summary>
internal sealed class ClickOverlay : Window
{
    private static readonly Brush HitSurface = Freeze(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)));

    private readonly Canvas _canvas = new();
    private List<(ButtonBase Target, Rect Bounds)> _current = [];

    public ClickOverlay()
    {
        Title = L.T("Planlayıcı masaüstü tıklama alanı");
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = null;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Content = _canvas;
    }

    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// <summary>Yeri panelle birlikte <see cref="DesktopWindow"/> verir.</summary>
    public void Update(Window panel, IEnumerable<ButtonBase> targets, Action<ButtonBase> clicked)
    {
        var next = targets
            .Where(t => t.IsVisible)
            .Select(t => (Target: t, Bounds: t.TransformToAncestor(panel).TransformBounds(new Rect(t.RenderSize))))
            .ToList();

        if (next.SequenceEqual(_current))
        {
            return;
        }

        _current = next;
        _canvas.Children.Clear();
        foreach (var (target, bounds) in next)
        {
            var surface = new Button
            {
                Width = bounds.Width,
                Height = bounds.Height,
                Focusable = false,
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = SurfaceTemplate,
                ToolTip = target.ToolTip,
            };
            AutomationProperties.SetName(surface, AutomationProperties.GetName(target));
            surface.Click += (_, _) => clicked(target);
            Canvas.SetLeft(surface, bounds.Left);
            Canvas.SetTop(surface, bounds.Top);
            _canvas.Children.Add(surface);
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _ = SetWindowLong(
            Handle, ExtendedStyleIndex, GetWindowLong(Handle, ExtendedStyleIndex) | ToolWindowStyle | NoActivateStyle);
    }

    private static ControlTemplate SurfaceTemplate { get; } = CreateSurfaceTemplate();

    private static ControlTemplate CreateSurfaceTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, HitSurface);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        template.Seal();
        return template;
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
