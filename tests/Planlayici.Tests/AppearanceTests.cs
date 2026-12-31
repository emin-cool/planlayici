using System.IO;
using System.Windows.Media;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

public class AppearanceTests
{
    private static readonly PanelBounds Screen = new(0, 0, 2048, 1152);
    private static readonly PanelBounds Panel = new(200, 100, 1000, 700);

    public static TheoryData<string> ThemeIds => new(Themes.All.Select(t => t.Id));

    [Fact]
    public void Tasima_boyutu_korur_ve_ekrandan_tasirmaz()
    {
        Assert.Equal(new PanelBounds(250, 60, 1000, 700), Panel.Drag(PanelEdges.None, 50, -40, Screen));
        Assert.Equal(new PanelBounds(1048, 452, 1000, 700), Panel.Drag(PanelEdges.None, 9999, 9999, Screen));
    }

    [Fact]
    public void Kenar_surukleme_karsi_kenari_sabit_tutar()
    {
        Assert.Equal(new PanelBounds(150, 100, 1050, 700), Panel.Drag(PanelEdges.Left, -50, 30, Screen));
        Assert.Equal(new PanelBounds(200, 100, 1040, 760), Panel.Drag(PanelEdges.Right | PanelEdges.Bottom, 40, 60, Screen));
    }

    [Fact]
    public void En_kucuk_boyutun_altina_inmez_ve_karsi_kenar_kaymaz()
    {
        var small = Panel.Drag(PanelEdges.Left | PanelEdges.Top, 9999, 9999, Screen);

        Assert.Equal((PanelBounds.MinimumWidth, PanelBounds.MinimumHeight), (small.Width, small.Height));
        Assert.Equal((Panel.Right, Panel.Bottom), (small.Right, small.Bottom));
    }

    [Fact]
    public void Ekran_kuculunce_kayitli_panel_gorunur_alana_cekilir()
    {
        var fitted = new PanelBounds(1500, 900, 1900, 1100).FitInto(new PanelBounds(0, 0, 1366, 720));

        Assert.Equal(new PanelBounds(0, 0, 1366, 720), fitted);
        Assert.Equal(new PanelBounds(0, 0, 640, 400), Panel.FitInto(new PanelBounds(0, 0, 640, 400)));
    }

    [Fact]
    public void Ayarlar_kalici_ve_alanlar_birbirini_ezmez()
    {
        var path = Path.Combine(Path.GetTempPath(), $"planlayici-{Guid.NewGuid():N}", "gorunum.json");
        try
        {
            Assert.Equal(new AppearanceSettings(), new SettingsStore(path).Load());

            Assert.True(new SettingsStore(path).Update(s => s with { Panel = Panel }));
            Assert.True(new SettingsStore(path).Update(s => s with { Theme = "gece" }));
            Assert.Equal(new AppearanceSettings("gece", Panel), new SettingsStore(path).Load());

            File.WriteAllText(path, "{ bozuk");
            Assert.Equal(new AppearanceSettings(), new SettingsStore(path).Load());
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void Secilen_tema_kaydedilir_ve_yeniden_acilista_gelir()
    {
        var path = Path.Combine(Path.GetTempPath(), $"planlayici-{Guid.NewGuid():N}.json");
        try
        {
            var picker = new ThemePicker(new SettingsStore(path));
            Assert.Equal("orman", picker.Selected.Id);

            picker.Options.Single(o => o.Name == "Erik").IsSelected = true;

            Assert.False(picker.SaveFailed);
            Assert.Equal("Erik", Assert.Single(picker.Options, o => o.IsSelected).Name);
            Assert.Equal("erik", new ThemePicker(new SettingsStore(path)).Selected.Id);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Bilinmeyen_tema_varsayilana_doner()
    {
        Assert.Equal("orman", Themes.Find("yok").Id);
        Assert.Equal("orman", Themes.Find(null).Id);
    }

    [Theory]
    [MemberData(nameof(ThemeIds))]
    public void Her_temada_metin_okunur(string id)
    {
        var theme = Themes.Find(id);
        (string Text, string Background)[] pairs =
        [
            ("TextPrimary", "AppBackground"), ("TextPrimary", "SideBackground"), ("TextPrimary", "RaisedBackground"),
            ("TextPrimary", "SelectedBackground"), ("TextPrimary", "SageFill"), ("TextPrimary", "IceFill"),
            ("TextPrimary", "SandFill"), ("TextSecondary", "AppBackground"), ("TextSecondary", "SideBackground"),
            ("OnAccent", "Accent"), ("Accent", "AppBackground"), ("NoticeText", "AppBackground"),
            .. Enum.GetNames<EventColor>().Select(color => ("TextPrimary", $"{color}Fill")),
        ];

        Assert.Equal(Themes.All[0].Colors.Keys.Order(), theme.Colors.Keys.Order());
        Assert.All(pairs, p =>
        {
            var ratio = PanelLook.Contrast(theme.Color(p.Text), theme.Color(p.Background));
            Assert.True(ratio >= 4.5, $"{id}: {p.Text}/{p.Background} = {ratio:0.00}");
        });

        // Özetteki çubuk ve listedeki renk noktası zeminden ayrılır.
        Assert.All(Enum.GetNames<EventColor>(), color => Assert.True(
            PanelLook.Contrast(theme.Color($"{color}Strip"), theme.Color("AppBackground")) >= 3, $"{id}: {color}"));
    }
}
