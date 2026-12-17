using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record CustomerAssetFilter(Guid? Branch, Guid? Customer, string? Search, DateOnly? From, DateOnly? To, string? Status);

public sealed record CustomerAssetRow(Guid Asset, Guid? Customer, string Client, bool CustomerActive, string Serial,
    string Equipment, string Site, IReadOnlyList<string> Phones, string? Address, string? City, DateOnly? LastIntake, string Status);

public sealed record CustomerAssetReport(Guid Branch, string BranchName, Guid? Customer, string? Search, DateOnly? From, DateOnly? To,
    string Status, bool ShowContacts, int Page, int Total, IReadOnlyList<CustomerAssetRow> Rows);

public sealed class ExtinguisherCustomerAssets(TonniDb db, Access access, AccessService audit, ExtinguisherValidity validity, ExtinguisherAssets assets)
{
    public const string Path = "/relatorios/ativos-de-clientes";
    public const string Title = "Ativos de clientes";
    public const int PageSize = 25;
    public static IReadOnlyList<(string Key, string Label)> Statuses { get; } =
        [("todos", "Todos"), ("ativos", "Ativos"), ("oficina", "Na oficina"), ("arquivados", "Arquivados")];

    public IReadOnlyList<AllowedUnit> Units() => validity.Units();

    public async Task<CustomerAssetReport> ReadAsync(CustomerAssetFilter filter, int page, bool export, CancellationToken ct)
    {
        var branch = Units().SingleOrDefault(unit => unit.BranchId == (filter.Branch ?? access.BranchId)) ?? throw new AccessDenied();
        var status = string.IsNullOrWhiteSpace(filter.Status) ? "todos" : filter.Status;
        if (filter.From is { Year: < 1000 } || filter.To is { Year: < 1000 } || filter.To < filter.From
            || filter.Customer == Guid.Empty || !Statuses.Any(option => option.Key == status))
            throw new InvalidData("Confira o cliente, o período de entrada e a situação dos ativos.");
        var search = CompanyService.Text(filter.Search, "Busca", 150, false);
        var showContacts = branch.Can(Permission.Clients);
        var orders = db.Orders.AsNoTracking().Where(row => row.CompanyId == branch.CompanyId && row.BranchId == branch.BranchId);
        if (!branch.Administrator) orders = orders.Where(row => row.AssignedId == access.User.Id);

        var receipts =
            from item in db.ExtinguisherReceiptItems.AsNoTracking()
            join receipt in db.ExtinguisherReceipts.AsNoTracking() on item.OrderId equals receipt.OrderId
            join order in orders on item.OrderId equals order.Id
            where item.CompanyId == branch.CompanyId && item.BranchId == branch.BranchId
                && receipt.CompanyId == branch.CompanyId && receipt.BranchId == branch.BranchId
            select new { item.AssetId, order.ClientUnitId, receipt.ReceivedOn, receipt.ReleasedOn };
        var period = receipts;
        if (filter.From is DateOnly from) period = period.Where(row => row.ReceivedOn >= from);
        if (filter.To is DateOnly to) period = period.Where(row => row.ReceivedOn <= to);

        var clients = db.ClientUnits.AsNoTracking().Where(row => row.CompanyId == branch.CompanyId && row.BranchId == branch.BranchId);
        if (filter.Customer is Guid client) clients = clients.Where(row => row.Id == client);
        var source = assets.Rows(branch);
        if (search.Length > 0)
            source = source.Where(row => row.Serial.Contains(search) || row.Name.Contains(search) || row.Site.Contains(search)
                || row.Client != null && row.Client.Contains(search));

        var hasPeriod = filter.From.HasValue || filter.To.HasValue;
        var candidates =
            from asset in source
            join customer in clients on asset.ClientUnitId equals (Guid?)customer.Id
            let lastIntake = period.Where(row => row.AssetId == asset.Id && row.ClientUnitId == customer.Id).Max(row => (DateOnly?)row.ReceivedOn)
            let inWorkshop = receipts.Any(row => row.AssetId == asset.Id && row.ClientUnitId == customer.Id && row.ReleasedOn == null)
            where (branch.Administrator && !hasPeriod) || lastIntake != null
            select new
            {
                asset.Id, asset.Serial, asset.Name, asset.Site, asset.Active, asset.Client, LocalId = customer.Id,
                CustomerActive = customer.Active, Address = showContacts ? customer.Address : null, LastIntake = lastIntake, InWorkshop = inWorkshop
            };

        candidates = status switch
        {
            "ativos" => candidates.Where(row => row.Active && !row.InWorkshop),
            "oficina" => candidates.Where(row => row.Active && row.InWorkshop),
            "arquivados" => candidates.Where(row => !row.Active),
            _ => candidates
        };

        var total = await candidates.CountAsync(ct);
        var sorted = candidates.OrderBy(row => row.Client).ThenBy(row => row.Serial).ThenBy(row => row.Id);
        page = Math.Clamp(page, 1, 10000);
        var selected = await (export ? sorted : sorted.Skip((page - 1) * PageSize).Take(PageSize)).ToListAsync(ct);
        var directory = await ExtinguisherReportDirectory.ReadAsync(db, branch, selected.Select(row => row.LocalId).Distinct().ToArray(), ct);
        var rows = selected.Select(row =>
        {
            var location = directory.GetValueOrDefault(row.LocalId);
            return new CustomerAssetRow(row.Id, showContacts ? row.LocalId : null, row.Client!, row.CustomerActive, row.Serial, row.Name,
                row.Site, location?.Phones ?? [], location?.Address ?? row.Address, location?.City, row.LastIntake,
                !row.Active ? "Arquivado" : row.InWorkshop ? "Na oficina" : "Ativo");
        }).ToArray();
        audit.Log(Guid.Empty, export ? "oficina.ativos_cliente_exportar" : "oficina.ativos_cliente_consultar", branch: branch.BranchId);
        await db.SaveChangesAsync(ct);
        return new(branch.BranchId, branch.Branch, filter.Customer, search.Length == 0 ? null : search, filter.From, filter.To, status,
            showContacts, page, total, rows);
    }
}
