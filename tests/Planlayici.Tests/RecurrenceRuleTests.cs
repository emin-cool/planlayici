using Planlayici.Core;

namespace Planlayici.Tests;

public class RecurrenceRuleTests
{
    private static readonly DateOnly First = new(2026, 12, 28); // Pazartesi

    [Theory]
    [InlineData("FREQ=DAILY;INTERVAL=2", "28.12 30.12 01.01 03.01")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,WE", "28.12 30.12 04.01 06.01")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=TU", "28.12 29.12 12.01 26.01")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=SU,MO;WKST=SU", "28.12 10.01 11.01 24.01")]
    [InlineData("FREQ=MONTHLY", "28.12 28.01 28.02 28.03")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=31", "28.12 31.12 31.01 31.03")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=-1", "28.12 31.12 31.01 28.02")]
    [InlineData("FREQ=MONTHLY;BYDAY=4MO", "28.12 25.01 22.02 22.03")]
    [InlineData("FREQ=MONTHLY;BYDAY=-1FR", "28.12 29.01 26.02 26.03")]
    [InlineData("FREQ=YEARLY;BYMONTH=12;BYMONTHDAY=28", "28.12 28.12 28.12 28.12")]
    [InlineData("FREQ=DAILY;COUNT=3", "28.12 29.12 30.12")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO;COUNT=2", "28.12 04.01")]
    public void Kural_beklenen_gunleri_verir(string text, string expected)
    {
        var dates = RecurrenceRule.TryParse(text)!.Dates(First, First, First.AddYears(5)).Take(4);
        Assert.Equal(expected, string.Join(' ', dates.Select(d => d.ToString("dd.MM"))));
    }

    [Theory]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,WE")]
    [InlineData("FREQ=DAILY;INTERVAL=3")]
    [InlineData("FREQ=MONTHLY;BYDAY=2TU")]
    [InlineData("FREQ=YEARLY")]
    [InlineData("FREQ=WEEKLY;BYDAY=TU;COUNT=30")]
    public void Ileri_bir_araliktan_baslayinca_ayni_gunler_cikar(string text)
    {
        var rule = RecurrenceRule.TryParse(text)!;
        var from = First.AddDays(400);
        var to = from.AddDays(500);

        Assert.Equal(rule.Dates(First, First, to).Where(d => d >= from), rule.Dates(First, from, to));
    }

    [Theory]
    [InlineData("")]
    [InlineData("FREQ=HOURLY")]
    [InlineData("FREQ=2")]
    [InlineData("FREQ=WEEKLY;BYSETPOS=1")]
    [InlineData("FREQ=WEEKLY;BYDAY=2MO")]
    [InlineData("FREQ=YEARLY;BYWEEKNO=20")]
    [InlineData("FREQ=YEARLY;BYDAY=MO")]
    [InlineData("INTERVAL=2")]
    [InlineData("FREQ=DAILY;INTERVAL=0")]
    public void Desteklenmeyen_kural_yanlis_yorumlanmaz(string text) => Assert.Null(RecurrenceRule.TryParse(text));

    [Fact]
    public void Kural_Turkce_anlatilir()
    {
        Assert.Equal("Her hafta: Pzt, Çar", RecurrenceRule.TryParse("FREQ=WEEKLY;BYDAY=MO,WE")!.Describe());
        Assert.Equal("2 ayda bir: son Cum, 5 kez", RecurrenceRule.TryParse("FREQ=MONTHLY;INTERVAL=2;BYDAY=-1FR;COUNT=5")!.Describe());
    }
}
