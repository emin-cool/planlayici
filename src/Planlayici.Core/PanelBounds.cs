using System.Text.Json.Serialization;

namespace Planlayici.Core;

[Flags]
public enum PanelEdges
{
    /// <summary>Kenar yok: panel boyutu değişmeden taşınır.</summary>
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
}

/// <summary>Masaüstü panelinin DIP cinsinden yeri ve boyutu. Panel hiçbir işlemde çalışma alanından taşmaz.</summary>
public readonly record struct PanelBounds(double Left, double Top, double Width, double Height)
{
    public const double MinimumWidth = 760;
    public const double MinimumHeight = 480;

    [JsonIgnore]
    public double Right => Left + Width;

    [JsonIgnore]
    public double Bottom => Top + Height;

    /// <summary>Kayıtlı yer, ekran küçülmüş ya da değişmiş olsa bile görünür alana çekilir.</summary>
    public PanelBounds FitInto(PanelBounds area)
    {
        var width = Math.Clamp(Width, Math.Min(MinimumWidth, area.Width), area.Width);
        var height = Math.Clamp(Height, Math.Min(MinimumHeight, area.Height), area.Height);
        return new PanelBounds(
            Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - width)),
            Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - height)),
            width,
            height);
    }

    /// <summary>Tutulan kenarları sürükler; <see cref="PanelEdges.None"/> bütün paneli taşır.</summary>
    public PanelBounds Drag(PanelEdges edges, double dx, double dy, PanelBounds area)
    {
        if (edges == PanelEdges.None)
        {
            return (this with { Left = Left + dx, Top = Top + dy }).FitInto(area);
        }

        var start = FitInto(area);
        var (left, top, right, bottom) = (start.Left, start.Top, start.Right, start.Bottom);
        var minimumWidth = Math.Min(MinimumWidth, area.Width);
        var minimumHeight = Math.Min(MinimumHeight, area.Height);

        if (edges.HasFlag(PanelEdges.Left))
        {
            left = Math.Max(area.Left, Math.Min(left + dx, right - minimumWidth));
        }
        else if (edges.HasFlag(PanelEdges.Right))
        {
            right = Math.Min(area.Right, Math.Max(right + dx, left + minimumWidth));
        }

        if (edges.HasFlag(PanelEdges.Top))
        {
            top = Math.Max(area.Top, Math.Min(top + dy, bottom - minimumHeight));
        }
        else if (edges.HasFlag(PanelEdges.Bottom))
        {
            bottom = Math.Min(area.Bottom, Math.Max(bottom + dy, top + minimumHeight));
        }

        return new PanelBounds(left, top, right - left, bottom - top);
    }
}
