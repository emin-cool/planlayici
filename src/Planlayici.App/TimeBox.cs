using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Saat alanı: çeyrek saatler listeden seçilir, başka dakika elle yazılır.</summary>
public sealed class TimeBox : ComboBox
{
    private static readonly IReadOnlyList<string> Quarters =
        Enumerable.Range(0, 96).Select(i => TimeText.Format(TimeOnly.MinValue.AddMinutes(15 * i))).ToArray();

    public TimeBox()
    {
        IsEditable = true;
        IsTextSearchEnabled = false; // "9" yazarken "09:00" diye tamamlamasın.
        ItemsSource = Quarters;
        SetResourceReference(StyleProperty, "FieldComboBox");
    }

    protected override void OnDropDownOpened(EventArgs e)
    {
        base.OnDropDownOpened(e);
        if (TimeText.TryParse(Text, out var time))
        {
            // Liste gece yarısından değil, yazılı saatten açılsın.
            var index = (int)time.ToTimeSpan().TotalMinutes / 15;
            Dispatcher.BeginInvoke(
                () => (ItemContainerGenerator.ContainerFromIndex(index) as FrameworkElement)?.BringIntoView(),
                DispatcherPriority.Loaded);
        }
    }
}
