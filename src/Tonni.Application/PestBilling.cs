using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestBillingContract(Guid Id, Guid ClientId, string Number, string Contract, string Client, DateOnly? Through = null);
public sealed record PestBillingReference(Guid Order, string Contract, DateOnly ServedOn, DateOnly? Period, Guid? Visit);
public sealed record PestVisitCharge(Guid Visit, Guid Order, Guid ClientId, string Client, string Contract, string Site,
    DateOnly Period, Guid? Receivable, decimal? ApprovedAmount);

internal static class PestBilling
{
    public const string OrderStage = "recebiveis";
    public const string Recurring = "Contrato recorrente";
    public const string Service = "Serviço avulso";

    private static IQueryable<T> Scope<T>(IQueryable<T> rows, Guid company, Guid branch) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == company && row.BranchId == branch);

    private static Task<WorkEvent?> StageAsync(TonniDb db, WorkOrder order, string stage, CancellationToken ct) =>
        Scope(db.WorkEvents.AsNoTracking(), order.CompanyId, order.BranchId).Where(row => row.OrderId == order.Id && row.Stage == stage && !row.Held)
            .OrderByDescending(row => row.ResultVersion).FirstOrDefaultAsync(ct);

    internal static int? RecurringInterval(IReadOnlyDictionary<string, string> fields) => int.TryParse(fields.GetValueOrDefault("frequencia"), out var value)
        && value is > 0 and <= 3650 ? value : null;

    internal static DateOnly Month(DateOnly day) => new(day.Year, day.Month, 1);

    public static async Task<PestReceivableOrigin> InitialAsync(TonniDb db, WorkOrder order, Guid receivable, CancellationToken ct)
    {
        var inspection = await StageAsync(db, order, "certificados", ct)
            ?? throw new InvalidData("Registre o certificado de serviço antes de lançar a cobrança.");
        var contract = await StageAsync(db, order, "contratos", ct);
        var fields = contract is null ? [] : WorkService.Parse(contract.Values);
        var servedOn = ClimateAgenda.LocalDay(inspection.Created);
        var recurring = RecurringInterval(fields).HasValue;
        var through = recurring ? await PestRecurringContracts.EndDateAsync(db, order.CompanyId, order.BranchId, order.Id, ct) : null;
        var period = recurring && (!through.HasValue || servedOn <= through) ? Month(servedOn) : (DateOnly?)null;
        if (period.HasValue && await Scope(db.PestReceivableOrigins, order.CompanyId, order.BranchId)
            .AnyAsync(row => row.OrderId == order.Id && row.Period == period, ct))
            throw new ConcurrentEdit("Já existe cobrança para o contrato nesta competência.");
        return new() { CompanyId = order.CompanyId, BranchId = order.BranchId, ReceivableId = receivable, OrderId = order.Id,
            CertificateEventId = inspection.Id, ServedOn = servedOn, Period = period, Contract = fields.GetValueOrDefault("contrato") ?? "" };
    }

    public static async Task<PestBillingContract[]> ContractsAsync(TonniDb db, Guid company, Guid branch, CancellationToken ct)
    {
        var orders = Scope(db.Orders.AsNoTracking(), company, branch);
        var events = Scope(db.WorkEvents.AsNoTracking(), company, branch).Where(row => row.Stage == "contratos" && !row.Held);
        var closures = PestRecurringContracts.InBranch(db, company, branch);
        var visits = Scope(db.PestVisits.AsNoTracking(), company, branch).Where(row => row.Kind == PestVisits.Recurring && row.Completed != null && row.Cancelled == null);
        var rows = await (from order in orders
                          join local in Scope(db.ClientUnits.AsNoTracking(), company, branch) on order.ClientUnitId equals local.Id
                          join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
                          where !order.Archived && order.Closed != null && local.Active && visits.Any(row => row.OrderId == order.Id)
                          orderby client.Name, order.SequenceNumber
                          select new { Order = order, Client = client.Name, Fields = events.Where(row => row.OrderId == order.Id)
                              .OrderByDescending(row => row.ResultVersion).Select(row => row.Values).FirstOrDefault(),
                              Through = closures.Where(row => row.OrderId == order.Id).Select(row => (DateOnly?)row.Through).FirstOrDefault() }).ToListAsync(ct);
        return rows.Where(row => row.Fields is not null).Select(row => new { row.Order, row.Client, row.Through, Fields = WorkService.Parse(row.Fields!) })
            .Where(row => RecurringInterval(row.Fields).HasValue).Select(row => new PestBillingContract(row.Order.Id, row.Order.ClientUnitId, row.Order.Number,
                row.Fields.GetValueOrDefault("contrato") ?? "", row.Client, row.Through)).ToArray();
    }

    public static async Task<PestReceivableOrigin> OccurrenceAsync(TonniDb db, Guid company, Guid branch, ReceivableInput input,
        Guid receivable, CancellationToken ct)
    {
        if (input.Operation is not Guid operation || operation == Guid.Empty || input.ContractOrder is not Guid contractId
            || input.Period is not DateOnly period || period.Day != 1 || period.Year is < 2000 or > 2100 || period > Month(WorkshopPayables.Today))
            throw new InvalidData("Informe o contrato e a competência do atendimento.");
        var order = await Scope(db.Orders.AsNoTracking(), company, branch).SingleOrDefaultAsync(row => row.Id == contractId && !row.Archived, ct)
            ?? throw new MissingRecord();
        if (order.Closed is null || order.ClientUnitId != input.ClientUnitId)
            throw new InvalidData("Escolha um contrato encerrado no fluxo da ordem, vinculada ao cliente da filial.");
        var contractEvent = await StageAsync(db, order, "contratos", ct) ?? throw new InvalidData("O contrato precisa estar confirmado na ordem.");
        var fields = WorkService.Parse(contractEvent.Values);
        if (!RecurringInterval(fields).HasValue) throw new InvalidData("A cobrança por competência exige um contrato recorrente.");
        var through = await PestRecurringContracts.EndDateAsync(db, company, branch, order.Id, ct);
        if (through is DateOnly lastDay && period > lastDay)
            throw new InvalidData("A competência está após a vigência da recorrência.");
        var existing = Scope(db.PestReceivableOrigins, company, branch);
        if (await existing.AnyAsync(row => row.OrderId == order.Id && row.Period == period, ct))
            throw new ConcurrentEdit("Já existe cobrança para o contrato nesta competência.");
        if (order.Amount > 0 && await StageAsync(db, order, OrderStage, ct) is not null
            && await StageAsync(db, order, "certificados", ct) is { } initial && Month(ClimateAgenda.LocalDay(initial.Created)) == period)
            throw new InvalidData("A cobrança da primeira visita vem da etapa de cobrança da ordem.");
        var start = ClimateAgenda.At(period, TimeOnly.MinValue);
        var next = period.AddMonths(1);
        var end = ClimateAgenda.At(through.HasValue && through.Value < next ? through.Value.AddDays(1) : next, TimeOnly.MinValue);
        var visit = await Scope(db.PestVisits.AsNoTracking(), company, branch).Where(row => row.OrderId == order.Id && row.ClientUnitId == input.ClientUnitId
            && row.Kind == PestVisits.Recurring && row.Completed != null && row.Cancelled == null && row.Starts >= start && row.Starts < end
            && (!input.Visit.HasValue || row.Id == input.Visit))
            .OrderBy(row => row.Starts).ThenBy(row => row.Id).FirstOrDefaultAsync(ct)
            ?? throw new InvalidData("Registre uma visita recorrente realizada nessa competência antes de cobrar o contrato.");
        var served = ClimateAgenda.LocalDay(visit.Starts);
        if (input.IssuedOn < served) throw new InvalidData("A emissão deve ser igual ou posterior à data da visita vinculada.");
        return new() { CompanyId = company, BranchId = branch, ReceivableId = receivable, OrderId = order.Id, VisitId = visit.Id,
            Period = period, OperationId = operation, ServedOn = served, Contract = fields.GetValueOrDefault("contrato") ?? "" };
    }
}
