using Avalonia;
using Avalonia.Controls;

namespace Planlayici.Mac;

/// <summary>İki öğeyi sola ve sağa yaslar; genişlik yetmezse ikincisi alt satıra iner.</summary>
public sealed class TwoSidedPanel : Panel
{
    private const double Gap = 12;

    protected override Size MeasureOverride(Size available)
    {
        foreach (var child in Children)
        {
            child.Measure(new Size(available.Width, double.PositiveInfinity));
        }

        var (first, second) = (Children[0].DesiredSize, Children[1].DesiredSize);
        return Fits(available.Width)
            ? new Size(first.Width + Gap + second.Width, Math.Max(first.Height, second.Height))
            : new Size(Math.Max(first.Width, second.Width), first.Height + Gap + second.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (first, second) = (Children[0], Children[1]);
        if (Fits(final.Width))
        {
            first.Arrange(new Rect(0, 0, first.DesiredSize.Width, final.Height));
            second.Arrange(new Rect(final.Width - second.DesiredSize.Width, 0, second.DesiredSize.Width, final.Height));
        }
        else
        {
            first.Arrange(new Rect(0, 0, final.Width, first.DesiredSize.Height));
            second.Arrange(new Rect(0, first.DesiredSize.Height + Gap, final.Width, second.DesiredSize.Height));
        }

        return final;
    }

    private bool Fits(double width) => Children[0].DesiredSize.Width + Gap + Children[1].DesiredSize.Width <= width;
}
