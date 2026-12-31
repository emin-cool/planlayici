using System.Windows;
using System.Windows.Media;

namespace Planlayici.App;

/// <summary>Bugünün sütununda şu anki saat: solda bir nokta, etkinliklerin üstünden geçen ince çizgi.</summary>
internal sealed class NowLine : FrameworkElement
{
    public const double DotSize = 9;

    private static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(
        "LineBrush", typeof(Brush), typeof(NowLine),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty RimBrushProperty = DependencyProperty.Register(
        "RimBrush", typeof(Brush), typeof(NowLine),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public NowLine()
    {
        IsHitTestVisible = false;
        SetResourceReference(LineBrushProperty, "Accent");
        SetResourceReference(RimBrushProperty, "AppBackground");
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var (line, rim) = ((Brush)GetValue(LineBrushProperty), (Brush)GetValue(RimBrushProperty));
        var middle = RenderSize.Height / 2;

        // Aynı renkteki bir etkinliğin üstünde de ayrılsın diye çevresinde zemin renginde pay vardır.
        drawing.DrawRectangle(rim, null, new Rect(DotSize / 2, middle - 2, Math.Max(0, RenderSize.Width - (DotSize / 2)), 4));
        drawing.DrawEllipse(rim, null, new Point(DotSize / 2, middle), (DotSize / 2) + 1, (DotSize / 2) + 1);
        drawing.DrawRectangle(line, null, new Rect(DotSize / 2, middle - 1, Math.Max(0, RenderSize.Width - (DotSize / 2)), 2));
        drawing.DrawEllipse(line, null, new Point(DotSize / 2, middle), DotSize / 2, DotSize / 2);
    }
}
