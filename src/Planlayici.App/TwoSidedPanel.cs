using System.Windows;
using System.Windows.Controls;

namespace Planlayici.App;

/// <summary>İki öğeyi sola ve sağa yaslar; genişlik yetmezse ikincisi alt satıra iner.</summary>
public sealed class TwoSidedPanel : Panel
{
    private const double Gap = 12;

    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(available.Width, double.PositiveInfinity));
        }

        var (first, second) = (InternalChildren[0].DesiredSize, InternalChildren[1].DesiredSize);
        return Fits(available.Width)
            ? new Size(first.Width + Gap + second.Width, Math.Max(first.Height, second.Height))
            : new Size(Math.Max(first.Width, second.Width), first.Height + Gap + second.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (first, second) = (InternalChildren[0], InternalChildren[1]);
        if (Fits(final.Width))
        {
            first.Arrange(new Rect(0, 0, first.DesiredSize.Width, final.Height));
            second.Arrange(new Rect(
                final.Width - second.DesiredSize.Width, 0, second.DesiredSize.Width, final.Height));
        }
        else
        {
            first.Arrange(new Rect(0, 0, final.Width, first.DesiredSize.Height));
            second.Arrange(new Rect(0, first.DesiredSize.Height + Gap, final.Width, second.DesiredSize.Height));
        }

        return final;
    }

    private bool Fits(double width) =>
        InternalChildren[0].DesiredSize.Width + Gap + InternalChildren[1].DesiredSize.Width <= width;
}
