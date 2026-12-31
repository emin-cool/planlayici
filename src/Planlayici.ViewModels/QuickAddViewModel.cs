using System.Windows.Input;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Tek satırdan ekleme (Ctrl+K). Yazarken ne kaydedileceği görünür; saat varsa etkinlik, yoksa görevdir.</summary>
public sealed class QuickAddViewModel : ObservableObject
{
    private readonly TimeProvider _clock;
    private string _text = "";
    private bool _isOpen;
    private QuickEntry? _entry;

    /// <param name="add">Kaydeder; yazılamazsa false.</param>
    public QuickAddViewModel(TimeProvider clock, Func<QuickEntry, bool> add)
    {
        _clock = clock;
        Open = new RelayCommand(() =>
        {
            Text = "";
            IsOpen = true;
        });
        Close = new RelayCommand(() => IsOpen = false);
        Submit = new RelayCommand(() =>
        {
            Read();
            if (_entry is { } entry && add(entry))
            {
                IsOpen = false;
            }
        });
    }

    public ICommand Open { get; }

    public ICommand Close { get; }

    public ICommand Submit { get; }

    public bool IsOpen
    {
        get => _isOpen;
        private set => Set(ref _isOpen, value);
    }

    public string Text
    {
        get => _text;
        set
        {
            if (Set(ref _text, value))
            {
                Read();
            }
        }
    }

    public bool CanSubmit => _entry is not null;

    /// <summary>"Etkinlik · Diş hekimi" ya da örnek.</summary>
    public string Preview => _entry is not { } entry
        ? L.T("Örnek: yarın 15:00 diş hekimi")
        : $"{(entry.IsEvent ? L.T("Etkinlik") : L.T("Görev"))} · {entry.Title}";

    /// <summary>Zaman, tekrar ve öncelik.</summary>
    public string Detail
    {
        get
        {
            if (_entry is not { } entry)
            {
                return L.T("Saat yazarsan etkinlik, yazmazsan görev olur.");
            }

            if (entry.IsEvent)
            {
                return EventText.When(new CalendarEvent(
                    Guid.Empty, entry.Title, entry.Start!.Value, entry.End!.Value, EventColor.Sage) { Repeat = entry.Repeat, Rule = entry.Rule });
            }

            var day = entry.Date?.ToString(L.T("d MMMM dddd"), L.Culture) ?? L.T("Tarihsiz");
            if (entry.ToTask().Repeat is { } rule)
            {
                day = $"{day} · {RepeatRules.Describe(rule)}";
            }

            return entry.IsImportant ? $"{day} · {L.T("Yüksek öncelik")}" : day;
        }
    }

    private void Read()
    {
        _entry = QuickEntry.Parse(Text, _clock.GetLocalNow().DateTime);
        Raise(nameof(CanSubmit));
        Raise(nameof(Preview));
        Raise(nameof(Detail));
    }
}
