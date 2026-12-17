using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimateManagementReports
{
    private async Task<Content> InventoryAsync(ClimateManagementFilter filter, bool export, CancellationToken ct)
    {
        var term = filter.Search ?? "";
        var rows = assets.EquipmentRows();
        if (filter.Client.HasValue) rows = rows.Where(row => row.ClientUnitId == filter.Client);
        if (filter.Status is not null) rows = rows.Where(row => row.Active == (filter.Status == "Ativo"));
        if (filter.EquipmentType is not null) rows = rows.Where(row => row.Form.Kind == filter.EquipmentType);
        if (filter.Refrigerant is not null) rows = rows.Where(row => row.Form.Refrigerant == filter.Refrigerant);
        if (filter.MinimumCapacity.HasValue) rows = rows.Where(row => row.Form.Capacity >= filter.MinimumCapacity);
        if (filter.MaximumCapacity.HasValue) rows = rows.Where(row => row.Form.Capacity <= filter.MaximumCapacity);
        if (term.Length > 0) rows = rows.Where(row => row.Name.Contains(term) || row.Context.Contains(term)
            || row.Form.Kind!.Contains(term) || row.Form.Refrigerant!.Contains(term) || row.Form.Serial!.Contains(term));

        var orders = ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersRead) ? Orders : Local(db.Orders).Where(_ => false);
        var service = from link in Local(db.ClimateOrderEquipment)
                      join order in orders on link.OrderId equals order.Id
                      where order.Closed != null
                      group order by link.EquipmentId into history
                      select new { Equipment = history.Key, Last = history.Max(order => order.Closed) };

        var query = from row in rows
                    join history in service on row.Id equals history.Equipment into visits
                    from visit in visits.DefaultIfEmpty()
                    orderby row.ClientName, row.PlaceName, row.Form.Code, row.Id
                    select new
                    {
                        row.Id, row.ClientName, row.PlaceName, row.Active, row.Form.Code, row.Form.Name,
                        row.Form.Kind, row.Form.Refrigerant, row.Form.Capacity, visit.Last
                    };
        var counts = await rows.GroupBy(row => row.Active).Select(group => new { Active = group.Key, Count = group.Count() }).ToArrayAsync(ct);
        var total = counts.Sum(row => row.Count);
        var slice = await SliceAsync(query, total, filter.Page, export, ct);
        return new(total, slice.Page, [new("Equipamento"), new("Modelo"), new("Cliente"), new("Local"), new("Tipo"), new("Refrigerante"),
            new("Capacidade (BTU/h)", Number), new("Último serviço", Date), new("Situação")],
            slice.Rows.Select(row => new ClimateManagementRow($"/equipamentos/{row.Id:D}", [Cell(row.Code), Cell(row.Name),
                Cell(row.ClientName), Cell(row.PlaceName), Cell(row.Kind), Cell(row.Refrigerant), Cell(row.Capacity),
                Cell(LocalDay(row.Last)), Cell(row.Active ? "Ativo" : "Arquivado")])).ToArray(),
            [new("Equipamentos", total), new("Ativos", counts.Where(row => row.Active).Sum(row => row.Count)),
                new("Arquivados", counts.Where(row => !row.Active).Sum(row => row.Count))]);
    }
}
