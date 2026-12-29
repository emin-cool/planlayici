using Planlayici.Core;

namespace Planlayici.Tests;

public class PlannerProfileTests
{
    [Fact]
    public void Varsayilan_profil_bos_acilir()
    {
        var profile = PlannerProfile.FromArguments([], new DateOnly(2026, 12, 28));

        Assert.False(profile.IsDemo);
        Assert.Empty(profile.Events);
        Assert.Empty(profile.Tasks);
    }

    [Theory]
    [InlineData(2026, 12, 28)]
    [InlineData(2027, 6, 16)]
    public void Demo_kayitlari_verilen_gunun_haftasina_duser(int year, int month, int day)
    {
        var today = new DateOnly(year, month, day);
        var week = WeekRange.Containing(today);

        var profile = PlannerProfile.FromArguments(["--demo"], today);

        Assert.True(profile.IsDemo);
        Assert.NotEmpty(profile.Events);
        Assert.All(profile.Events, e => Assert.True(week.Contains(DateOnly.FromDateTime(e.Start))));
    }
}
