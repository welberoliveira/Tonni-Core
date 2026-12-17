using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestServiceCostInput(string? Name, decimal? Minimum, decimal? PerArea, int Version = 0);
public sealed record PestProductCostRow(Guid Id, Guid Lot, DateOnly Day, string Product, string Batch, string Unit, string Supplier,
    string Reference, decimal Quantity, decimal UnitCost, decimal Amount, bool Reversed);
public sealed record PestProductCostService(string Name, decimal Minimum, decimal PerArea, decimal? Actual, decimal? Difference);
public sealed record PestProductCostReport(string Company, string Branch, DateOnly From, DateOnly To, decimal Purchases, decimal Area,
    int Visits, int Measured, decimal? PerArea, decimal? PerVisit, IReadOnlyList<PestProductCostService> Services,
    IReadOnlyList<PestProductCostRow> Rows, int Count, int Page, bool HasNext);

public sealed partial class PestReports
{
    public const string ProductCostPath = "/relatorios/custo-produtos";
    public const string ProductCostTitle = "Custo de produtos";
    public bool MayReadProductCosts => product.Slug == "dedetizacao" && CanReadProductCosts(access.Unit);
    public static bool CanReadProductCosts(AllowedUnit unit) => unit.Can(Permission.Reports) && PestInventory.CanManagePurchase(unit);
    private IQueryable<PestServiceCost> ServiceCosts => db.PestServiceCosts
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public void RequireProductCosts()
    {
        Require();
        access.RequireAdmin();
        access.Require(Permission.Operations);
        access.Require(Permission.Finance);
    }

    public async Task<PestProductCostReport> ReadProductCostsAsync(DateOnly? from, DateOnly? to, int? page, bool export, CancellationToken ct)
    {
        RequireProductCosts();
        var last = to ?? PestMonitoring.Today;
        var first = from ?? new DateOnly(last.Year, last.Month, 1).AddMonths(-2);
        if (first.Year < 2000 || last.Year > 2100 || last < first || last.DayNumber - first.DayNumber > 365)
            throw new InvalidData("Escolha um período válido de até 366 dias entre 2000 e 2100.");
        var start = ClimateAgenda.At(first, TimeOnly.MinValue);
        var limit = ClimateAgenda.At(last.AddDays(1), TimeOnly.MinValue);
        var visits = Local(db.PestVisits).Where(row => row.Completed >= start && row.Completed < limit && row.Cancelled == null);
        var volume = await visits.GroupBy(row => 1).Select(group => new
        {
            Visits = group.Count(), Measured = group.Count(row => row.TreatedArea.HasValue), Area = group.Sum(row => row.TreatedArea ?? 0)
        }).SingleOrDefaultAsync(ct);
        var purchaseRows = await ReadRowsAsync(from row in Local(db.PestProductPurchases)
            join move in Local(db.PestStockMovements) on row.Id equals move.Id
            where row.Day >= first && row.Day <= last
            orderby row.Day descending, move.Created descending, row.Id
            select new PestProductCostRow(row.Id, row.LotId, row.Day, move.Product, move.Batch, move.Unit, row.Supplier, row.Reference,
                move.Quantity, row.UnitCost, row.Amount, row.ReversalId.HasValue), ct);
        var purchases = purchaseRows.Where(row => !row.Reversed).Sum(row => row.Amount);
        var area = volume?.Area ?? 0;
        var count = volume?.Visits ?? 0;
        decimal? perArea = area > 0 ? decimal.Round(purchases / area, 4, MidpointRounding.AwayFromZero) : null;
        decimal? perVisit = count > 0 ? decimal.Round(purchases / count, 2, MidpointRounding.AwayFromZero) : null;
        var references = await ServiceCosts.AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new PestProductCostService(row.Name, row.Minimum, row.PerArea, perArea, perArea - row.PerArea)).ToArrayAsync(ct);
        var index = Math.Clamp(page ?? 1, 1, 10000);
        audit.Log(Guid.Empty, export ? "dedet.custo_produto_exportar" : "dedet.custo_produto_consultar");
        await db.SaveChangesAsync(ct);
        return new(access.Unit.Company, access.Unit.Branch, first, last, purchases, area, count, volume?.Measured ?? 0, perArea, perVisit,
            references, export ? purchaseRows : purchaseRows.Skip((index - 1) * PageSize).Take(PageSize).ToArray(),
            purchaseRows.Length, index, !export && purchaseRows.Length > index * PageSize);
    }

    public async Task<PestServiceCost[]> ServiceCostsAsync(bool archived, CancellationToken ct)
    {
        RequireProductCosts();
        var rows = await ReadRowsAsync(ServiceCosts.AsNoTracking().Where(row => row.Active != archived).OrderBy(row => row.Name).ThenBy(row => row.Id), ct);
        audit.Log(Guid.Empty, "dedet.custo_servico_consultar");
        await db.SaveChangesAsync(ct);
        return rows;
    }

    public async Task<PestServiceCost> ServiceCostAsync(Guid id, CancellationToken ct)
    {
        RequireProductCosts();
        var row = await ServiceCosts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        audit.Log(id, "dedet.custo_servico_consultar");
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<Guid> SaveServiceCostAsync(Guid? id, PestServiceCostInput input, CancellationToken ct)
    {
        await LockServiceCostsAsync(ct);
        var name = CompanyService.Text(input.Name, "Serviço", 150);
        CheckRate(input.Minimum, 2, "Mínimo por visita");
        CheckRate(input.PerArea, 4, "Referência por m²");
        var row = id.HasValue ? await ServiceCosts.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord()
            : new PestServiceCost { CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id.HasValue && (row.Version != input.Version || !row.Active)) throw new ConcurrentEdit();
        if (await ServiceCosts.AnyAsync(item => item.Name == name && item.Id != row.Id, ct))
            throw new InvalidData("Já existe uma referência com este nome de serviço.");
        (row.Name, row.Minimum, row.PerArea) = (name, input.Minimum!.Value, input.PerArea!.Value);
        if (id.HasValue) row.Version++;
        else db.PestServiceCosts.Add(row);
        audit.Log(row.Id, id.HasValue ? "dedet.custo_servico_editar" : "dedet.custo_servico_cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetServiceCostActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await LockServiceCostsAsync(ct);
        var row = await ServiceCosts.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "dedet.custo_servico_restaurar" : "dedet.custo_servico_arquivar");
        await db.SaveChangesAsync(ct);
    }

    private async Task LockServiceCostsAsync(CancellationToken ct)
    {
        RequireProductCosts();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private static void CheckRate(decimal? amount, int decimals, string label)
    {
        if (amount is not >= 0 or > 999999999m || decimal.Round(amount.Value, decimals) != amount)
            throw new InvalidData($"{label}: confira o valor informado.");
    }
}
