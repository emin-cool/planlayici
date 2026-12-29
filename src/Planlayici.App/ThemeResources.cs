using System.Windows;
using System.Windows.Media;

namespace Planlayici.App;

/// <summary>Temanın renklerini WPF kaynaklarına yazar.</summary>
internal static class ThemeResources
{
    public static Color Color(this Theme theme, string key)
    {
        var color = theme.Colors[key];
        return System.Windows.Media.Color.FromArgb(color.A, color.R, color.G, color.B);
    }

    public static void Follow(Application application) => Themes.Applied += () =>
    {
        foreach (var key in Themes.Current.Colors.Keys)
        {
            var brush = new SolidColorBrush(Themes.Current.Color(key));
            brush.Freeze();
            application.Resources[key] = brush;
        }
    };
}
