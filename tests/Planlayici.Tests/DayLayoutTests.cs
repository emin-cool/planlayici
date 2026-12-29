using Planlayici.Core;

namespace Planlayici.Tests;

public class DayLayoutTests
{
    private static readonly DateOnly Day = new(2026, 12, 31);

    private static CalendarEvent Event(string title, int startMinute, int endMinute)
    {
        var midnight = Day.ToDateTime(TimeOnly.MinValue);
        return new CalendarEvent(
            Guid.NewGuid(), title, midnight.AddMinutes(startMinute), midnight.AddMinutes(endMinute), EventColor.Sage);
    }

    [Fact]
    public void Cakisan_iki_etkinlik_yan_yana_yerlesir()
    {
        var placements = DayLayout.Arrange([Event("A", 600, 660), Event("B", 630, 690)], Day);

        Assert.Equal([0, 1], placements.Select(p => p.Column));
        Assert.All(placements, p => Assert.Equal(2, p.ColumnCount));
    }

    [Fact]
    public void Bitisik_ceyrek_saatler_cakisma_sayilmaz()
    {
        var placements = DayLayout.Arrange([Event("A", 540, 555), Event("B", 555, 570)], Day);

        Assert.All(placements, p => Assert.Equal((0, 1), (p.Column, p.ColumnCount)));
    }

    [Fact]
    public void Bosalan_sutun_yeniden_kullanilir()
    {
        var placements = DayLayout.Arrange(
            [Event("Uzun", 600, 720), Event("Kısa 1", 600, 630), Event("Kısa 2", 630, 660)], Day);

        Assert.All(placements, p => Assert.Equal(2, p.ColumnCount));
        Assert.Equal(1, placements.Single(p => p.Event.Title == "Kısa 2").Column);
    }

    [Fact]
    public void Gece_yarisini_asan_etkinlik_iki_gunde_kesilir()
    {
        var overnight = Event("Gece", 23 * 60 + 45, 24 * 60 + 5);

        var first = Assert.Single(DayLayout.Arrange([overnight], Day));
        var second = Assert.Single(DayLayout.Arrange([overnight], Day.AddDays(1)));

        Assert.Equal((1425, 1440), (first.StartMinute, first.EndMinute));
        Assert.Equal((0, 5), (second.StartMinute, second.EndMinute));
    }

    [Fact]
    public void Gun_sonunda_biten_etkinlik_ertesi_gune_tasmaz()
    {
        Assert.Empty(DayLayout.Arrange([Event("Akşam", 1380, 1440)], Day.AddDays(1)));
    }

    [Fact]
    public void Bitisi_baslangictan_once_olan_etkinlik_reddedilir()
    {
        Assert.Throws<ArgumentException>(() => Event("Ters", 600, 600));
    }
}
