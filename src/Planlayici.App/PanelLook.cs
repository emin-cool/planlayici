using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Panelin arkasındaki görsel ve üstüne çekilen renk katmanı.</summary>
/// <param name="Image">Boşsa panel yarı saydamdır, Windows arka planı görünür.</param>
/// <param name="Darkest">Zeminin en koyu yeri; okunurluk en kötü duruma göre hesaplanır.</param>
public sealed record PanelLook(BitmapSource? Image, Color Darkest, Color Brightest, string? Notice)
{
    public const string DefaultImageName = "gol.png";
    private const double RequiredContrast = 4.5;
    private const int LongestSide = 1600;

    /// <summary>Yumuşak kenarlı en büyük bulanıklık; görselin uzun kenarının oranı.</summary>
    private const double StrongestBlur = 0.03;

    private static readonly Lock CacheLock = new();
    private static ((string? Path, double Blur) Key, PanelLook Look)? _cache;

    public static PanelLook SeeThrough { get; } = new(null, Colors.Black, Colors.White, null);

    private static string DefaultImagePath => Path.Combine(AppContext.BaseDirectory, "assets", DefaultImageName);

    /// <summary>Seçilen görsel açılamazsa uygulamayla gelen görsele, o da yoksa düz renge döner.</summary>
    public static PanelLook From(AppearanceSettings settings)
    {
        if (settings.Background != PanelBackground.CustomImage)
        {
            return SeeThrough;
        }

        var key = (settings.ImagePath, settings.Blur);
        lock (CacheLock)
        {
            if (_cache is { } cached && cached.Key == key)
            {
                return cached.Look;
            }
        }

        var look = settings.ImagePath is null ? null : TryLoad(settings.ImagePath, settings.Blur);
        look ??= (TryLoad(DefaultImagePath, settings.Blur) ?? SeeThrough) with
        {
            Notice = settings.ImagePath is null
                ? null
                : L.T("Seçtiğin görsel açılamadı. Uygulamanın kendi görseli gösteriliyor."),
        };
        lock (CacheLock)
        {
            // Açılamayan dosya sonradan geri gelebilir; o sonuç saklanmaz.
            _cache = look.Notice is null ? (key, look) : null;
        }

        return look;
    }

    /// <summary>
    /// 0 saydamlıkta zemin düz renktir. 100'de bile yazıların zemine karşıtlığı 4,5:1 altına inmez.
    /// </summary>
    public double TintOpacity(Theme theme, double transparency)
    {
        var minimum = 0;
        while (minimum < 100 && !IsReadable(theme, minimum / 100.0))
        {
            minimum++;
        }

        return 1 - (Math.Clamp(transparency, 0, 100) / 100 * (1 - (minimum / 100.0)));
    }

    public static double Contrast(Color first, Color second)
    {
        var (a, b) = (Luminance(first), Luminance(second));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    public static Color Blend(Color over, Color under, double opacity)
    {
        byte Mix(byte top, byte bottom) => (byte)Math.Round((top * opacity) + (bottom * (1 - opacity)));
        return Color.FromRgb(Mix(over.R, under.R), Mix(over.G, under.G), Mix(over.B, under.B));
    }

    private bool IsReadable(Theme theme, double opacity) =>
        new[] { Darkest, Brightest }.All(under =>
        {
            var ground = Blend(theme.Color("AppBackground"), under, opacity);
            return new[] { "TextPrimary", "TextSecondary", "NoticeText" }
                .All(text => Contrast(theme.Color(text), ground) >= RequiredContrast);
        });

    private static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            var part = value / 255.0;
            return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }

    private static PanelLook? TryLoad(string path, double blur)
    {
        try
        {
            if (Read(path) is not { } source)
            {
                return null;
            }

            var image = Blur(source, blur);
            var (darkest, brightest) = FindExtremes(image);
            return new PanelLook(image, darkest, brightest, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException
                                      or FileFormatException or ArgumentException or OverflowException
                                      or InvalidOperationException or COMException or OutOfMemoryException)
        {
            return null;
        }
    }

    private static BitmapSource? Read(string path)
    {
        using var file = File.OpenRead(path);
        var frame = BitmapFrame.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        var (width, height) = (frame.PixelWidth, frame.PixelHeight);
        if (width < 1 || height < 1)
        {
            return null;
        }

        // Büyük fotoğraf bellekte tam boy tutulmaz; dosya da kilitli kalmaz.
        file.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = file;
        if (Math.Max(width, height) > LongestSide)
        {
            if (width >= height)
            {
                image.DecodePixelWidth = LongestSide;
            }
            else
            {
                image.DecodePixelHeight = LongestSide;
            }
        }

        image.EndInit();
        image.Freeze();
        return image;
    }

    /// <summary>Bulanık hali bir kez çizilir; panel her yenilendiğinde yeniden hesaplanmaz.</summary>
    private static BitmapSource Blur(BitmapSource source, double amount)
    {
        var (width, height) = (source.PixelWidth, source.PixelHeight);
        var radius = Math.Max(width, height) * StrongestBlur * amount / 100;
        var visual = new DrawingVisual { Effect = radius < 0.5 ? null : new BlurEffect { Radius = radius } };
        using (var drawing = visual.RenderOpen())
        {
            // Saydam görsel koyu zemine oturur; pay, bulanıklığın kenarları karartmasını önler.
            var area = new Rect(-radius * 2, -radius * 2, width + (radius * 4), height + (radius * 4));
            drawing.DrawRectangle(Brushes.Black, null, area);
            drawing.DrawImage(source, area);
        }

        var result = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return result;
    }

    private static (Color Darkest, Color Brightest) FindExtremes(BitmapSource image)
    {
        var scale = Math.Min(1, 160.0 / Math.Max(image.PixelWidth, image.PixelHeight));
        var small = new FormatConvertedBitmap(
            new TransformedBitmap(image, new ScaleTransform(scale, scale)), PixelFormats.Bgr32, null, 0);
        var stride = small.PixelWidth * 4;
        var pixels = new byte[stride * small.PixelHeight];
        small.CopyPixels(pixels, stride, 0);

        var (darkest, brightest) = (Colors.White, Colors.Black);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var color = Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i]);
            darkest = Luminance(color) < Luminance(darkest) ? color : darkest;
            brightest = Luminance(color) > Luminance(brightest) ? color : brightest;
        }

        return (darkest, brightest);
    }
}
