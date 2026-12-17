using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalCalendarStatus(string? Calendar, bool Ready, bool Enabled, int Version, int Published,
    int Pending, int Failed, DateTimeOffset? LastChecked, IReadOnlyList<RentalCalendarRun> Recent);
public sealed record RentalCalendarRun(string Action, string Status, int Attempts, DateTimeOffset Date);
public sealed record RentalCalendarChange(bool Enabled, int Version);
public sealed record RentalCalendarEvent(string Title, DateOnly? StartDay, DateOnly? EndDay, DateTimeOffset? StartTime = null, DateTimeOffset? EndTime = null);
public enum RentalCalendarWrite { Saved, Deleted }

public interface IRentalCalendarRemote
{
    Task ProbeAsync(Guid branch, string calendar, CancellationToken ct);
    Task<RentalCalendarWrite> PutAsync(Guid branch, string calendar, string id, RentalCalendarEvent data, CancellationToken ct);
    Task RemoveAsync(Guid branch, string calendar, string id, CancellationToken ct);
}

public sealed class RentalCalendarDestinations(IConfiguration config)
{
    public static string BranchKey(Guid branch) => $"Tonni:RentalCalendar:Branches:{branch:N}";

    public string? Calendar(Guid branch)
    {
        var id = config[$"{BranchKey(branch)}:CalendarId"]?.Trim();
        return id is { Length: > 26 and <= 254 } && id.EndsWith("@group.calendar.google.com", StringComparison.OrdinalIgnoreCase)
            && id.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.' or '@' or '+') ? id.ToLowerInvariant() : null;
    }
}

public sealed partial class RentalCalendar(TonniDb db, Access access, AccessService audit, RentalCalendarDestinations destinations)
{
    public const string Path = "/ajustes/google-calendar";
    public const string Title = "Google Calendar";
    public const string ScanJob = "locacao.agenda_google_conferir";
    public const string EventJob = "locacao.agenda_google_evento";
    public const string Booking = "reserva";
    public const string Return = "devolucao";
    public const string Delivery = "entrega";

    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private sealed record Command(int Version, string? Kind = null, Guid? Source = null, bool Recheck = false);
    private readonly record struct Source(string Kind, Guid Id);

    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Active && unit.Can(Permission.Operations);

    public async Task<RentalCalendarStatus> ReadAsync(CancellationToken ct)
    {
        Require();
        var settings = await Find(db, Company, Branch).AsNoTracking().SingleOrDefaultAsync(ct);
        var target = destinations.Calendar(Branch);
        var jobs = Jobs(Company, Branch);
        var recent = await jobs.OrderByDescending(job => job.Done ?? job.Failed ?? job.Available).ThenByDescending(job => job.Id)
            .Take(15).Select(job => new RentalCalendarRun(job.Kind == ScanJob ? "Conferir agenda" : "Sincronizar evento",
                job.Failed != null ? "Falha" : job.Done != null
                    ? TonniDb.JsonText(job.Payload, "$.outcome") == "Substituída" ? "Substituída" : "Processada"
                    : job.Attempts > 0 ? "Em nova tentativa" : "Pendente",
                job.Attempts, job.Done ?? job.Failed ?? job.Available)).ToArrayAsync(ct);
        return new(settings?.CalendarId ?? target, target is not null && (settings is null || settings.CalendarId == target), settings?.Enabled == true,
            settings?.Version ?? 0, await Items(Company, Branch).CountAsync(row => !row.Removed, ct),
            await jobs.CountAsync(job => job.Done == null && job.Failed == null, ct),
            recent.Count(entry => entry.Status == "Falha"), settings?.LastChecked, recent);
    }

    public async Task ChangeAsync(RentalCalendarChange change, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var settings = await Find(db, Company, Branch).SingleOrDefaultAsync(ct);
        if ((settings?.Version ?? 0) != change.Version) throw new ConcurrentEdit();
        var target = change.Enabled ? destinations.Calendar(Branch) ?? throw new InvalidData("O calendário da filial precisa ser autorizado pela equipe Tonni.") : null;
        if (change.Enabled && settings is not null && settings.CalendarId != target)
            throw new InvalidData("A configuração do servidor indica outro calendário. Confira a agenda vinculada com a equipe Tonni.");
        if ((settings?.Enabled ?? false) == change.Enabled) return;
        if (settings is null)
        {
            if (await db.RentalCalendars.IgnoreQueryFilters().AnyAsync(row => row.CalendarId == target, ct))
                throw new InvalidData("Use um calendário dedicado a esta filial.");
            settings = new() { CompanyId = Company, BranchId = Branch, CalendarId = target! };
            db.RentalCalendars.Add(settings);
        }
        else settings.Version++;
        settings.Enabled = change.Enabled;
        if (change.Enabled) QueueScan(settings);
        audit.Log(Branch, change.Enabled ? "locacao.agenda_google_ativar" : "locacao.agenda_google_pausar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> RequestScanAsync(CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var settings = await Find(db, Company, Branch).SingleOrDefaultAsync(ct);
        if (settings is not { Enabled: true } || settings.CalendarId != destinations.Calendar(Branch))
            throw new InvalidData("Ative um calendário autorizado para solicitar a sincronização.");
        if (settings.ScanJobId is Guid existing && await Jobs(Company, Branch).AnyAsync(job => job.Id == existing && job.Done == null && job.Failed == null, ct))
            return existing;
        var id = QueueScan(settings);
        audit.Log(Branch, "locacao.agenda_google_solicitar");
        await db.SaveChangesAsync(ct);
        return id;
    }

    private Guid QueueScan(RentalCalendarSettings settings)
    {
        var job = AddJob(db, settings, ScanJob, new(settings.Version));
        settings.ScanJobId = job.Id;
        return job.Id;
    }

    internal static async Task EnqueueAsync(TonniDb db, Guid company, Guid branch, Guid source, string kind, CancellationToken ct)
    {
        var settings = await Find(db, company, branch).AsNoTracking().SingleOrDefaultAsync(row => row.Enabled, ct);
        if (settings is null) return;
        AddJob(db, settings, EventJob, new(settings.Version, kind, source));
        if (kind == Booking) AddJob(db, settings, EventJob, new(settings.Version, Return, source));
    }

    public async Task<Guid?> ProcessAsync(QueuedJob job, IRentalCalendarRemote remote, CancellationToken ct)
    {
        if (db.ProductSlug != "locacao" || job.Kind is not (ScanJob or EventJob) || db.Database.CurrentTransaction is null)
            throw new InvalidData("Tarefa de calendário inválida.");
        var command = JsonSerializer.Deserialize<Command>(job.Payload) ?? throw new InvalidData("Faltam dados do calendário.");
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) return null;
        DbScope.Context(db, job.CompanyId, [job.BranchId], null);
        var sql = $"SELECT * FROM `{db.Table("agenda_google_locacao")}` WHERE company_id = {{0}} AND branch_id = {{1}} FOR UPDATE";
        var settings = (await db.RentalCalendars.FromSqlRaw(sql, job.CompanyId.ToString("D"), job.BranchId.ToString("D"))
            .IgnoreQueryFilters().ToListAsync(ct)).SingleOrDefault();
        if (settings is not { Enabled: true } || settings.Version != command.Version) return null;
        if (settings.CalendarId != destinations.Calendar(job.BranchId)) throw new InvalidData("Confira o calendário autorizado para a filial.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        if (job.Kind == ScanJob)
        {
            if (settings.ScanJobId != job.Id) return null;
            await ScanAsync(settings, remote, timeout.Token);
            return job.Id;
        }
        if (command.Source is not Guid id || command.Kind is not (Booking or Return or Delivery)) throw new InvalidData("Origem do evento inválida.");
        return await ApplyAsync(settings, new(command.Kind, id), command.Recheck, remote, timeout.Token);
    }

    private async Task ScanAsync(RentalCalendarSettings settings, IRentalCalendarRemote remote, CancellationToken ct)
    {
        var company = settings.CompanyId;
        var branch = settings.BranchId;
        await remote.ProbeAsync(branch, settings.CalendarId, ct);
        var today = RentalAvailability.Today;
        var tracked = await Items(company, branch).AsNoTracking().Where(row => !row.Removed)
            .Select(row => new Source(row.Kind, row.SourceId)).ToArrayAsync(ct);
        var bookings = await LocalBookings(company, branch).Where(row => row.Confirmed != null && row.Cancelled == null && row.Ends >= today)
            .Select(row => row.Id).ToArrayAsync(ct);
        var first = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3));
        var deliveries = await LocalDeliveries(company, branch).Where(row => row.Cancelled == null && row.ScheduledAt >= first)
            .Select(row => row.Id).ToArrayAsync(ct);
        var sources = tracked.Concat(bookings.SelectMany(id => new[] { new Source(Booking, id), new Source(Return, id) }))
            .Concat(deliveries.Select(id => new Source(Delivery, id))).Distinct();
        foreach (var source in sources)
            AddJob(db, settings, EventJob, new(settings.Version, source.Kind, source.Id, Recheck: true));
        settings.LastChecked = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private async Task<Guid?> ApplyAsync(RentalCalendarSettings settings, Source source, bool recheck, IRentalCalendarRemote remote, CancellationToken ct)
    {
        var company = settings.CompanyId;
        var branch = settings.BranchId;
        var entry = await Items(company, branch).SingleOrDefaultAsync(row => row.Kind == source.Kind && row.SourceId == source.Id, ct);
        var data = await EventAsync(company, branch, source, ct);
        if (data is null)
        {
            if (entry is null || entry.Removed) return null;
            await remote.RemoveAsync(branch, settings.CalendarId, Id(entry, entry.Generation), ct);
            entry.Removed = true;
        }
        else
        {
            var fingerprint = Hash(JsonSerializer.Serialize(data));
            if (!recheck && entry is { Removed: false } && entry.Fingerprint == fingerprint) return source.Id;
            var added = entry is null;
            entry ??= new() { CompanyId = company, BranchId = branch, Kind = source.Kind, SourceId = source.Id };
            var generation = entry.Removed ? entry.Generation + 1 : entry.Generation;
            if (await remote.PutAsync(branch, settings.CalendarId, Id(entry, generation), data, ct) == RentalCalendarWrite.Deleted)
            {
                generation++;
                if (await remote.PutAsync(branch, settings.CalendarId, Id(entry, generation), data, ct) != RentalCalendarWrite.Saved)
                    throw new ExternalUnavailable("Não foi possível recriar o evento nesta tentativa.");
            }
            entry.Generation = generation;
            entry.Fingerprint = fingerprint;
            entry.Removed = false;
            if (added) db.RentalCalendarItems.Add(entry);
        }
        entry.Synced = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return source.Id;
    }

    private static string Id(RentalCalendarItem entry, int generation) =>
        Hash($"{entry.CompanyId:N}/{entry.BranchId:N}/{entry.Kind}/{entry.SourceId:N}/{generation}");
    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static IQueryable<RentalCalendarSettings> Find(TonniDb db, Guid company, Guid branch) =>
        db.RentalCalendars.IgnoreQueryFilters().Where(row => row.CompanyId == company && row.BranchId == branch);
    private IQueryable<RentalCalendarItem> Items(Guid company, Guid branch) =>
        db.RentalCalendarItems.IgnoreQueryFilters().Where(row => row.CompanyId == company && row.BranchId == branch);
    private IQueryable<QueuedJob> Jobs(Guid company, Guid branch) =>
        db.Jobs.AsNoTracking().Where(job => job.CompanyId == company && job.BranchId == branch && (job.Kind == ScanJob || job.Kind == EventJob));
    private static QueuedJob AddJob(TonniDb db, RentalCalendarSettings settings, string kind, Command data)
    {
        var job = new QueuedJob { CompanyId = settings.CompanyId, BranchId = settings.BranchId, Kind = kind,
            Payload = JsonSerializer.Serialize(data), Available = DateTimeOffset.UtcNow };
        db.Jobs.Add(job);
        return job;
    }

    private void Require()
    {
        if (db.ProductSlug != "locacao") throw new MissingRecord();
        if (access.Current is not { } unit || !CanManage(unit)) throw new AccessDenied();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }
}
