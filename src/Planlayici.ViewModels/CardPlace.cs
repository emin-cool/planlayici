namespace Planlayici.App;

/// <summary>Etkinlik kartının yeri: sağında, sığmazsa solunda; iki yanda da yer yoksa etkinliğin sağ ucunun üstünde.</summary>
public static class CardPlace
{
    private const double Gap = 8;

    /// <param name="left">Etkinliğin alan içindeki yeri; kaydırılınca alanın dışına taşmış olabilir.</param>
    public static (double X, double Y) Beside(
        double left, double top, double right, double areaWidth, double areaHeight, double cardWidth, double cardHeight)
    {
        var x = right + Gap + cardWidth <= areaWidth ? right + Gap
            : left - Gap - cardWidth >= 0 ? left - Gap - cardWidth
            : right - Gap - cardWidth;
        return (Within(x, areaWidth - cardWidth), Within(top, areaHeight - cardHeight));
    }

    private static double Within(double value, double most) => Math.Max(0, Math.Min(value, most));
}
