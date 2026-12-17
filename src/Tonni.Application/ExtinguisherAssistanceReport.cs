using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record AssistanceFilter(Guid? Branch, string? Search, DateOnly? From, DateOnly? To, string? Status);

public sealed record AssistanceRow(Guid AssetId, string Serial, string Equipment, string Client, IReadOnlyList<string> Phones,
    string? City, DateOnly Day, string Source, string Status, Guid? AppointmentId, Guid? PlanId);

public sealed record AssistanceReport(Guid Branch, string BranchName, DateOnly Reference, DateOnly? From, DateOnly? To,
    string? Search, string Status, bool ShowContacts, int Page, int Total, IReadOnlyList<AssistanceRow> Rows);

public sealed class ExtinguisherAssistanceReport(TonniDb db, Access access, AccessService audit, ExtinguisherValidity validity)
{
    public const string Path = "/relatorios/assistencias";
    public const string Title = "Assistências a fazer";
    public const int PageSize = 25;
    public static IReadOnlyList<(string Key, string Label)> Statuses { get; } =
        [("todas", "Todas"), ("vencidas", "Vencidas"), ("hoje", "Para hoje"), ("a-vencer", "A vencer")];

    public IReadOnlyList<AllowedUnit> Units() => validity.Units();

    public async Task<AssistanceReport> ReadAsync(AssistanceFilter filter, int page, bool export, CancellationToken ct)
    {
        var branch = Units().SingleOrDefault(unit => unit.BranchId == (filter.Branch ?? access.BranchId)) ?? throw new AccessDenied();
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var status = string.IsNullOrWhiteSpace(filter.Status) ? "todas" : filter.Status;
        var from = filter.From;
        var to = filter.To ?? (from == null ? today.AddDays(30) : (DateOnly?)null);
        if (from is { Year: < 1000 } || to is { Year: < 1000 } || to < from || !Statuses.Any(option => option.Key == status))
            throw new InvalidData("Confira o período e a situação das assistências.");
        var search = string.IsNullOrWhiteSpace(filter.Search) ? null : CompanyService.Text(filter.Search, "Busca", 150);
        var showContacts = branch.Can(Permission.Clients);
        var candidates = Candidates(branch, search, from, to);
        candidates = status switch
        {
            "vencidas" => candidates.Where(row => row.Day < today),
            "hoje" => candidates.Where(row => row.Day == today),
            "a-vencer" => candidates.Where(row => row.Day > today),
            _ => candidates
        };
        var total = await candidates.CountAsync(ct);
        var sorted = candidates.OrderBy(row => row.Day).ThenBy(row => row.Client).ThenBy(row => row.Serial).ThenBy(row => row.AssetId);
        page = Math.Clamp(page, 1, 10000);
        var selected = await (export ? sorted : sorted.Skip((page - 1) * PageSize).Take(PageSize)).ToListAsync(ct);
        var directory = await ExtinguisherReportDirectory.ReadAsync(db, branch, selected.Select(row => row.LocalId).Distinct().ToArray(), ct);
        var mayOpen = branch.Can(Permission.Operations);
        var result = selected.Select(row =>
        {
            var location = directory.GetValueOrDefault(row.LocalId);
            return new AssistanceRow(row.AssetId, row.Serial, row.Equipment, row.Client,
                location?.Phones ?? [], location?.City, row.Day!.Value,
                row.AppointmentId.HasValue ? "Agenda de recarga" : row.PlanId.HasValue ? "Plano de recarga" : "Prazo de revisão",
                row.Day < today ? "Vencida" : row.Day == today ? "Para hoje" : "A vencer",
                mayOpen ? row.AppointmentId : null, mayOpen && branch.Administrator && !row.AppointmentId.HasValue ? row.PlanId : null);
        }).ToArray();
        audit.Log(Guid.Empty, export ? "oficina.assistencias_exportar" : "oficina.assistencias_consultar", branch: branch.BranchId);
        await db.SaveChangesAsync(ct);
        return new(branch.BranchId, branch.Branch, today, from, to, search, status, showContacts, page, total, result);
    }

    internal Task<int> CountForDashboardAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var branch = Units().SingleOrDefault(unit => unit.BranchId == access.BranchId) ?? throw new AccessDenied();
        return from > to ? Task.FromResult(0) : Candidates(branch, null, from, to).CountAsync(ct);
    }

    private sealed class Candidate
    {
        public Guid AssetId { get; init; }
        public required string Serial { get; init; }
        public required string Equipment { get; init; }
        public required string Client { get; init; }
        public Guid LocalId { get; init; }
        public DateOnly? Day { get; init; }
        public Guid? AppointmentId { get; init; }
        public Guid? PlanId { get; init; }
    }

    private IQueryable<Candidate> Candidates(AllowedUnit branch, string? search, DateOnly? from, DateOnly? to)
    {
        var openOrders = db.Orders.AsNoTracking().Where(row => row.CompanyId == branch.CompanyId && row.BranchId == branch.BranchId
            && !row.Archived && row.Closed == null);
        var recharges = db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == branch.CompanyId && row.BranchId == branch.BranchId
            && row.Stage == "recargas" && !row.Held);
        var appointments = db.ExtinguisherAppointments.AsNoTracking().Where(row => row.CompanyId == branch.CompanyId
            && row.BranchId == branch.BranchId && row.Kind == "Recarga" && row.Cancelled == null
            && (row.OrderId == null || openOrders.Any(order => order.Id == row.OrderId) && !recharges.Any(entry => entry.OrderId == row.OrderId)));
        var plans = db.ExtinguisherRechargePlans.AsNoTracking().Where(row => row.CompanyId == branch.CompanyId
            && row.BranchId == branch.BranchId && row.Active);
        if (!branch.Administrator)
        {
            var actor = access.User.Id;
            appointments = appointments.Where(row => row.TechnicianId == actor
                || openOrders.Any(order => order.Id == row.OrderId && order.AssignedId == actor));
            plans = plans.Where(row => row.TechnicianId == actor);
        }

        var bookingsByDate = appointments.OrderBy(row => row.Day).ThenBy(row => row.StartMinute).ThenBy(row => row.Id);
        var plansByDate = plans.OrderBy(row => row.NextDay).ThenBy(row => row.Id);
        var source = validity.Rows(branch);
        if (search is not null)
            source = source.Where(row => row.Serial.Contains(search) || row.Equipment.Contains(search) || row.Client.Contains(search));
        var locals = db.ClientUnits.AsNoTracking().Where(row => row.CompanyId == branch.CompanyId && row.BranchId == branch.BranchId && row.Active);
        var candidates =
            from asset in source
            join local in locals on asset.ClientUnitId equals local.Id
            let bookedOn = appointments.Where(row => row.AssetId == asset.AssetId && row.ClientUnitId == local.Id).Min(row => (DateOnly?)row.Day)
            let plannedOn = plans.Where(row => row.AssetId == asset.AssetId && row.ClientUnitId == local.Id).Min(row => (DateOnly?)row.NextDay)
            let day = bookedOn ?? plannedOn ?? asset.NextReview
            where day != null
            select new Candidate
            {
                AssetId = asset.AssetId, Serial = asset.Serial, Equipment = asset.Equipment, Client = asset.Client, LocalId = local.Id, Day = day,
                AppointmentId = bookingsByDate.Where(row => row.AssetId == asset.AssetId && row.ClientUnitId == local.Id)
                    .Select(row => (Guid?)row.Id).FirstOrDefault(),
                PlanId = plansByDate.Where(row => row.AssetId == asset.AssetId && row.ClientUnitId == local.Id)
                    .Select(row => (Guid?)row.Id).FirstOrDefault()
            };

        if (from is DateOnly start) candidates = candidates.Where(row => row.Day >= start);
        if (to is DateOnly end) candidates = candidates.Where(row => row.Day <= end);
        return candidates;
    }
}
