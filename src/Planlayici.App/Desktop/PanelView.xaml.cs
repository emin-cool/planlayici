using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Planlayici.App;

public partial class PanelView : UserControl
{
    public PanelView()
    {
        InitializeComponent();
        LockButton.Click += (_, _) => ((DesktopViewModel)DataContext).ToggleLock();
        Week.EventActivated += item => Calendar.Open(item);
        Week.EventMoved += (item, start, end) => Calendar.Move(item, start, end);
        Week.RangeRequested += (start, end) => Calendar.Add(start, end);
        Week.CopyRequested += item => Calendar.Copy(item);
        Week.DeleteRequested += item => Calendar.Remove(item);
        Week.ColorRequested += (item, color) => Calendar.Recolor(item, color);
        Week.PasteRequested += start => Calendar.Paste(start);
        Week.CanPaste = () => Calendar.CanPaste;
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is DesktopViewModel old)
            {
                old.PropertyChanged -= OnViewModelChanged;
            }

            if (e.NewValue is DesktopViewModel next)
            {
                next.PropertyChanged += OnViewModelChanged;
                ApplyResources(next);
            }
        };
    }

    private CalendarViewModel Calendar => ((DesktopViewModel)DataContext).Calendar;

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DesktopViewModel.PanelResources))
        {
            ApplyResources((DesktopViewModel)sender!);
        }
    }

    /// <summary>Cam renkleri yalnız bu panelde geçerlidir; uygulama penceresinin teması değişmez.</summary>
    private void ApplyResources(DesktopViewModel viewModel)
    {
        var next = viewModel.PanelResources;
        if (next is null && Resources.MergedDictionaries.Count == 0)
        {
            return;
        }

        Resources.MergedDictionaries.Clear();
        if (next is not null)
        {
            Resources.MergedDictionaries.Add(next);
        }
    }
}
