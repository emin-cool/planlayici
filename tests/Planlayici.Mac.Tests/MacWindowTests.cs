using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Planlayici.App;
using Planlayici.Core;
using Planlayici.Tests;
using CalendarMode = Planlayici.App.CalendarMode;

namespace Planlayici.Mac.Tests;

public sealed class MacWindowTests : IDisposable
{
    private readonly TempDatabase _file = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 29, 9, 30, 0, TimeSpan.Zero));
    private MainViewModel _main = null!;
    private MainWindow _window = null!;
    private ReminderCards _reminders = null!;

    private CalendarViewModel Calendar => _main.Calendar;

    public void Dispose()
    {
        if (_window is not null)
        {
            _window.IsExiting = true;
            _window.Close();
        }

        _file.Dispose();
    }

    [AvaloniaTheory]
    [InlineData("orman")]
    [InlineData("acik")]
    public void Her_sayfa_cizilir(string theme)
    {
        Open(theme);
        Shoot("hafta");
        Calendar.Mode = CalendarMode.Day;
        Shoot("gun");
        Calendar.Mode = CalendarMode.Month;
        Shoot("ay");
        Calendar.Mode = CalendarMode.Week;
        Calendar.Open(Calendar.Events[0]);
        Shoot("etkinlik");
        Calendar.CloseEditor.Execute(null);

        _main.IsTasks = true;
        _main.Tasks.Rows[0].Open.Execute(null);
        Shoot("gorev");
        _main.Tasks.PlanTime.Execute(null);
        Shoot("zaman");
        _main.Tasks.HandleEscape();
        _main.Tasks.HandleEscape();
        _main.IsAccounts = true;
        Shoot("hesaplar");
        _main.IsSettings = true;
        Shoot("ayarlar");
        _main.QuickAdd.Open.Execute(null);
        _main.QuickAdd.Text = L.IsEnglish ? "tomorrow 3pm dentist" : "yarın 15:00 diş hekimi";
        Shoot("hizli");
    }

    [AvaloniaFact]
    public void Bos_saate_cift_tiklamak_yeni_etkinlik_acar()
    {
        Open();
        var at = PointInHours(day: 4, minute: 13 * 60 + 40);
        Click(at);
        Click(at);

        Assert.True(Calendar.IsEditing);
        Assert.Equal((new DateOnly(2027, 1, 1), "13:30"), (Calendar.Editor!.StartDate, Calendar.Editor.StartTime));
    }

    [AvaloniaFact]
    public void Etkinlik_suruklenince_tasinir_ve_kenarindan_uzar()
    {
        Open();
        var item = Calendar.Events.First(e => !e.IsAllDay && e.Start == new DateTime(2026, 12, 29, 14, 0, 0));
        Drag(PointInHours(1, 14 * 60 + 30), PointInHours(4, 11 * 60 + 30));
        var moved = Calendar.Events.Single(e => e.Id == item.Id);
        Assert.Equal(new DateTime(2027, 1, 1, 11, 0, 0), moved.Start);

        Drag(PointInHours(4, 11 * 60 + 57), PointInHours(4, 12 * 60 + 57));
        Assert.Equal(new DateTime(2027, 1, 1, 13, 0, 0), Calendar.Events.Single(e => e.Id == item.Id).End);
    }

    [AvaloniaFact]
    public void Kisayolla_acilan_hizli_ekleme_enter_ile_kaydeder()
    {
        Open();
        var command = _window.PlatformSettings!.HotkeyConfiguration.CommandModifiers == KeyModifiers.Meta
            ? RawInputModifiers.Meta
            : RawInputModifiers.Control;
        _window.KeyPress(Key.K, command, PhysicalKey.K, "k");
        Settle();
        Assert.True(_main.QuickAdd.IsOpen);

        _window.KeyTextInput("yarın 15:00 diş hekimi");
        _window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Settle();

        Assert.False(_main.QuickAdd.IsOpen);
        Assert.Contains(Calendar.Events, e => e.Title == "Diş hekimi" && e.Start == new DateTime(2026, 12, 30, 15, 0, 0));
    }

    [AvaloniaFact]
    public void Sag_tikla_kopyalanir_ve_bos_saate_yapistirilir()
    {
        Open();
        var block = _window.GetVisualDescendants().OfType<EventBlock>().First(b => b.Placement is { ColumnCount: 1 });
        ChooseFromMenu(block.TranslatePoint(new Point(20, 10), _window)!.Value, "Kopyala");
        ChooseFromMenu(PointInHours(6, 9 * 60 + 40), "Yapıştır");

        Assert.Contains(Calendar.Events, e => e.Title == block.Event.Title && e.Start == new DateTime(2027, 1, 3, 9, 30, 0));
        Shoot("yapistirildi");

        var pasted = Calendar.Events.Single(e => e.Start == new DateTime(2027, 1, 3, 9, 30, 0));
        ChooseFromMenu(PointInHours(6, 9 * 60 + 45), pasted.Color == EventColor.Sand ? "Mavi" : "Kum");
        Assert.NotEqual(pasted.Color, Calendar.Events.Single(pasted.IsSameAs).Color);
    }

    [AvaloniaFact]
    public void Kaydedilmemis_degisiklik_varken_pencere_kapanmaz_sorar()
    {
        Open();
        Calendar.NewEvent.Execute(null);
        Calendar.Editor!.Title = "Yarım kalan";
        _window.Close();
        Settle();

        Assert.True(_window.IsVisible);
        Assert.True(_main.Prompts.IsOpen);
    }

    [AvaloniaFact]
    public void Ilk_acilista_karsilama_bir_kez_gorunur()
    {
        Open("acik", isDemo: false);
        var preferences = new Preferences(new SettingsStore(Path.Combine(_file.Folder, "ayar.json")));
        _main.Welcome(preferences, null);
        Assert.True(_main.Prompts.IsOpen);
        Shoot("karsilama");
        _window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Settle();
        Assert.False(_main.Prompts.IsOpen);

        _main.Welcome(preferences, null);
        Assert.False(_main.Prompts.IsOpen);
    }

    [AvaloniaFact]
    public void Arama_kisayolla_acilir_ve_Enter_ilk_sonuca_gider()
    {
        Open();
        _window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, null);
        Settle();
        Assert.True(Calendar.ShowsSearch);
        var title = Calendar.Events.First(e => !e.IsAllDay).Title;
        _window.KeyTextInput(title);
        Settle();
        Shoot("arama");
        Assert.NotEmpty(Calendar.SearchResults);
        _window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Settle();
        Assert.Equal(title, Calendar.Selected!.Title);
    }

    [AvaloniaFact]
    public void Kisayollar_gorunumu_ve_haftayi_degistirir()
    {
        Open();
        _window.KeyPress(Key.D3, RawInputModifiers.Control, PhysicalKey.Digit3, null);
        Assert.Equal(CalendarMode.Month, Calendar.Mode);
        _window.KeyPress(Key.D2, RawInputModifiers.Control, PhysicalKey.Digit2, null);
        Settle();
        var monday = Calendar.Days[0];
        _window.KeyPress(Key.Right, RawInputModifiers.Control, PhysicalKey.ArrowRight, null);
        Assert.Equal(monday.AddDays(7), Calendar.Days[0]);
        _window.KeyPress(Key.T, RawInputModifiers.Control, PhysicalKey.T, null);
        Assert.Equal(monday, Calendar.Days[0]);
    }

    [AvaloniaFact]
    public void Odaktaki_etkinlik_silme_tusuyla_silinir_ve_geri_gelir()
    {
        Open();
        var block = _window.GetVisualDescendants().OfType<EventBlock>().First(b => b.Event.Repeat == Repeat.None);
        var count = Calendar.Events.Count;
        block.Focus();
        _window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        Settle();
        Assert.Equal(count - 1, Calendar.Events.Count);
        _window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, null);
        Settle();
        Assert.Equal(count, Calendar.Events.Count);
    }

    [AvaloniaTheory]
    [InlineData("orman")]
    [InlineData("acik")]
    public void Yeni_sayfalar_cizilir(string theme)
    {
        Open(theme);
        _main.IsSummary = true;
        Shoot("ozet");
        Assert.True(_main.Summary!.HasTime);
        Assert.Contains(_window.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("Part") && b.Bounds.Height > 20);
        _window.Width = 800;
        Shoot("ozet-dar");
        _main.IsTasks = true;
        Shoot("gorev-dar");
        _window.Width = 1280;
        Shoot("gorev-liste");
        _main.IsSettings = true;
        Shoot("ayarlar");
        _main.IsCalendar = true;
        Calendar.NewEvent.Execute(null);
        Shoot("yeni-etkinlik");
        Assert.Equal(8, _window.GetVisualDescendants().OfType<RadioButton>().Count(b => b.Classes.Contains("ColorSwatch")));
    }

    [AvaloniaFact]
    public void Hatirlatma_karti_pencerede_cikar_ve_ertelenir()
    {
        Open();
        var start = _clock.Now.DateTime.AddMinutes(5);
        Calendar.Add(start, start.AddHours(1));
        Calendar.Editor!.Title = "Dişçi";
        Calendar.Editor.ReminderChoice = Calendar.Editor.ReminderChoices.First(c => c.ToString()!.StartsWith("10"));
        Calendar.Save.Execute(null);
        _reminders.Tick(canShow: true);
        Settle();
        Shoot("hatirlatma");
        var card = _reminders.Cards.Single(c => c.Title == "Dişçi");
        Assert.Contains(_window.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, "5 dk ertele") && b.IsEffectivelyVisible);
        card.Snooze.Execute(null);
        Assert.DoesNotContain(card, _reminders.Cards);
    }

    [AvaloniaFact]
    public void Tarih_alani_acilir_ve_gun_secilir()
    {
        Open();
        Calendar.NewEvent.Execute(null);
        Settle();
        var field = _window.GetVisualDescendants().OfType<DateField>().First(f => f.IsEffectivelyVisible);
        Click(field.TranslatePoint(new Point(20, 18), _window)!.Value);
        Shoot("tarih");
        var day = ((Control)field.Picker.Content!).GetLogicalDescendants().OfType<Button>()
            .First(b => Equals(b.Tag, new DateOnly(2026, 12, 31)));
        day.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

        Assert.Equal(new DateOnly(2026, 12, 31), Calendar.Editor!.StartDate);
    }

    [Fact]
    public void Anahtar_zinciri_sifreler_ve_geri_acar()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return; // Yalnız Mac'te denenebilir.
        }

        var protector = new KeychainSecretProtector($"Test {Guid.NewGuid():N}");
        try
        {
            var secret = protector.Protect([1, 2, 3]);
            Assert.Equal([1, 2, 3], protector.Unprotect(secret));
            secret[^1] ^= 1;
            Assert.NotNull(Record.Exception(() => OperatingSystem.IsMacOS() ? protector.Unprotect(secret) : null) as CryptographicException);
        }
        finally
        {
            protector.Forget();
        }
    }

    [AvaloniaTheory]
    [InlineData("orman")]
    [InlineData("acik")]
    public void Etkinlige_basinca_yaninda_kart_acilir(string theme)
    {
        Open(theme);
        var at = PointInHours(1, 14 * 60 + 30);
        Click(at);
        var card = _window.GetVisualDescendants().OfType<EventCardView>().Single();
        Assert.True(card.IsEffectivelyVisible);
        Assert.False(Calendar.IsEditing);
        Shoot("kart");

        // Kart etkinliğin üstünü örtmez ve pencerenin içinde kalır.
        var block = _window.GetVisualDescendants().OfType<EventBlock>().Single(b => b.Placement is not null && b.Event.IsSameAs(Calendar.Selected));
        Rect Place(Visual v) => new(v.TranslatePoint(default, _window)!.Value, v.Bounds.Size);
        Assert.False(Place(card).Intersects(Place(block)));
        Assert.True(new Rect(_window.Bounds.Size).Contains(Place(card)));

        _window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Settle();
        Assert.False(Calendar.HasCard);
        Assert.IsType<EventBlock>(_window.FocusManager!.GetFocusedElement());

        // Boşluğa basınca kapanır; aynı etkinliğe ikinci basış düzenlemeyi açar.
        Click(at);
        Click(PointInHours(4, 13 * 60));
        Assert.False(Calendar.HasCard);
        Click(at);
        Click(at);
        Assert.Equal((false, true), (Calendar.HasCard, Calendar.IsEditing));
        Calendar.CloseEditor.Execute(null);

        // Kart açıkken Enter düzenler, ⌫ siler.
        Click(at);
        var count = Calendar.Events.Count;
        _window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        Settle();
        Assert.Equal((count - 1, false), (Calendar.Events.Count, Calendar.HasCard));

        Calendar.Mode = CalendarMode.Month;
        Settle();
        Calendar.ShowCard(Calendar.Events[^1]);
        Shoot("ay-kart");
        Assert.True(new Rect(_window.Bounds.Size).Contains(Place(card)));
    }

    [AvaloniaFact]
    public void Kucuk_ayda_gune_basinca_takvim_o_haftaya_gider()
    {
        Open();
        _main.IsTasks = true;
        Settle();
        var month = _window.GetVisualDescendants().OfType<MiniMonthView>().Single();
        var day = month.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is MiniDay { IsInMonth: true, Text: "10" });
        Click(day.TranslatePoint(new Point(13, 13), _window)!.Value);
        Assert.Equal((true, new DateOnly(2026, 12, 7)), (_main.IsCalendar, Calendar.Days[0]));
        Shoot("kucuk-ay");

        _window.Height = 440;
        Shoot("alcak");
        Assert.False(month.IsVisible);
        _window.Height = 800;
        Settle();
        Assert.True(month.IsVisible);
    }

    private void Open(string theme = "orman", bool isDemo = true)
    {
        var data = _file.Open(_clock);
        var profile = PlannerProfile.FromArguments(["--demo"], DateOnly.FromDateTime(_clock.Now.DateTime));
        profile.SeedTo(data, TimeZoneInfo.Utc, 0);
        var settings = new SettingsStore(Path.Combine(_file.Folder, "ayar.json"));
        settings.Update(s => s with { Theme = theme });
        var events = new CalendarStore(data, _clock);
        var prompts = new PromptHost();
        var preferences = new Preferences(settings);
        _main = new MainViewModel(
            new CalendarViewModel(events, _clock, prompts),
            new TasksViewModel(new TaskStore(data), events, _clock, prompts),
            prompts,
            new AccountsViewModel(prompts),
            new MacSettingsViewModel(preferences, new ThemePicker(settings), new DataViewModel(
                data, events, new Backups(_file.Path), preferences, prompts, new FilePicker(() => _window), _clock,
                new UpdateCheck(new HttpClient(), new Version(1, 1, 0)), _ => { }, _ => { })),
            isDemo,
            _clock,
            new SummaryViewModel(events, new TaskStore(data), _clock));
        _reminders = new ReminderCards(new Reminders(data, _clock), _clock, () => false, Calendar.Reveal);
        _window = new MainWindow(_main) { Reminders = _reminders };
        _window.Show();
        Settle();
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>PLANLAYICI_GORUNTU klasörü verilmişse görüntüyü saklar; her durumda boş olmadığına bakar.</summary>
    private void Shoot(string name)
    {
        Settle();
        var frame = _window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("PLANLAYICI_GORUNTU") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, $"mac-{Themes.Current.Id}-{name}.png"));
        }
    }

    private Point PointInHours(int day, int minute)
    {
        var hours = _window.GetVisualDescendants().OfType<WeekHoursPanel>().Single();
        var width = (hours.Bounds.Width - WeekHoursPanel.GutterWidth) / 7;
        return hours.TranslatePoint(
            new Point(WeekHoursPanel.GutterWidth + (day + 0.5) * width, WeekHoursPanel.VerticalInset + minute / 60.0 * hours.HourHeight), _window)!.Value;
    }

    private void ChooseFromMenu(Point at, string command)
    {
        _window.MouseDown(at, MouseButton.Right);
        _window.MouseUp(at, MouseButton.Right);
        Settle();
        var item = _window.GetLogicalDescendants().Concat(Hosts().SelectMany(h => h.GetVisualDescendants()))
            .OfType<MenuItem>().Single(i => Equals(i.Header, L.T(command)));
        Assert.True(item.IsEffectivelyEnabled);
        Shoot($"menu-{command}");
        item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Settle();
        _window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Settle();
    }

    private IEnumerable<Visual> Hosts() => _window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.OverlayPopupHost>();

    private void Click(Point at)
    {
        _window.MouseDown(at, MouseButton.Left);
        _window.MouseUp(at, MouseButton.Left);
        Settle();
    }

    private void Drag(Point from, Point to)
    {
        _window.MouseDown(from, MouseButton.Left);
        for (var i = 1; i <= 8; i++)
        {
            _window.MouseMove(from + (to - from) * (i / 8.0), RawInputModifiers.LeftMouseButton);
            Settle();
        }

        _window.MouseUp(to, MouseButton.Left);
        Settle();
    }
}
