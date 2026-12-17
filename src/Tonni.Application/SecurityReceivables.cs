using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityChargeOrigin(Guid? OrderId, Guid? ContractId, Guid? SiteId = null);
public sealed record SecurityChargeSite(Guid Id, Guid ClientUnitId, string Name);
public sealed record SecurityChargeSource(Guid Id, bool IsContract, string Code, Guid ClientUnitId, string Client,
    Guid? SiteId, string? Site, string Description, decimal? SuggestedAmount, DateOnly StartsOn, DateOnly? EndsOn, Guid? Receivable = null)
{
    public string Key => (IsContract ? "contrato:" : "ordem:") + Id.ToString("D");
}
public sealed record SecurityChargeReference(Guid SiteId, string Site, string Code, Guid? ContractId, DateOnly? Period);
public sealed record SecurityChargePreview(string Client, SecurityChargeReference Origin, decimal Amount, IReadOnlyList<PayablePartInput> Parts);

public sealed partial class WorkshopReceivables
{
    public const string SecurityTitle = "Recebíveis e cobrança";
    public bool IsSecurity => product.Slug == "seguranca";
    private IQueryable<SecurityReceivableOrigin> SecurityOrigins => db.SecurityReceivableOrigins.AsNoTracking()
        .Where(item => item.CompanyId == Company && item.BranchId == Branch);
    private IQueryable<SecuritySite> ChargeSites => db.SecuritySites.AsNoTracking()
        .Where(item => item.CompanyId == Company && item.BranchId == Branch);
    private IQueryable<SecurityContract> ChargeContracts => db.SecurityContracts.AsNoTracking()
        .Where(item => item.CompanyId == Company && item.BranchId == Branch);

    public async Task<IReadOnlyList<SecurityChargeSite>> SecuritySitesAsync(CancellationToken ct)
    {
        RequireSecurityOrigin();
        return await ChargeSites.Where(item => item.Active).OrderBy(item => item.Name)
            .Select(item => new SecurityChargeSite(item.Id, item.ClientUnitId, item.Name)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<SecurityChargeSource>> SecuritySourcesAsync(CancellationToken ct)
    {
        RequireSecurityOrigin();
        var orders = await SecurityOrdersAsync(Orders.Where(item => item.Closed != null && !item.Archived
                && !Titles.Any(title => title.OrderId == item.Id)).OrderByDescending(item => item.Closed).ThenBy(item => item.Id).Take(150), ct);
        var contracts = await ChargeContracts.Where(item => item.State == SecurityContracts.Active).OrderByDescending(item => item.Number).Take(150).ToArrayAsync(ct);
        return [.. orders, .. contracts.Select(ContractSource)];
    }

    public async Task<SecurityChargeSource> SecuritySourceAsync(SecurityChargeOrigin origin, CancellationToken ct)
    {
        RequireSecurityOrigin();
        if (origin.OrderId is Guid order && origin.ContractId is null)
        {
            var record = (await SecurityOrdersAsync(Orders.Where(item => item.Id == order), ct)).SingleOrDefault();
            if (record is not null) return record;
            if (await Orders.AnyAsync(item => item.Id == order, ct)) throw new InvalidData("Conclua a ordem antes de criar a cobrança.");
            throw new MissingRecord();
        }
        if (origin.ContractId is Guid contract && origin.OrderId is null)
        {
            var record = await ChargeContracts.SingleOrDefaultAsync(item => item.Id == contract, ct) ?? throw new MissingRecord();
            if (record.State != SecurityContracts.Active) throw new InvalidData("Selecione um contrato ativo para criar a cobrança.");
            return ContractSource(record);
        }
        throw new InvalidData("Selecione uma ordem ou um contrato como origem da cobrança.");
    }

    public async Task<SecurityChargePreview> PreviewSecurityChargeAsync(Guid? id, ReceivableInput input, CancellationToken ct)
    {
        RequireSecurityOrigin();
        ValidateCharge(input);
        CompanyService.Text(input.Description, "Descrição", 250);
        CompanyService.Text(input.Reference, "Referência", 150, false);
        CompanyService.Text(input.ExpectedMethod, "Forma de pagamento prevista", 100, false);
        var schedule = ValidateParts(input.Parts ?? [new(input.DueOn, input.Amount)], input.IssuedOn, input.Amount);
        if (schedule[0].DueOn != input.DueOn) throw new InvalidData("Confira o primeiro vencimento.");
        if (id is Guid existing)
        {
            var title = await Titles.SingleOrDefaultAsync(item => item.Id == existing, ct) ?? throw new MissingRecord();
            Check(title, input.Version);
            if (title.ActivityRecorded) throw new InvalidData("A cobrança com recebimentos mantém os dados da emissão.");
            var origin = await CheckSecurityEditAsync(title, input, ct);
            return new(title.ClientName, Reference(origin), input.Amount, schedule);
        }
        var (binding, source) = await NewSecurityOriginAsync(input, ct);
        return new(source.Client, Reference(binding), input.Amount, schedule);
    }

    private async Task<SecurityChargeSource[]> SecurityOrdersAsync(IQueryable<WorkOrder> orders, CancellationToken ct)
    {
        var results = await (from order in orders
            join unit in db.ClientUnits.AsNoTracking() on order.ClientUnitId equals unit.Id
            join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
            where order.Closed != null && (!order.Archived || Titles.Any(title => title.OrderId == order.Id))
            select new
            {
                order.Id, order.SequenceNumber, order.Title, order.ClientUnitId, Client = client.Name, order.Amount, order.Closed,
                QuoteSite = db.SecurityQuotes.Where(item => item.CompanyId == Company && item.BranchId == Branch && item.OrderId == order.Id)
                    .Select(item => (Guid?)item.SiteId).FirstOrDefault(),
                QuoteAmount = db.SecurityQuotes.Where(item => item.CompanyId == Company && item.BranchId == Branch && item.OrderId == order.Id)
                    .Select(item => item.Total).FirstOrDefault(),
                VisitSite = db.SecurityVisits.Where(item => item.CompanyId == Company && item.BranchId == Branch && item.OrderId == order.Id)
                    .Select(item => (Guid?)item.SiteId).FirstOrDefault(),
                OccurrenceSite = db.SecurityOccurrences.Where(item => item.CompanyId == Company && item.BranchId == Branch &&
                        (item.OrderId == order.Id || db.SecurityReopenings.Any(history => history.CompanyId == item.CompanyId &&
                            history.BranchId == item.BranchId && history.OccurrenceId == item.Id && history.OrderId == order.Id)))
                    .Select(item => (Guid?)item.SiteId).FirstOrDefault(),
                Receivable = Titles.Where(item => item.OrderId == order.Id).Select(item => (Guid?)item.Id).FirstOrDefault()
            }).ToArrayAsync(ct);
        var references = results.Select(item => item.QuoteSite ?? item.VisitSite ?? item.OccurrenceSite).OfType<Guid>().Distinct().ToArray();
        var sites = await ChargeSites.Where(item => references.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Name, ct);
        return results.Select(item =>
        {
            var site = item.QuoteSite ?? item.VisitSite ?? item.OccurrenceSite;
            return new SecurityChargeSource(item.Id, false, RecordCode.Format(item.SequenceNumber, RecordCode.OrderPrefix), item.ClientUnitId, item.Client, site,
                site is Guid id ? sites.GetValueOrDefault(id) : null, item.Title, item.QuoteAmount ?? (item.Amount > 0 ? item.Amount : null),
                SecurityScheduling.LocalDate(item.Closed!.Value), null, item.Receivable);
        }).ToArray();
    }

    private static SecurityChargeSource ContractSource(SecurityContract item) => new(item.Id, true, RecordCode.Format(item.Number, "CM"),
        item.ClientUnitId, item.Client, item.SiteId, item.Site, "Manutenção · " + item.Site, null, item.StartsOn, item.EndsOn);

    private async Task<(SecurityReceivableOrigin Origin, SecurityChargeSource Source)> NewSecurityOriginAsync(ReceivableInput input, CancellationToken ct)
    {
        var submitted = input.SecurityOrigin ?? throw new InvalidData("Selecione a origem da cobrança.");
        var source = await SecuritySourceAsync(submitted, ct);
        if (source.ClientUnitId != input.ClientUnitId || input.IssuedOn < source.StartsOn || input.IssuedOn > source.EndsOn)
            throw new InvalidData("Confira o cliente e a data de emissão conforme a origem.");
        if (submitted.SiteId is Guid entered && source.SiteId is Guid fixedSite && entered != fixedSite)
            throw new InvalidData("Mantenha a unidade da origem.");
        var siteId = source.SiteId ?? submitted.SiteId;
        var site = await ChargeSites.SingleOrDefaultAsync(item => item.Id == siteId && item.ClientUnitId == input.ClientUnitId
            && (source.SiteId != null || item.Active), ct)
            ?? throw new InvalidData("Selecione uma unidade monitorada do cliente nesta filial.");
        DateOnly? period = source.IsContract ? new DateOnly(input.IssuedOn.Year, input.IssuedOn.Month, 1) : null;
        if (source.Receivable.HasValue || source.IsContract
            && await SecurityOrigins.AnyAsync(item => item.ContractId == source.Id && item.Period == period, ct))
            throw new ConcurrentEdit("Já existe cobrança para essa ordem ou competência do contrato.");
        return (new SecurityReceivableOrigin
        {
            CompanyId = Company, BranchId = Branch, ClientUnitId = input.ClientUnitId, SiteId = site.Id, Site = site.Name,
            ContractId = submitted.ContractId, Period = period, Code = source.Code, CreatedBy = access.User.Id
        }, source);
    }

    private async Task<SecurityReceivableOrigin> CheckSecurityEditAsync(WorkshopReceivable row, ReceivableInput input, CancellationToken ct)
    {
        var origin = await SecurityOrigins.SingleAsync(item => item.ReceivableId == row.Id, ct);
        if (input.SecurityOrigin is not { } submitted || submitted.OrderId != row.OrderId || submitted.ContractId != origin.ContractId
            || submitted.SiteId != origin.SiteId || input.ClientUnitId != row.ClientUnitId || input.IssuedOn != row.IssuedOn)
            throw new InvalidData("Mantenha a origem, o cliente, a unidade e a emissão da cobrança.");
        return origin;
    }

    private void RequireSecurityOrigin()
    {
        Require(manage: true);
        if (!IsSecurity) throw new MissingRecord();
        access.Require(Permission.Operations);
    }

    private static string SecurityStamp(ReceivableInput input) => AccessService.Hash(JsonSerializer.Serialize(new
    {
        input.ClientUnitId, input.SecurityOrigin, Description = input.Description?.Trim(), Reference = input.Reference?.Trim() ?? "",
        Method = input.ExpectedMethod?.Trim() ?? "", input.IssuedOn, input.DueOn, input.Amount,
        Parts = input.Parts ?? [new(input.DueOn, input.Amount)]
    }));

    private async Task<Dictionary<Guid, SecurityChargeReference>> SecurityReferencesAsync(Guid[] ids, CancellationToken ct)
    {
        if (!IsSecurity || ids.Length == 0) return [];
        var references = await SecurityOrigins.Where(item => ids.Contains(item.ReceivableId)).ToArrayAsync(ct);
        return references.ToDictionary(item => item.ReceivableId, Reference);
    }

    private static SecurityChargeReference Reference(SecurityReceivableOrigin origin) =>
        new(origin.SiteId, origin.Site, origin.Code, origin.ContractId, origin.Period);
}
