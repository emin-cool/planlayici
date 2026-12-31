using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

public sealed class ReminderCardsTests : IDisposable
{
    private readonly TempDatabase _database = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 30, 9, 50, 0, TimeSpan.Zero));
    private readonly List<string> _opened = [];
    private readonly CalendarStore _events;
    private readonly ReminderCards _cards;
    private bool _hides;

    public ReminderCardsTests()
    {
        var data = _database.Open(_clock);
        _events = new CalendarStore(data, _clock);
        _cards = new ReminderCards(new Reminders(data, _clock), _clock, () => _hides, e => _opened.Add(e.Title));
        _events.Add(Guid.NewGuid(), new EventDraft
        {
            Title = "Dişçi", Location = "Kızılay", ReminderMinutes = 10,
            Start = new DateTime(2026, 12, 30, 10, 0, 0), End = new DateTime(2026, 12, 30, 11, 0, 0),
        });
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Kart_bir_kez_gelir_kalan_sure_ilerler_ve_acilinca_kalkar()
    {
        Assert.True(_cards.Tick(canShow: true));
        Assert.False(_cards.Tick(canShow: true));
        var card = Assert.Single(_cards.Cards);
        Assert.Equal(("Dişçi", "Kızılay", "10 dk sonra, 10:00–11:00"), (card.Title, card.Place, card.When));

        _clock.Now = _clock.Now.AddMinutes(10);
        _cards.Tick(canShow: true);
        Assert.Equal("Şimdi, 10:00–11:00", card.When);
        card.Open.Execute(null);
        Assert.Equal(["Dişçi"], _opened);
        Assert.Empty(_cards.Cards);
    }

    [Fact]
    public void Ertelenen_bes_dakika_sonra_yeniden_gelir_ve_uygulama_kapansa_da_unutulmaz()
    {
        _cards.Tick(canShow: true);
        _cards.Cards[0].Snooze.Execute(null);
        Assert.Empty(_cards.Cards);
        _clock.Now = _clock.Now.AddMinutes(4);
        Assert.False(_cards.Tick(canShow: true));

        _database.CloseAll();
        var later = new ReminderCards(new Reminders(_database.Open(_clock), _clock), _clock, () => false, _ => { });
        _clock.Now = _clock.Now.AddMinutes(1);
        Assert.True(later.Tick(canShow: true));
        Assert.Single(later.Cards);
        Assert.False(later.Tick(canShow: true));
    }

    [Fact]
    public void Tam_ekranda_bekler_bitince_gosterir_kendiliginden_kalkar()
    {
        Assert.False(_cards.Tick(canShow: false));
        Assert.Empty(_cards.Cards);
        _clock.Now = _clock.Now.AddMinutes(12);
        Assert.True(_cards.Tick(canShow: true));

        _clock.Now = _clock.Now.AddMinutes(6);
        _cards.Tick(canShow: true);
        Assert.Empty(_cards.Cards);
    }

    [Fact]
    public void Metinler_gizliyse_kartta_da_gizlidir()
    {
        _hides = true;
        _cards.Tick(canShow: true);
        Assert.DoesNotContain("Dişçi", _cards.Cards[0].Title);
        Assert.Null(_cards.Cards[0].Place);
    }
}
