using System.Net.Http;
using Planlayici.Core;

namespace Planlayici.Tests;

/// <summary>Geçici veritabanı ile sahte Google arasında eşitleme; bekleme süreleri kaydedilir, beklenmez.</summary>
public abstract class SyncTestBase : IDisposable
{
    private protected SyncTestBase()
    {
        Google = new FakeGoogle(Clock);
        Api = new GoogleApi(new HttpClient(Google), (renew, _) =>
        {
            Renewals += renew ? 1 : 0;
            return RenewToken is not null && renew ? RenewToken() : Task.FromResult(Google.AccessToken);
        }, (wait, _) =>
        {
            Waits.Add(wait);
            return Task.CompletedTask;
        });
        Data = Database.Open(Clock);
    }

    private protected TempDatabase Database { get; } = new();

    private protected FixedClock Clock { get; } = new(new DateTimeOffset(2026, 12, 30, 9, 0, 0, TimeSpan.Zero));

    private protected FakeGoogle Google { get; }

    private protected GoogleApi Api { get; }

    private protected PlannerData Data { get; set; }

    private protected List<TimeSpan> Waits { get; } = [];

    private protected int Renewals { get; private set; }

    private protected Func<Task<string>>? RenewToken { get; set; }

    private protected CalendarStore Events => new(Data, Clock);

    private protected TaskStore Tasks => new(Data);

    public void Dispose() => Database.Dispose();

    private protected static DateTime At(int day, int hour) => new DateTime(2026, 12, 1, hour, 0, 0).AddDays(day - 1);

    private protected void Later(int minutes = 10) => Clock.Now = Clock.Now.AddMinutes(minutes);

    private protected string Notes(string service) => string.Join('\n', ServiceSync.NotesOf(Data, service).Select(n => n.Text));
}
