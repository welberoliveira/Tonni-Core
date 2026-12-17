using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterSupplyReference(Guid Id, string Code, string ProductCode, int Quantity, DateOnly DeliveryDay);

public sealed partial class WorkService
{
    private IQueryable<WaterSupplyContract> WaterContracts => db.WaterSupplyContracts.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private IQueryable<WaterSupplyOrder> WaterOrderLinks => db.WaterSupplyOrders.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private void RequireWaterSupply()
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        access.RequireAdmin();
        access.Require(Permission.Operations);
        access.Require(Permission.Finance);
    }

    public async Task<WaterSupplyChoice> WaterSupplyChoiceAsync(Guid id, CancellationToken ct)
    {
        RequireWaterSupply();
        var row = await WaterContracts.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (!row.Published.HasValue || row.Closed.HasValue || row.EndsOn < WaterPricing.Today)
            throw new InvalidData("Escolha um contrato ativo com vigência disponível.");
        return new(row.Id, WaterSupplyContracts.Code(row), row.ClientName, row.ClientUnitId, row.StartsOn, row.EndsOn);
    }

    private async Task<Guid?> BindWaterSupplyAsync(WorkOrder order, Guid id, DateOnly day, CancellationToken ct)
    {
        var contract = await WaterContracts.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (contract.ClientUnitId != order.ClientUnitId) throw new InvalidData("O cliente deve corresponder ao contrato.");
        var existing = await (from link in WaterOrderLinks
            join saved in db.Orders.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId) on link.OrderId equals saved.Id
            where link.ContractId == id && link.DeliveryDay == day
            select new { saved.Id, saved.Title, saved.AssignedId }).SingleOrDefaultAsync(ct);
        if (existing is not null)
        {
            if (existing.Title == order.Title && existing.AssignedId == order.AssignedId) return existing.Id;
            throw new ConcurrentEdit("Já existe um pedido deste contrato para a data informada.");
        }
        if (!contract.Published.HasValue || contract.Closed.HasValue || day < contract.StartsOn || day > contract.EndsOn || day < WaterPricing.Today)
            throw new InvalidData("Informe uma entrega de hoje em diante, dentro da vigência do contrato ativo.");
        if (!await db.Stock.AnyAsync(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.Id == contract.ProductId && row.Active, ct))
            throw new InvalidData("Restaure o produto contratado antes de iniciar um pedido.");
        db.WaterSupplyOrders.Add(new WaterSupplyOrder { CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id,
            ContractId = id, DeliveryDay = day, ContractVersion = contract.Version });
        return null;
    }

    private async Task<SupplyTerms?> WaterSupplyForOrderAsync(WorkOrder order, CancellationToken ct)
    {
        if (product.Slug != "agua-e-gas") return null;
        var terms = await (from link in WaterOrderLinks
            join contract in WaterContracts on link.ContractId equals contract.Id
            join stock in db.Stock.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId) on contract.ProductId equals stock.Id
            where link.OrderId == order.Id
            select new { link, contract, stock.Code }).SingleOrDefaultAsync(ct);
        return terms is null ? null : new(terms.link, terms.contract, terms.Code);
    }

    private sealed record SupplyTerms(WaterSupplyOrder Link, WaterSupplyContract Contract, string ProductCode)
    {
        public WaterSupplyReference Reference => new(Contract.Id, WaterSupplyContracts.Code(Contract), ProductCode, Contract.Quantity, Link.DeliveryDay);
    }
}
