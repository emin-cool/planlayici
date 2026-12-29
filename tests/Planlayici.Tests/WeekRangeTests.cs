using System.Globalization;
using Planlayici.Core;

namespace Planlayici.Tests;

public class WeekRangeTests
{
    private static readonly DateOnly Monday28December = new(2026, 12, 28);

    [Theory]
    [InlineData(2026, 12, 28)]
    [InlineData(2026, 12, 31)]
    [InlineData(2027, 1, 1)]
    [InlineData(2027, 1, 3)]
    public void Hafta_pazartesi_baslar_ve_yil_sinirini_asar(int year, int month, int day)
    {
        var week = WeekRange.Containing(new DateOnly(year, month, day));

        Assert.Equal(Monday28December, week.Monday);
        Assert.Equal(DayOfWeek.Monday, week.Monday.DayOfWeek);
        Assert.Equal(new DateOnly(2027, 1, 3), week.Sunday);
    }

    [Fact]
    public void Pazar_bir_sonraki_haftaya_kaymaz()
    {
        Assert.Equal(new DateOnly(2026, 12, 21), WeekRange.Containing(new DateOnly(2026, 12, 27)).Monday);
        Assert.Equal(new DateOnly(2027, 1, 4), WeekRange.Containing(new DateOnly(2027, 1, 4)).Monday);
    }

    [Fact]
    public void Art_arda_iki_yil_boyunca_her_gun_kendi_haftasinda()
    {
        for (var date = new DateOnly(2026, 1, 1); date.Year < 2028; date = date.AddDays(1))
        {
            var week = WeekRange.Containing(date);
            Assert.Equal(DayOfWeek.Monday, week.Monday.DayOfWeek);
            Assert.True(week.Contains(date));
            Assert.Equal(7, week.Days.Count);
        }
    }

    [Fact]
    public void Basliklar_bolge_ayarindan_bagimsiz_turkce()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var week = WeekRange.Containing(Monday28December);

            Assert.Equal("28 Aralık – 3 Ocak", week.LongTitle);
            Assert.Equal("28 Ara – 3 Oca", week.ShortTitle);
            Assert.Equal("2026 / 2027", week.YearTitle);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Ayni_ay_icinde_ay_adi_ve_yil_bir_kez_yazilir()
    {
        var week = WeekRange.Containing(Monday28December).AddWeeks(2);

        Assert.Equal("11 – 17 Ocak", week.LongTitle);
        Assert.Equal("2027", week.YearTitle);
    }
}
