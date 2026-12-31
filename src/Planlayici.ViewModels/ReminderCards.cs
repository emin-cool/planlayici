using System.Collections.ObjectModel;
using System.Windows.Input;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Ekranın köşesindeki hatırlatma.</summary>
public sealed class ReminderCard : ObservableObject
{
    private readonly TimeProvider _clock;

    internal ReminderCard(CalendarEvent item, bool hidesDetails, TimeProvider clock, Action<ReminderCard> open, Action<ReminderCard> snooze, Action<ReminderCard> close)
    {
        _clock = clock;
        Item = item;
        var shown = hidesDetails ? item.Masked() : item;
        Title = shown.Title;
        Place = shown.Location;
        Open = new RelayCommand(() => open(this));
        Snooze = new RelayCommand(() => snooze(this));
        Close = new RelayCommand(() => close(this));
    }

    internal CalendarEvent Item { get; }

    public string Title { get; }

    public string? Place { get; }

    public string BrushKey => $"{Item.Color}Strip";

    /// <summary>"10 dk sonra, 14:00–16:00"</summary>
    public string When
    {
        get
        {
            var now = _clock.GetLocalNow().DateTime;
            var minutes = (int)Math.Ceiling((Item.Start - now).TotalMinutes);
            if (Item.IsAllDay)
            {
                return EventText.When(Item with { Repeat = Repeat.None });
            }

            var hours = EventText.Hours(Item);
            return minutes switch
            {
                > 0 and <= 60 => L.F($"{minutes} dk sonra, {hours}"),
                <= 0 when Item.End > now => L.F($"Şimdi, {hours}"),
                _ => EventText.When(Item with { Repeat = Repeat.None }),
            };
        }
    }

    public ICommand Open { get; }

    public ICommand Snooze { get; }

    public ICommand Close { get; }

    internal void Refresh() => Raise(nameof(When));
}

/// <summary>
/// Süresi gelen hatırlatmalar. Tam ekran bir uygulama ya da sunum varken bekler, sonra gösterir; kullanıcı
/// kapatmazsa etkinlik başladıktan kısa süre sonra kendiliğinden kalkar.
/// </summary>
public sealed class ReminderCards(Reminders reminders, TimeProvider clock, Func<bool> hidesDetails, Action<CalendarEvent> open)
{
    public const int SnoozeMinutes = 5;

    private static readonly TimeSpan StaysFor = TimeSpan.FromMinutes(5);
    private readonly List<CalendarEvent> _waiting = [];
    private readonly Dictionary<ReminderCard, DateTime> _shownAt = [];

    public ObservableCollection<ReminderCard> Cards { get; } = [];

    /// <returns>Yeni kart gösterildi mi?</returns>
    public bool Tick(bool canShow)
    {
        _waiting.AddRange(reminders.TakeDue());
        var now = clock.GetLocalNow().DateTime;
        foreach (var card in Cards.ToList())
        {
            var last = card.Item.Start > _shownAt[card] ? card.Item.Start : _shownAt[card];
            if (now > last + StaysFor)
            {
                Remove(card);
            }
            else
            {
                card.Refresh();
            }
        }

        if (!canShow || _waiting.Count == 0)
        {
            return false;
        }

        // Tam ekran bitene kadar bitmiş etkinliği hatırlatmanın anlamı kalmaz.
        var fresh = _waiting.Where(e => e.End > now && !Cards.Any(c => c.Item.IsSameAs(e))).ToList();
        _waiting.Clear();
        foreach (var item in fresh)
        {
            var card = new ReminderCard(item, hidesDetails(), clock, Open, Snooze, Remove);
            _shownAt[card] = now;
            Cards.Add(card);
        }

        return fresh.Count > 0;
    }

    private void Open(ReminderCard card)
    {
        Remove(card);
        open(card.Item);
    }

    private void Snooze(ReminderCard card)
    {
        try
        {
            reminders.Snooze(card.Item, SnoozeMinutes);
        }
        catch (PlannerDataException)
        {
            return; // Yazılamadıysa kart yerinde kalır; hatırlatma kaybolmaz.
        }

        Remove(card);
    }

    private void Remove(ReminderCard card)
    {
        _shownAt.Remove(card);
        Cards.Remove(card);
    }
}
