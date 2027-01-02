using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Planlayici.App;

/// <summary>
/// Bugünün sütununda şu anki saat: etkinliklerin üstünden geçen ince çizgi. <see cref="Label"/> varsa saat ızgaranın
/// kenarında yazar, yoksa çizginin başında bir nokta durur.
/// </summary>
internal sealed class NowLine : FrameworkElement
{
    public const double DotSize = 9;
    public const double LabelHeight = 18;

    private static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(
        "LineBrush", typeof(Brush), typeof(NowLine),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty RimBrushProperty = DependencyProperty.Register(
        "RimBrush", typeof(Brush), typeof(NowLine),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty TextBrushProperty = DependencyProperty.Register(
        "TextBrush", typeof(Brush), typeof(NowLine),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public NowLine()
    {
        IsHitTestVisible = false;
        SetResourceReference(LineBrushProperty, "Accent");
        SetResourceReference(RimBrushProperty, "AppBackground");
        SetResourceReference(TextBrushProperty, "OnAccent");
    }

    /// <summary>"08:36"</summary>
    public string? Label
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                InvalidateVisual();
            }
        }
    }

    /// <summary>Bugünün sütununun soldan başı; yalnız <see cref="Label"/> varken.</summary>
    public double DayLeft
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                InvalidateVisual();
            }
        }
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var (line, rim) = ((Brush)GetValue(LineBrushProperty), (Brush)GetValue(RimBrushProperty));
        var middle = RenderSize.Height / 2;
        if (Label is not null)
        {
            DrawLabel(drawing, line);
            var width = Math.Max(0, RenderSize.Width - DayLeft);
            drawing.DrawRectangle(rim, null, new Rect(DayLeft, middle - 2, width, 4));
            drawing.DrawRectangle(line, null, new Rect(DayLeft, middle - 1, width, 2));
            return;
        }

        // Aynı renkteki bir etkinliğin üstünde de ayrılsın diye çevresinde zemin renginde pay vardır.
        drawing.DrawRectangle(rim, null, new Rect(DotSize / 2, middle - 2, Math.Max(0, RenderSize.Width - (DotSize / 2)), 4));
        drawing.DrawEllipse(rim, null, new Point(DotSize / 2, middle), (DotSize / 2) + 1, (DotSize / 2) + 1);
        drawing.DrawRectangle(line, null, new Rect(DotSize / 2, middle - 1, Math.Max(0, RenderSize.Width - (DotSize / 2)), 2));
        drawing.DrawEllipse(line, null, new Point(DotSize / 2, middle), DotSize / 2, DotSize / 2);
    }

    private void DrawLabel(DrawingContext drawing, Brush fill)
    {
        var typeface = new Typeface((FontFamily)FindResource("UiFont"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var text = new FormattedText(
            Label!, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 12, (Brush)GetValue(TextBrushProperty),
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var width = text.Width + 14;
        var left = WeekHoursPanel.GutterWidth - 8 - width;
        drawing.DrawRoundedRectangle(fill, null, new Rect(left, 0, width, LabelHeight), LabelHeight / 2, LabelHeight / 2);
        drawing.DrawText(text, new Point(left + 7, (LabelHeight - text.Height) / 2));
    }
}
