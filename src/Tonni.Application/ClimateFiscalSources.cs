using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class FiscalDocuments
{
    public const string ClimateTitle = "Nota fiscal de serviço";
    public const string ClimateOrderSource = "ordem-climatizacao";
    public const string ClimateContractSource = "mensalidade-climatizacao";
    public const string ClimateClosingSource = "fechamento-climatizacao";

    private sealed record ClimateFiscalOrigin
    {
        public required ClimateBill Bill { get; init; }
        public ushort? OrderNumber { get; init; }
        public string? ContractName { get; init; }
        public string? TaxId { get; init; }
        public bool Closing { get; init; }
        public string Kind => OrderNumber.HasValue ? ClimateOrderSource : Closing ? ClimateClosingSource : ClimateContractSource;
        public Guid SourceId => OrderNumber.HasValue ? Bill.OrderId!.Value : Bill.Id;
        public string Code => OrderNumber is ushort value ? RecordCode.Format(value, RecordCode.OrderPrefix)
            : RecordCode.Format(Bill.SequenceNumber, ClimateBilling.Prefix);
    }

    private IQueryable<ClimateFiscalOrigin> ClimateOrigins()
    {
        var orderRows = Local(db.Orders).AsNoTracking().Where(row => !row.Archived && row.Closed != null);
        return from bill in Local(db.ClimateBills).AsNoTracking()
               join unit in Local(db.ClientUnits).AsNoTracking() on bill.ClientUnitId equals (Guid?)unit.Id
               join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
               join item in orderRows on bill.OrderId equals item.Id into orders
               from order in orders.DefaultIfEmpty()
               join item in Local(db.ClimateContracts).AsNoTracking() on bill.ContractId equals item.Id into contracts
               from contract in contracts.DefaultIfEmpty()
               join entry in Local(db.ClimateClosings).AsNoTracking() on bill.Id equals entry.BillId into closings
               from closing in closings.DefaultIfEmpty()
               where bill.Cancelled == null && bill.Amount > 0 && (bill.Kind == ClimateBilling.Income && bill.EventId != null && order != null
                   && order.ClientUnitId == bill.ClientUnitId || bill.Kind == ClimateBilling.Monthly && bill.Competence != null && contract != null
                   && contract.ClientUnitId == bill.ClientUnitId || bill.Kind == ClimateBilling.Income && closing != null)
               select new ClimateFiscalOrigin { Bill = bill, TaxId = client.TaxId, OrderNumber = order == null ? null : order.SequenceNumber,
                   ContractName = contract == null ? null : contract.Name, Closing = closing != null };
    }

    private async Task<IReadOnlyList<FiscalSource>> ClimateSourcesAsync(string term, string? selected, CancellationToken ct)
    {
        var origins = ClimateOrigins();
        if (term.Length > 0)
        {
            var orderCode = RecordCode.Parse(term, RecordCode.OrderPrefix);
            var billCode = RecordCode.Parse(term, ClimateBilling.Prefix);
            origins = origins.Where(row => row.OrderNumber == orderCode && row.OrderNumber != null || row.Bill.SequenceNumber == billCode
                || row.Bill.ClientName.Contains(term) || row.Bill.Description.Contains(term) || row.ContractName != null && row.ContractName.Contains(term));
        }
        var rows = await origins.OrderByDescending(row => row.Bill.SequenceNumber).Take(40).ToArrayAsync(ct);
        var result = rows.Select(Choice).ToList();
        if (TryKey(selected, out var kind, out var id) && !result.Any(item => item.Key == selected))
        {
            var row = await FindClimateOriginAsync(kind, id, ct);
            if (row is not null) result.Insert(0, Choice(row));
        }
        return result;
    }

    private static FiscalSource Choice(ClimateFiscalOrigin row)
    {
        var suffix = row.Bill.Competence is DateOnly month ? $" · {month:MM/yyyy} · {row.ContractName}" : "";
        return new(Key(row.Kind, row.SourceId), row.Code, row.Bill.ClientName + suffix, row.Kind, Services);
    }

    private Task<ClimateFiscalOrigin?> FindClimateOriginAsync(string kind, Guid id, CancellationToken ct) => kind switch
    {
        ClimateOrderSource => ClimateOrigins().Where(row => row.OrderNumber != null && row.Bill.OrderId == id)
            .OrderByDescending(row => row.Bill.SequenceNumber).FirstOrDefaultAsync(ct),
        ClimateContractSource => ClimateOrigins().SingleOrDefaultAsync(row => row.Bill.Id == id && row.Bill.Kind == ClimateBilling.Monthly, ct),
        ClimateClosingSource => ClimateOrigins().SingleOrDefaultAsync(row => row.Bill.Id == id && row.Closing, ct),
        _ => throw new InvalidData("Selecione uma ordem, mensalidade ou fechamento da filial.")
    };

    private async Task<FiscalItem> ResolveClimateAsync(string kind, Guid id, CancellationToken ct)
    {
        var source = await FindClimateOriginAsync(kind, id, ct)
            ?? throw new InvalidData("A origem fiscal precisa de uma cobrança ativa da ordem, mensalidade ou fechamento.");
        var bill = source.Bill;
        return new(Key(source.Kind, source.SourceId), source.Code, bill.IssuedOn, bill.ClientName, source.TaxId, bill.Description,
            1, bill.Amount, 0, bill.Amount, null, bill.Competence,
            [new(bill.Description, 1, bill.Amount, bill.Amount)], 0, bill.Id);
    }
}
