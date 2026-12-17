using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ValidityFilter(Guid? Branch, string? Search, DateOnly? Reference, int? Days, string? Status, Guid? Alert = null,
    DateOnly? From = null, DateOnly? To = null);
public sealed record ValidityMetrics(int Overdue, int WithinSeven, int WithinThirty, int WithoutDate);
public sealed record ValidityTotals(int Overdue, int Expiring, int Current, int WithoutDate)
{
    public int Total => Overdue + Expiring + Current + WithoutDate;
}

public sealed record ValiditySummary(Guid Branch, string BranchName, string CompanyName, DateOnly Reference, int Days,
    DateOnly WindowEnd, string Status, DateOnly? From, DateOnly? To, bool HasSearch, ValidityTotals Totals);
public sealed record ValidityRow(Guid AssetId, string Serial, string Equipment, string Client, string Site, string Technician,
    Guid? OrderId, ushort OrderSequence, DateOnly? NextReview, string Result, bool PendingRecharge, Guid? InspectionEventId)
{
    public string OrderNumber => OrderId.HasValue ? RecordCode.Format(OrderSequence, RecordCode.OrderPrefix) : "";

    public string StateOn(DateOnly reference) => NextReview is not DateOnly date ? "Sem prazo informado"
        : date < reference ? "Vencido" : date == reference ? "Vence hoje" : "A vencer";
}

public sealed record ValidityReport(Guid Branch, string BranchName, DateOnly Reference, int Days, string Status, string? Search,
    ValidityMetrics Metrics, int Total, IReadOnlyList<ValidityRow> Rows, ValidityRow? Alert, DateOnly? From = null, DateOnly? To = null)
{
    public required ValidityTotals Totals { get; init; }
}

internal sealed class ValidityEntry
{
    public Guid AssetId { get; init; }
    public Guid ClientUnitId { get; init; }
    public required string Serial { get; init; }
    public required string Equipment { get; init; }
    public required string Client { get; init; }
    public required string Site { get; init; }
    public required string Technician { get; init; }
    public Guid? OrderId { get; init; }
    public ushort SequenceNumber { get; init; }
    public DateOnly? NextReview { get; init; }
    public required string Result { get; init; }
    public bool Pending { get; init; }
    public Guid? EventId { get; init; }

    public ValidityRow ToRow() => new(AssetId, Serial, Equipment, Client, Site, Technician,
        OrderId, SequenceNumber, NextReview, Result, Pending, EventId);
}

public sealed class ExtinguisherValidity(TonniDb db, Access access, AccessService audit, Product product)
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private const string RechargeRequired = "Recarga indicada";

    public static IReadOnlyList<(string Key, string Label)> Statuses { get; } =
    [
        ("intervalo", "Vencidos e a vencer no intervalo"), ("vencidos", "Vencidos"), ("sete", "Até 7 dias"),
        ("trinta", "Até 30 dias"), ("sem-prazo", "Sem prazo informado"), ("recargas", "Recarga indicada em ordem aberta"),
        ("inspecionados", "Com inspeção registrada"), ("todos", "Todos os extintores no painel")
    ];

    public IReadOnlyList<AllowedUnit> Units()
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        access.Require(Permission.Reports);
        if (!access.CanManageCompany) return [access.Unit];
        return access.Units.Where(unit => unit.CompanyId == access.CompanyId && unit.Active && unit.Administrator && unit.Can(Permission.Reports)).ToArray();
    }

    public const string SummaryFileName = "resumo-validades-extintores.pdf";

    public async Task<ValidityReport> ReadAsync(ValidityFilter filter, int page, int size, bool export, CancellationToken ct)
    {
        var selection = Select(filter);
        var reference = selection.Reference;
        var daysAvailable = DateOnly.MaxValue.DayNumber - reference.DayNumber;
        var seven = reference.AddDays(Math.Min(7, daysAvailable));
        var thirty = reference.AddDays(Math.Min(30, daysAvailable));
        var metrics = await selection.Listing.GroupBy(_ => 1).Select(group => new ValidityMetrics(
            group.Sum(row => row.NextReview < reference ? 1 : 0),
            group.Sum(row => row.NextReview >= reference && row.NextReview <= seven ? 1 : 0),
            group.Sum(row => row.NextReview >= reference && row.NextReview <= thirty ? 1 : 0),
            group.Sum(row => row.NextReview == null ? 1 : 0))).SingleOrDefaultAsync(ct) ?? new(0, 0, 0, 0);
        var totals = await TotalsAsync(selection, ct);
        var ordered = selection.Filtered.OrderBy(row => row.NextReview == null).ThenBy(row => row.NextReview).ThenBy(row => row.Serial).ThenBy(row => row.AssetId);
        size = Math.Clamp(size, 1, 100);
        var pageRows = export ? ordered : ordered.Skip((Math.Clamp(page, 1, 10000) - 1) * size).Take(size);
        var rows = (await pageRows.ToListAsync(ct)).Select(row => row.ToRow()).ToArray();
        var alert = !export && filter.Alert is Guid assetId
            ? (await selection.Filtered.SingleOrDefaultAsync(row => row.AssetId == assetId, ct))?.ToRow() ?? throw new MissingRecord()
            : null;
        audit.Log(Guid.Empty, export ? "oficina.validade_exportar" : "oficina.validade_consultar", branch: selection.Branch.BranchId);
        await db.SaveChangesAsync(ct);
        return new(selection.Branch.BranchId, selection.Branch.Branch, reference, selection.Days, selection.Status, selection.Search,
            metrics, totals.Total, rows, alert, filter.From, filter.To) { Totals = totals };
    }

    public Task<ValiditySummary> SummaryAsync(ValidityFilter filter, CancellationToken ct) =>
        ReadSummaryAsync(filter, "oficina.validade_resumo_consultar", ct);

    public async Task<byte[]> SummaryPdfAsync(ValidityFilter filter, CancellationToken ct)
    {
        var report = await ReadSummaryAsync(filter, "oficina.validade_resumo_exportar", ct);
        var status = Statuses.Single(option => option.Key == report.Status).Label;
        var lines = new List<string>
        {
            $"{report.CompanyName} · {report.BranchName}",
            $"Data de referência: {Day(report.Reference)}",
            $"Janela de vencimento: {report.Days} dias · até {Day(report.WindowEnd)}",
            $"Situação selecionada: {status}"
        };
        if (report.From is DateOnly from) lines.Add("Próxima revisão a partir de " + Day(from));
        if (report.To is DateOnly to) lines.Add("Próxima revisão até " + Day(to));
        if (report.HasSearch) lines.Add("Busca por equipamento ou cliente aplicada");
        lines.AddRange([
            "", $"Total de extintores: {report.Totals.Total}", $"Vencidos: {report.Totals.Overdue}",
            $"A vencer no intervalo: {report.Totals.Expiring}", $"Em dia após o intervalo: {report.Totals.Current}",
            $"Sem prazo informado: {report.Totals.WithoutDate}"
        ]);
        return PdfReport.Create("Resumo de validades de extintores", lines);
    }

    private async Task<ValiditySummary> ReadSummaryAsync(ValidityFilter filter, string action, CancellationToken ct)
    {
        var selection = Select(filter);
        var totals = await TotalsAsync(selection, ct);
        audit.Log(Guid.Empty, action, branch: selection.Branch.BranchId);
        await db.SaveChangesAsync(ct);
        return new(selection.Branch.BranchId, selection.Branch.Branch, selection.Branch.Company, selection.Reference, selection.Days,
            selection.Limit, selection.Status, filter.From, filter.To, selection.Search is not null, totals);
    }

    private static async Task<ValidityTotals> TotalsAsync(ValiditySelection selection, CancellationToken ct)
    {
        var reference = selection.Reference;
        var limit = selection.Limit;
        return await selection.Filtered.GroupBy(_ => 1).Select(group => new ValidityTotals(
            group.Sum(row => row.NextReview < reference ? 1 : 0),
            group.Sum(row => row.NextReview >= reference && row.NextReview <= limit ? 1 : 0),
            group.Sum(row => row.NextReview > limit ? 1 : 0),
            group.Sum(row => row.NextReview == null ? 1 : 0))).SingleOrDefaultAsync(ct) ?? new(0, 0, 0, 0);
    }

    private ValiditySelection Select(ValidityFilter filter)
    {
        var branch = Units().SingleOrDefault(unit => unit.BranchId == (filter.Branch ?? access.BranchId)) ?? throw new AccessDenied();
        var reference = filter.Reference ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, SaoPaulo).DateTime);
        var days = filter.Days ?? 30;
        var status = string.IsNullOrWhiteSpace(filter.Status) ? "intervalo" : filter.Status;
        var daysAvailable = DateOnly.MaxValue.DayNumber - reference.DayNumber;
        if (reference.Year < 1000 || days < 0 || days > daysAvailable || !Statuses.Any(option => option.Key == status))
            throw new InvalidData("Confira a data de referência, o intervalo em dias e a situação selecionada.");
        if (filter.From is { Year: < 1000 } || filter.To is { Year: < 1000 } || filter.To < filter.From)
            throw new InvalidData("Confira o período da próxima revisão.");
        var search = string.IsNullOrWhiteSpace(filter.Search) ? null : CompanyService.Text(filter.Search, "Busca", 150);
        var seven = reference.AddDays(Math.Min(7, daysAvailable));
        var thirty = reference.AddDays(Math.Min(30, daysAvailable));
        var limit = reference.AddDays(days);
        var listing = Rows(branch);
        if (search is not null)
            listing = listing.Where(row => row.Serial.Contains(search) || row.Equipment.Contains(search) || row.Client.Contains(search));
        if (filter.From is DateOnly from) listing = listing.Where(row => row.NextReview >= from);
        if (filter.To is DateOnly to) listing = listing.Where(row => row.NextReview <= to);

        var filtered = status switch
        {
            "intervalo" => listing.Where(row => row.NextReview <= limit),
            "vencidos" => listing.Where(row => row.NextReview < reference),
            "sete" => listing.Where(row => row.NextReview >= reference && row.NextReview <= seven),
            "trinta" => listing.Where(row => row.NextReview >= reference && row.NextReview <= thirty),
            "sem-prazo" => listing.Where(row => row.NextReview == null),
            "recargas" => listing.Where(row => row.Pending),
            "inspecionados" => listing.Where(row => row.OrderId != null),
            _ => listing
        };
        return new(branch, reference, days, limit, status, search, listing, filtered);
    }

    private static string Day(DateOnly day) => day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private sealed record ValiditySelection(AllowedUnit Branch, DateOnly Reference, int Days, DateOnly Limit, string Status, string? Search,
        IQueryable<ValidityEntry> Listing, IQueryable<ValidityEntry> Filtered);

    internal IQueryable<ValidityEntry> Rows(AllowedUnit branch)
    {
        var orders = db.Orders.AsNoTracking().Where(row => row.CompanyId == branch.CompanyId && row.BranchId == branch.BranchId);
        var events = db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == branch.CompanyId && row.BranchId == branch.BranchId && !row.Held);
        var profiles = db.ExtinguisherAssetProfiles.AsNoTracking().Where(row => row.CompanyId == branch.CompanyId && row.BranchId == branch.BranchId);
        var inspections = from inspection in db.ExtinguisherInspections.AsNoTracking()
                          join entry in events on inspection.EventId equals entry.Id
                          join order in orders on inspection.OrderId equals order.Id
                          where inspection.CompanyId == branch.CompanyId && inspection.BranchId == branch.BranchId
                            && !profiles.Any(profile => profile.Id == inspection.AssetId && profile.ClientUnitId != order.ClientUnitId)
                          select new { Inspection = inspection, Entry = entry, Order = order };

        // Select the current inspection before filtering dates, names or assignments so an older record cannot reappear.
        var latest = inspections.Where(row => !inspections.Any(other => other.Inspection.AssetId == row.Inspection.AssetId
            && (other.Entry.Created > row.Entry.Created || other.Entry.Created == row.Entry.Created
                && (other.Order.SequenceNumber > row.Order.SequenceNumber || other.Order.SequenceNumber == row.Order.SequenceNumber
                    && other.Entry.ResultVersion > row.Entry.ResultVersion))));
        if (!branch.Administrator) latest = latest.Where(row => row.Order.AssignedId == access.User.Id);

        var listing = from row in latest
                      join asset in db.Catalog.AsNoTracking() on row.Inspection.AssetId equals asset.Id
                      join receipt in db.ExtinguisherReceipts.AsNoTracking() on row.Order.Id equals receipt.OrderId
                      join local in db.ClientUnits.AsNoTracking() on row.Order.ClientUnitId equals local.Id
                      join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
                      join actor in db.Accounts.AsNoTracking() on row.Entry.ActorId equals actor.Id into actors
                      from actor in actors.DefaultIfEmpty()
                      where asset.CompanyId == branch.CompanyId && asset.BranchId == branch.BranchId && asset.Active
                          && receipt.CompanyId == branch.CompanyId && receipt.BranchId == branch.BranchId
                      select new
                      {
                          AssetId = asset.Id, Serial = asset.Code, Equipment = asset.Name, Client = client.Name, ClientUnitId = local.Id,
                          Site = profiles.Any(profile => profile.Id == asset.Id) ? asset.Detail : receipt.Site,
                          Technician = actor == null ? "—" : actor.Name, OrderId = (Guid?)row.Order.Id, row.Order.SequenceNumber,
                          row.Inspection.NextReview, row.Inspection.Result,
                          Pending = row.Inspection.Result == RechargeRequired && !row.Order.Archived && row.Order.Closed == null
                              && !events.Any(entry => entry.OrderId == row.Order.Id && entry.Stage == "recargas"),
                          EventId = (Guid?)row.Inspection.EventId
                      };
        if (branch.Administrator)
        {
            var initial = from profile in profiles
                          join asset in db.Catalog.AsNoTracking() on profile.Id equals asset.Id
                          join unit in db.ClientUnits.AsNoTracking() on profile.ClientUnitId equals unit.Id
                          join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                          where asset.Active && asset.CompanyId == branch.CompanyId && asset.BranchId == branch.BranchId
                              && !inspections.Any(row => row.Inspection.AssetId == profile.Id)
                          select new
                          {
                              AssetId = asset.Id, Serial = asset.Code, Equipment = asset.Name, Client = client.Name, ClientUnitId = unit.Id, Site = asset.Detail,
                              Technician = "—", OrderId = (Guid?)null, SequenceNumber = (ushort)0, NextReview = profile.InitialReview,
                              Result = "Validade cadastrada", Pending = false, EventId = (Guid?)null
                          };
            listing = listing.Concat(initial);
        }

        return listing.Select(row => new ValidityEntry
        {
            AssetId = row.AssetId, ClientUnitId = row.ClientUnitId, Serial = row.Serial, Equipment = row.Equipment, Client = row.Client,
            Site = row.Site, Technician = row.Technician, OrderId = row.OrderId, SequenceNumber = row.SequenceNumber,
            NextReview = row.NextReview, Result = row.Result, Pending = row.Pending, EventId = row.EventId
        });
    }
}
