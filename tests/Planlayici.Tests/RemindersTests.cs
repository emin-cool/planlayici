using Planlayici.Core;

namespace Planlayici.Tests;

public sealed class RemindersTests : IDisposable
{
    private readonly TempDatabase _database = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 30, 9, 0, 0, TimeSpan.Zero));

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Hatirlatma_vaktinde_bir_kez_gelir_yeniden_baslatinca_yinelenmez()
    {
        var data = _database.Open(_clock);
        Add(data, "Toplantı", 10, reminder: 15);
        var reminders = new Reminders(data, _clock);
        Assert.Empty(reminders.TakeDue());

        _clock.Now = _clock.Now.AddMinutes(45);
        Assert.Equal("Toplantı", Assert.Single(reminders.TakeDue()).Title);
        Assert.Empty(reminders.TakeDue());

        _database.CloseAll();
        Assert.Empty(new Reminders(_database.Open(_clock), _clock).TakeDue());
    }

    [Fact]
    public void Uykuda_gecen_etkinlik_bildirilmez_suren_etkinlik_bir_kez_bildirilir()
    {
        var data = _database.Open(_clock);
        Add(data, "Bitti", 10, reminder: 5);
        Add(data, "Sürüyor", 13, reminder: 5);
        var reminders = new Reminders(data, _clock);

        _clock.Now = _clock.Now.AddHours(4.5);
        Assert.Equal("Sürüyor", Assert.Single(reminders.TakeDue()).Title);
        Assert.Empty(reminders.TakeDue());
    }

    [Fact]
    public void Tekrarlayan_etkinlik_her_ornekte_bir_kez_hatirlatir()
    {
        var data = _database.Open(_clock);
        Add(data, "İlaç", 10, reminder: 0, Repeat.Daily);
        var reminders = new Reminders(data, _clock);

        for (var day = 0; day < 3; day++)
        {
            _clock.Now = new DateTimeOffset(2026, 12, 30, 10, 5, 0, TimeSpan.Zero).AddDays(day);
            Assert.Single(reminders.TakeDue());
            Assert.Empty(reminders.TakeDue());
        }
    }

    [Fact]
    public void Tasinan_etkinlik_yeni_saatinde_yeniden_hatirlatir()
    {
        var data = _database.Open(_clock);
        Add(data, "Ders", 10, reminder: 60);
        var reminders = new Reminders(data, _clock);
        var item = Assert.Single(reminders.TakeDue());

        new CalendarStore(data, _clock).Change(
            item, EventDraft.From(item) with { Start = item.Start.AddHours(4), End = item.End.AddHours(4) }, EditScope.Occurrence);
        Assert.Empty(reminders.TakeDue());
        _clock.Now = _clock.Now.AddHours(4);
        Assert.Single(reminders.TakeDue());
    }

    [Fact]
    public void Tam_gun_kaydi_sabah_dokuza_gore_hatirlatir()
    {
        _clock.Now = new DateTimeOffset(2026, 12, 29, 8, 59, 0, TimeSpan.Zero);
        var data = _database.Open(_clock);
        new CalendarStore(data, _clock).Add(Guid.NewGuid(), new EventDraft
        {
            Title = "Doğum günü",
            Start = new DateTime(2026, 12, 30),
            End = new DateTime(2026, 12, 31),
            IsAllDay = true,
            ReminderMinutes = 1440,
        });
        var reminders = new Reminders(data, _clock);

        Assert.Empty(reminders.TakeDue());
        _clock.Now = _clock.Now.AddMinutes(1);
        Assert.Single(reminders.TakeDue());
    }

    private void Add(PlannerData data, string title, int hour, int reminder, Repeat repeat = Repeat.None) =>
        new CalendarStore(data, _clock).Add(Guid.NewGuid(), new EventDraft
        {
            Title = title,
            Start = new DateTime(2026, 12, 30, hour, 0, 0),
            End = new DateTime(2026, 12, 30, hour + 1, 0, 0),
            Repeat = repeat,
            ReminderMinutes = reminder,
        });
}
