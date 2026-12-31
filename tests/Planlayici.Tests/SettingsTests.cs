using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("planlayici-").FullName;

    private string FilePath => Path.Combine(_folder, "gorunum.json");

    private SettingsStore Store => new(FilePath);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Varsayilanlar_urun_kararlariyla_ayni()
    {
        var settings = Store.Load();

        Assert.True(settings is { ShowPanel: true, TicksWhenLocked: true, HidesDetails: false, HidesPastDays: false, HidesDone: true });
        Assert.Equal((PanelBackground.CustomImage, "Ctrl+Alt+C"), (settings.Background, settings.Hotkey));
        Assert.Null(settings.ImagePath);
    }

    [Fact]
    public void Ayarlar_kaydedilip_yeniden_acilista_ayni_gelir()
    {
        var startup = new FakeStartup();
        var settings = TestSettings.Create(Store, startup, pickImage: () => @"C:\resim\deniz.jpg");
        settings.ShowPanel = false;
        settings.TicksWhenLocked = false;
        settings.HidesDetails = true;
        settings.HidesPastDays = true;
        settings.HidesDone = false;
        settings.TextSize = 125;
        settings.StartsWithWindows = true;
        settings.ChooseImage.Execute(null);
        settings.Transparency = 40;
        settings.Blur = 80;
        settings.Apply.Execute(null);
        settings.CaptureHotkey.Execute(null);
        settings.PressHotkey(ModifierKeys.Control | ModifierKeys.Shift, Key.F9);

        Assert.True(startup.IsEnabled);
        Assert.Equal(
            new AppearanceSettings
            {
                ShowPanel = false,
                TicksWhenLocked = false,
                HidesDetails = true,
                HidesPastDays = true,
                HidesDone = false,
                TextSize = 125,
                ImagePath = @"C:\resim\deniz.jpg",
                Transparency = 40,
                Blur = 80,
                Hotkey = "Ctrl+Shift+F9",
            },
            Store.Load());
    }

    [Fact]
    public void Arka_plan_uygula_denene_kadar_kaydedilmez()
    {
        var settings = TestSettings.Create(Store);
        settings.Background = PanelBackground.Windows;
        Assert.True(settings.IsDirty);
        Assert.Equal(PanelBackground.CustomImage, Store.Load().Background);

        // Hemen kaydedilen başka bir ayar taslağı ne yazar ne de siler.
        settings.HidesDetails = true;
        Assert.Equal(PanelBackground.CustomImage, Store.Load().Background);
        Assert.Equal(PanelBackground.Windows, settings.Background);

        settings.Apply.Execute(null);
        Assert.False(settings.IsDirty);
        Assert.Equal(PanelBackground.Windows, Store.Load().Background);
    }

    [Fact]
    public void Cakisan_kisayol_kaydedilmez_ve_baska_birlesim_istenir()
    {
        var settings = TestSettings.Create(Store, tryHotkey: k => k.Key != Key.D);
        settings.CaptureHotkey.Execute(null);
        settings.PressHotkey(ModifierKeys.Control | ModifierKeys.Alt, Key.D);

        Assert.True(settings.IsCapturingHotkey);
        Assert.Contains("başka bir uygulamada", settings.HotkeyNotice);
        Assert.Equal("Ctrl+Alt+C", Store.Load().Hotkey);

        settings.PressHotkey(ModifierKeys.Control | ModifierKeys.Alt, Key.E);
        Assert.False(settings.IsCapturingHotkey);
        Assert.Null(settings.HotkeyNotice);
        Assert.Equal("Ctrl + Alt + E", settings.HotkeyText);
    }

    [Theory]
    [InlineData("Ctrl+Alt+C", "Ctrl+Alt+C")]
    [InlineData("ctrl + shift + 7", "Ctrl+Shift+7")]
    [InlineData("Win+F2", "Win+F2")]
    [InlineData("Shift+A", null)]
    [InlineData("C", null)]
    [InlineData("Ctrl+", null)]
    [InlineData("Ctrl+Enter", null)]
    [InlineData("", null)]
    public void Kisayol_metni_okunur(string text, string? expected) =>
        Assert.Equal(expected, KeyCombination.TryParse(text)?.ToString());

    [Fact]
    public void Windows_izin_vermezse_baslangic_ayari_acik_gorunmez()
    {
        var settings = TestSettings.Create(Store, new FakeStartup { Refuses = true });
        settings.StartsWithWindows = true;

        Assert.False(settings.StartsWithWindows);
        Assert.NotNull(settings.Notice);
    }

    [Fact]
    public void Ekran_degisince_eski_yer_birakilir()
    {
        Store.Update(s => s with { Panel = new PanelBounds(10, 10, 900, 600) });
        var settings = TestSettings.Create(Store);
        settings.Monitor = @"\\.\DISPLAY2";

        Assert.Equal((@"\\.\DISPLAY2", null), (Store.Load().Monitor, Store.Load().Panel));
    }

    [Fact]
    public void Eski_ayar_dosyasi_ve_gecersiz_degerler_guvenle_okunur()
    {
        File.WriteAllText(FilePath, """{ "Theme": "gece", "Transparency": 900, "Blur": -5, "Hotkey": null }""");
        var settings = Store.Load();

        Assert.Equal(("gece", 100, 0, "Ctrl+Alt+C"), (settings.Theme, settings.Transparency, settings.Blur, settings.Hotkey));
    }

    [Fact]
    public void Gecersiz_gorselde_uygulamanin_gorseline_doner_ve_nedenini_soyler()
    {
        var broken = Path.Combine(_folder, "bozuk.png");
        File.WriteAllText(broken, "görsel değil");
        foreach (var path in new[] { broken, Path.Combine(_folder, "yok.jpg"), _folder })
        {
            var look = PanelLook.From(new AppearanceSettings { ImagePath = path });
            Assert.NotNull(look.Image);
            Assert.NotNull(look.Notice);
        }

        Assert.Null(PanelLook.From(new AppearanceSettings()).Notice);
        Assert.Null(PanelLook.From(new AppearanceSettings { Background = PanelBackground.Windows }).Image);
    }

    public static TheoryData<string, string> Grounds()
    {
        var data = new TheoryData<string, string>();
        foreach (var theme in Themes.All)
        {
            foreach (var ground in new[] { "#FFFFFF", "#000000", "#808080", "#FFE680", "#0050C8" })
            {
                data.Add(theme.Id, ground);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Grounds))]
    public void En_saydam_ayarda_bile_yazi_acik_ve_koyu_zeminde_okunur(string themeId, string ground)
    {
        var theme = Themes.Find(themeId);
        var under = (Color)ColorConverter.ConvertFromString(ground);
        foreach (var look in new[] { PanelLook.SeeThrough, new PanelLook(null, under, under, null) })
        {
            var visible = PanelLook.Blend(theme.Color("AppBackground"), under, look.TintOpacity(theme, 100));
            Assert.True(PanelLook.Contrast(theme.Color("TextPrimary"), visible) >= 4.5);
            Assert.True(PanelLook.Contrast(theme.Color("TextSecondary"), visible) >= 4.5);
        }
    }

    [Fact]
    public void Cam_tamamen_saydamlasir_yazi_rengi_secilir_ve_uygula_ile_kaydedilir()
    {
        var settings = TestSettings.Create(Store);
        settings.Background = PanelBackground.Glass;
        settings.Glass = GlassTone.Dark;
        settings.Transparency = 100;
        settings.GlassTexts.Single(o => o.Accent == "#FFE38A").IsSelected = true;
        Assert.Equal(PanelBackground.CustomImage, Store.Load().Background);

        settings.Apply.Execute(null);
        var saved = Store.Load();
        Assert.Equal((PanelBackground.Glass, GlassTone.Dark, "#FFE38A"), (saved.Background, saved.Glass, saved.GlassText));
        Assert.Null(PanelLook.From(saved).Image);
        Assert.Equal(0, GlassLook.FilmOpacity(100));
        Assert.Equal((Color)ColorConverter.ConvertFromString("#FFE38A"), GlassLook.Text(saved));
        Assert.Equal(Colors.White, GlassLook.Text(saved with { GlassText = "bozuk" }));
    }

    [Theory]
    [InlineData("#101A2A")]
    [InlineData("#FFFFFF")]
    [InlineData("#111111")]
    [InlineData("#0B2A5B")]
    [InlineData("#FFE38A")]
    public void Camdaki_etkinlik_yazisi_her_zeminde_okunur(string text)
    {
        var settings = new AppearanceSettings { Background = PanelBackground.Glass, GlassText = text };
        var color = GlassLook.Text(settings);
        foreach (var theme in Themes.All)
        {
            var palette = GlassLook.Palette(settings, theme);
            foreach (var name in Enum.GetNames<EventColor>())
            {
                var fill = GlassLook.BlockFill(palette.Color($"{name}Fill"), color);
                foreach (var under in new[] { Colors.White, Colors.Black, Colors.Gray, Colors.RoyalBlue })
                {
                    Assert.True(PanelLook.Contrast(color, PanelLook.Blend(fill, under, fill.A / 255.0)) >= 4.5, $"{name} {under}");
                }
            }

            // Düzenlerken panel öne gelir; yazılar düz temadan gelir.
            Assert.Equal(palette.Color("TextPrimary"), ((SolidColorBrush)GlassLook.Resources(settings, theme, true)["TextPrimary"]).Color);
        }
    }

    [Fact]
    public void Saydamlik_sifirda_zemin_duz_renktir()
    {
        Assert.Equal(1, PanelLook.SeeThrough.TintOpacity(Themes.All[0], 0));
        Assert.InRange(PanelLook.SeeThrough.TintOpacity(Themes.All[0], 100), 0.3, 0.95);
    }
}
