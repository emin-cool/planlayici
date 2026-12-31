using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace Planlayici.Core;

public enum SyncOutcome
{
    Done,
    Offline,

    /// <summary>Google geçici olarak kabul etmiyor.</summary>
    Busy,
    SignInNeeded,

    /// <summary>Google Cloud projesinde bu hizmetin API'si açılmamış.</summary>
    ApiDisabled,

    /// <summary>Seçilen takvim ya da liste artık yok.</summary>
    ResourceMissing,
    StorageFailed,
}

/// <summary>
/// Bir hizmetin eşitleme turu: önce Google'daki değişiklikler alınır, sonra bekleyen yerel değişiklikler
/// gönderilir. Verilere hep çağıranın iş parçacığında dokunur; ağ beklenirken kullanıcı çalışmaya devam eder.
/// </summary>
public abstract class ServiceSync
{
    private const int MaxRounds = 3;
    private bool _again;

    internal ServiceSync(PlannerData data, GoogleApi api, TimeProvider clock, string service)
    {
        (Data, Api, Clock, Service) = (data, api, clock, service);
    }

    internal PlannerData Data { get; }

    internal GoogleApi Api { get; }

    protected TimeProvider Clock { get; }

    protected string Service { get; }

    /// <summary>
    /// Eşlenecek takvimi ya da listeyi seçer. Aynısı yeniden seçilirse eşler ve bekleyenler korunur. Başkası
    /// seçilirse eldeki kayıtlar, istenmedikçe gönderilmez; yalnız bu bilgisayarda kalır.
    /// </summary>
    public static void Select(
        PlannerData data, TimeProvider clock, string service, string account, string resource, string name, bool uploadExisting)
    {
        var state = data.Read(t => SyncTables.State(t, service));
        if (state?.Account == account && state.Resource == resource)
        {
            data.ApplyRemote(new ChangeSet(), t => SyncTables.SaveState(t, state with { ResourceName = name }));
            return;
        }

        if (service == SyncServices.Calendar)
        {
            // Başka hesabın ek takvimleri artık okunamaz. Ana takvim seçilen ek takvimin etkinlikleri ise
            // yeni eşlemeyle Google'dan geri gelir.
            foreach (var extra in ExtraCalendars(data).Where(c => c.Account != account || c.Resource == resource))
            {
                CalendarSync.Remove(data, extra.Resource, keepsEvents: extra.Account != account);
            }
        }

        var existing = service == SyncServices.Calendar
            ? data.Events.Where(e => e.Root.Calendar is null).Select(e => e.Root.Id).ToList()
            : data.Tasks.Select(t => t.Id).ToList();
        data.ApplyRemote(new ChangeSet(), t =>
        {
            SyncTables.Forget(t, service);
            SyncTables.SaveState(t, new SyncState(service, account, resource, name, null, null, null));
            foreach (var id in existing)
            {
                if (uploadExisting)
                {
                    SyncTables.Enqueue(t, service, id, clock.GetUtcNow());
                }
                else
                {
                    SyncTables.KeepLocal(t, service, id);
                }
            }
        });
    }

    public static SyncState? StateOf(PlannerData data, string service) => data.Read(t => SyncTables.State(t, service));

    /// <summary>Ana takvimin yanında eşitlenenler.</summary>
    public static IReadOnlyList<SyncState> ExtraCalendars(PlannerData data) => data.Read(SyncTables.States)
        .Where(s => s.Service != SyncServices.Calendar && s.Service != SyncServices.Tasks).ToList();

    public static int CountPending(PlannerData data, string service) => data.Read(t => SyncTables.Queue(t, service).Count);

    public static IReadOnlyList<SyncNote> NotesOf(PlannerData data, string service) =>
        data.Read(t => SyncTables.Notes(t, service));

    public async Task<SyncOutcome> RunAsync(CancellationToken cancel)
    {
        if (StateOf(Data, Service) is null)
        {
            return SyncOutcome.ResourceMissing;
        }

        try
        {
            for (var round = 0; round < MaxRounds; round++)
            {
                _again = false;
                await PullAsync(cancel);
                await PushAsync(cancel);
                if (!_again)
                {
                    break;
                }
            }

            var done = State() with { SyncedAt = Clock.GetUtcNow() };
            Save(t => SyncTables.SaveState(t, done));
            return SyncOutcome.Done;
        }
        catch (GoogleUnavailableException e)
        {
            return e.IsOffline ? SyncOutcome.Offline : SyncOutcome.Busy;
        }
        catch (GoogleSignInException)
        {
            return SyncOutcome.SignInNeeded;
        }
        catch (GoogleApiException e)
        {
            // Tek kayda ait hatalar aşağıda ele alınır; buraya listenin kendisi ulaşır.
            return OutcomeOf(e);
        }
        catch (PlannerDataException)
        {
            return SyncOutcome.StorageFailed;
        }
    }

    internal static SyncOutcome OutcomeOf(GoogleApiException problem) => problem switch
    {
        { IsGone: true } => SyncOutcome.ResourceMissing,
        { Reason: "accessNotConfigured" or "SERVICE_DISABLED" } => SyncOutcome.ApiDisabled,
        { Status: HttpStatusCode.Forbidden } => SyncOutcome.SignInNeeded,
        _ => SyncOutcome.Busy,
    };

    internal abstract Task PullAsync(CancellationToken cancel);

    /// <summary>Kaydın yerel halini Google'a taşır. Kalıcı ret <see cref="GoogleApiException"/> ile bildirilir.</summary>
    internal abstract Task PushAsync(QueueItem item, CancellationToken cancel);

    /// <summary>Reddedilen kaydın kullanıcıya gösterilecek adı.</summary>
    internal abstract string? NameOf(Guid id);

    /// <summary>Bu tur bitince alma ve gönderme bir kez daha yapılsın.</summary>
    protected void RunAgain() => _again = true;

    internal SyncState State() => StateOf(Data, Service)!;

    internal void Save(Action<SqliteTransaction> write) => Data.ApplyRemote(new ChangeSet(), write);

    internal void Note(SqliteTransaction transaction, string text)
    {
        if (SyncTables.Notes(transaction, Service).All(n => n.Text != text))
        {
            SyncTables.AddNote(transaction, Service, Clock.GetUtcNow(), text);
        }
    }

    internal static DateTimeOffset UpdatedAt(JsonObject item) =>
        DateTimeOffset.TryParse(item.Text("updated"), out var moment) ? moment : DateTimeOffset.MinValue;

    private async Task PushAsync(CancellationToken cancel)
    {
        foreach (var item in Data.Read(t => SyncTables.Queue(t, Service)).Where(i => i.Error is null))
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                await PushAsync(item, cancel);
            }
            catch (GoogleApiException e)
            {
                // Yerel değişiklik silinmez; kayıt yeniden düzenlenene kadar gönderilmez.
                Save(t =>
                {
                    SyncTables.MarkError(t, Service, item, e.Message);
                    Note(t, L.F($"“{NameOf(item.LocalId) ?? L.T("Silinen kayıt")}” Google'a yazılamadı ({e.Message}). Değişiklik bu bilgisayarda duruyor."));
                });
            }
        }
    }
}
