using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestDocumentListFilter(string? Search, string? Kind, string? State, string? Origin, Guid? Order,
    DateOnly? From, DateOnly? To);
public sealed record PestDocumentListRow(Guid Id, Guid Order, string OrderCode, string OrderTitle, string Client, string Code, string Title, string Kind,
    string Origin, string Status, string Revision, DateTimeOffset At);
public sealed record PestDocumentLibrary(IReadOnlyList<PestDocumentListRow> Items, bool HasNext);

public sealed partial class PestDocuments
{
    public async Task<PestDocumentLibrary> ListAsync(PestDocumentListFilter filter, int page, CancellationToken ct)
    {
        Require();
        if (filter.Kind is { Length: > 0 } && !Kinds.Contains(filter.Kind) && filter.Kind != Certificate
            || filter.State is { Length: > 0 } && !States.Contains(filter.State)
            || filter.Origin is { Length: > 0 } && !Origins.Contains(filter.Origin)
            || filter.From > filter.To || filter.From is { Year: < 2000 or > 2100 } || filter.To is { Year: < 2000 or > 2100 })
            throw new InvalidData("Confira o tipo, a situação, a origem e o período.");
        var orderScope = Orders;
        if (filter.Order is Guid orderId)
        {
            if (!await Orders.AnyAsync(row => row.Id == orderId, ct)) throw new MissingRecord();
            orderScope = orderScope.Where(row => row.Id == orderId);
        }
        var captured = from row in Documents.AsNoTracking() join order in orderScope on row.OrderId equals order.Id
                       select new { row.Id, Order = order.Id, OrderNumber = order.SequenceNumber, OrderTitle = order.Title, row.Client,
                           Number = (ushort?)row.Number, row.Title, row.Kind, Origin = row.Mode,
                           Status = row.Archived ? Archived : row.RegisteredAt == null ? Draft : Registered, RevisionLabel = (string?)row.RevisionLabel,
                           StageRevision = (int?)null, At = row.RegisteredAt ?? row.Created };
        var stageKinds = StageDocumentCatalog.For(product).Where(item => StageDocuments.CanView(access.Unit, product, item)).Select(item => item.Key).ToArray();
        var emitted = from row in Local(db.IssuedStageDocuments).AsNoTracking() join order in orderScope on row.OrderId equals order.Id
                      join unit in Local(db.ClientUnits).AsNoTracking() on order.ClientUnitId equals unit.Id
                      join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                      join model in db.DocumentRevisions.AsNoTracking().Where(item => item.CompanyId == access.CompanyId)
                          on row.RevisionId equals model.Id into revisions
                      from revision in revisions.DefaultIfEmpty()
                      where stageKinds.Contains(row.Kind)
                      select new { row.Id, Order = order.Id, OrderNumber = order.SequenceNumber, OrderTitle = order.Title, Client = client.Name,
                          Number = (ushort?)null, Title = row.Name, Kind = row.Kind == "contrato-servico" ? Contract : Certificate, Origin = StageEmission,
                          Status = Registered, RevisionLabel = (string?)revision.Name, StageRevision = (int?)revision.Number, At = row.Issued };
        var query = captured.Concat(emitted);
        if (!string.IsNullOrEmpty(filter.Kind)) query = query.Where(row => row.Kind == filter.Kind);
        if (!string.IsNullOrEmpty(filter.Origin)) query = query.Where(row => row.Origin == filter.Origin);
        query = !string.IsNullOrEmpty(filter.State) ? query.Where(row => row.Status == filter.State) : query.Where(row => row.Status != Archived);
        if (filter.From is DateOnly first)
        {
            var start = ClimateAgenda.At(first, TimeOnly.MinValue);
            query = query.Where(row => row.At >= start);
        }
        if (filter.To is DateOnly last)
        {
            var end = ClimateAgenda.At(last.AddDays(1), TimeOnly.MinValue);
            query = query.Where(row => row.At < end);
        }
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, Prefix);
            var order = RecordCode.Parse(term, RecordCode.OrderPrefix);
            query = query.Where(row => row.Number == number && number != null || row.OrderNumber == order
                || row.Title.Contains(term) || row.Client.Contains(term) || row.OrderTitle.Contains(term));
        }
        var items = await query.OrderByDescending(row => row.At).ThenBy(row => row.Id)
            .Skip((Math.Clamp(page, 1, 3000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(items.Take(PageSize).Select(row => new PestDocumentListRow(row.Id, row.Order,
            RecordCode.Format(row.OrderNumber, RecordCode.OrderPrefix), row.OrderTitle, row.Client,
            row.Number is ushort number ? RecordCode.Format(number, Prefix) : "", row.Title, row.Kind, row.Origin, row.Status,
            row.StageRevision is int revision ? $"{row.RevisionLabel} · revisão {revision}" : row.RevisionLabel ?? "", row.At)).ToArray(), items.Length > PageSize);
    }
}
