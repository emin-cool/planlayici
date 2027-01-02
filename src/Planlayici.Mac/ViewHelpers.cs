using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Mac;

/// <summary>XAML metni: Text="{local:Tr 'Takvim'}".</summary>
public sealed class TrExtension(string text)
{
    public object ProvideValue() => L.T(text);
}

/// <summary>RadioButton'u tek bir enum değerine bağlar.</summary>
public sealed class EqualsParameter : IValueConverter
{
    public static EqualsParameter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Equals(value, parameter);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? parameter : BindingOperations.DoNothing;
}

/// <summary>Değer varsa true; boş metin de yok sayılır.</summary>
public sealed class IsSet : IValueConverter
{
    public static IsSet Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not (null or "");

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

internal static class ViewHelpers
{
    /// <summary>Özelliği temadaki renge bağlar; tema değişince kendiliğinden yenilenir.</summary>
    public static T Use<T>(this T element, AvaloniaProperty property, string key) where T : StyledElement
    {
        element[!property] = new DynamicResourceExtension(key);
        return element;
    }

    public static T Class<T>(this T element, string name) where T : StyledElement
    {
        element.Classes.Add(name);
        return element;
    }

    /// <summary>Görünür olur olmaz odak verilemez; yerleşimden sonraya bırakılır.</summary>
    public static void WhenShown(this Control control, Action action) => control.PropertyChanged += (_, e) =>
    {
        if (e.Property == Visual.IsVisibleProperty && control.IsVisible)
        {
            Dispatcher.UIThread.Post(action, DispatcherPriority.Input);
        }
    };

    public static void FocusAtEnd(this TextBox box)
    {
        box.Focus();
        box.CaretIndex = box.Text?.Length ?? 0;
    }

    /// <summary>Mac'te ⌘, geliştirirken Windows'ta Ctrl.</summary>
    public static bool IsCommand(this KeyEventArgs e, Visual view, Key key) =>
        e.Key == key && e.KeyModifiers == (TopLevel.GetTopLevel(view)?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control);

    public static bool IsSave(this KeyEventArgs e, Visual view) => e.IsCommand(view, Key.S);
}

/// <summary>Bağlanan ada göre temadaki rengi verir: local:Paint.Key="{Binding BrushKey}".</summary>
public static class Paint
{
    public static readonly AttachedProperty<string?> KeyProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, string?>("Key", typeof(Paint));

    static Paint() => KeyProperty.Changed.AddClassHandler<StyledElement>((element, e) =>
    {
        if (e.NewValue is not string key)
        {
            return;
        }

        AvaloniaProperty property = element switch
        {
            Avalonia.Controls.Shapes.Shape => Avalonia.Controls.Shapes.Shape.FillProperty,
            Border => Border.BackgroundProperty,
            _ => Control.TagProperty,
        };
        element.Use(property, key);
    });

    public static string? GetKey(StyledElement element) => element.GetValue(KeyProperty);

    public static void SetKey(StyledElement element, string? value) => element.SetValue(KeyProperty, value);
}

/// <summary>0–1 arası payı grafikteki yüksekliğe çevirir; üst üste duran parçaların arasında iki birim boşluk kalır.</summary>
public sealed class ShareHeight : IValueConverter
{
    private const double ChartHeight = 270;

    public static ShareHeight Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is double share ? Math.Max(2, (share * ChartHeight) - 2) : 0.0;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Görev satırındaki bilginin simgesi.</summary>
public sealed class FactIcon : IValueConverter
{
    public static FactIcon Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Application.Current!.FindResource(value switch
    {
        TaskFactKind.Subtasks => "IconSubtasks",
        TaskFactKind.Priority => "IconFlag",
        TaskFactKind.Repeat => "IconRepeat",
        TaskFactKind.Time => "IconClock",
        _ => "IconCalendar",
    });

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Temanın renklerini Avalonia kaynaklarına yazar.</summary>
internal static class ThemeResources
{
    // Fluent denetimlerinin kendi renk adları; soldaki tema rengi hepsine yazılır.
    private static readonly (string Source, string[] Targets)[] Fluent =
    [
        ("RaisedBackground", [
            "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused",
            "ComboBoxBackground", "ComboBoxBackgroundPointerOver", "ComboBoxBackgroundPressed", "ComboBoxDropDownBackground",
            "ToolTipBackground", "FlyoutPresenterBackground", "MenuFlyoutPresenterBackground"]),
        ("ControlBorder", [
            "TextControlBorderBrush", "ComboBoxBorderBrush", "ComboBoxDropDownBorderBrush", "ToolTipBorderBrush", "FlyoutBorderThemeBrush"]),
        ("Accent", ["TextControlBorderBrushFocused", "TextControlBorderBrushPointerOver", "ComboBoxBorderBrushPointerOver", "ComboBoxBorderBrushPressed"]),
        ("TextPrimary", [
            "TextControlForeground", "TextControlForegroundPointerOver", "TextControlForegroundFocused", "ComboBoxForeground",
            "ComboBoxItemForeground", "ComboBoxItemForegroundPointerOver", "ComboBoxItemForegroundSelected",
            "ComboBoxItemForegroundSelectedPointerOver", "ComboBoxItemForegroundSelectedUnfocused", "ToolTipForeground"]),
        ("TextSecondary", [
            "TextControlPlaceholderForeground", "TextControlPlaceholderForegroundPointerOver", "TextControlPlaceholderForegroundFocused",
            "ComboBoxDropDownGlyphForeground"]),
        ("SelectedBackground", [
            "ComboBoxItemBackgroundSelected", "ComboBoxItemBackgroundSelectedPointerOver", "ComboBoxItemBackgroundSelectedPressed",
            "ComboBoxItemBackgroundSelectedUnfocused", "ComboBoxItemBackgroundPointerOver", "ComboBoxItemBackgroundPressed"]),
    ];

    public static void Follow(Application application) => Themes.Applied += () => Write(application);

    private static void Write(Application application)
    {
        var theme = Themes.Current;
        application.RequestedThemeVariant = theme.IsLight
            ? Avalonia.Styling.ThemeVariant.Light
            : Avalonia.Styling.ThemeVariant.Dark;
        foreach (var key in theme.Colors.Keys)
        {
            application.Resources[key] = Brush(theme, key);
        }

        foreach (var (source, targets) in Fluent)
        {
            var brush = Brush(theme, source);
            foreach (var target in targets)
            {
                application.Resources[target] = brush;
            }
        }
    }

    private static IBrush Brush(Theme theme, string key)
    {
        var color = theme.Colors[key];
        return new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B)).ToImmutable();
    }
}
