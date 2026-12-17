using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterSupplyBillingInput(int Version, DateOnly From, bool Automatic);
public sealed record WaterSupplyBillingRow(Guid Id, string Number, DateOnly Period, DateOnly IssuedOn, decimal Amount,
    decimal Balance, bool Cancelled, bool Automatic);
public sealed record WaterSupplyBillingPage(DateOnly? From, DateOnly? Next, bool CanConfigure, bool CanIssue, string Automation,
    IReadOnlyList<WaterSupplyBillingRow> Items, bool More);

public sealed class WaterSupplyBilling(TonniDb db, Access access, AccessService audit, WaterInventory inventory)
{
    public const string Kind = "agua.faturar_contrato";
    private IQueryable<WaterSupplyCharge> Charges => inventory.Local(db.WaterSupplyCharges);
    private IQueryable<WaterSupplyContract> Contracts => inventory.Local(db.WaterSupplyContracts);

    public async Task<WaterSupplyBillingPage> GetAsync(Guid id, int page, CancellationToken ct)
    {
        Require();
        var contract = await FindAsync(id, ct, tracking: false);
        var next = Next(contract, await LastPeriodAsync(db, contract, ct));
        var result = await (from charge in Charges.AsNoTracking()
                            join title in inventory.Local(db.WorkshopReceivables).AsNoTracking() on charge.ReceivableId equals title.Id
                            where charge.ContractId == id
                            orderby charge.Period descending
                            select new { charge, title }).Skip(WaterVessels.Offset(page)).Take(WaterInventory.PageSize + 1).ToListAsync(ct);
        var state = "Desativada";
        if (contract.BillingOwnerId.HasValue)
        {
            var job = await inventory.Local(db.Jobs).AsNoTracking().Where(row => row.Id == contract.BillingJobId)
                .Select(row => new { row.Failed, row.Attempts }).SingleOrDefaultAsync(ct);
            state = next is null ? "Concluída" : job?.Failed is not null ? "Falha. Revise as permissões e o cadastro do cliente antes de reativar."
                : job?.Attempts > 0 ? "Aguardando nova tentativa" : "Programada";
        }
        var rows = result.Take(WaterInventory.PageSize).Select(row => new WaterSupplyBillingRow(row.title.Id,
            RecordCode.Format(row.title.SequenceNumber, WorkshopReceivables.Prefix), row.charge.Period, row.title.IssuedOn, row.title.Amount,
            row.title.CancelledAt.HasValue ? 0 : row.title.Amount - row.title.Received, row.title.CancelledAt.HasValue, row.charge.Automatic)).ToArray();
        var canConfigure = contract.Published.HasValue && !contract.Closed.HasValue && contract.PeriodAmount > 0;
        audit.Log(id, "agua.fornecimento_cobrancas_consultar");
        await db.SaveChangesAsync(ct);
        return new(contract.BillingFrom, next, canConfigure, next.HasValue && next.Value <= WaterPricing.Today, state, rows,
            result.Count > WaterInventory.PageSize);
    }

    public async Task ConfigureAsync(Guid id, WaterSupplyBillingInput input, CancellationToken ct)
    {
        Require();
        await inventory.LockAsync(ct);
        var contract = await FindAsync(id, ct);
        if (contract.Version != input.Version) throw new ConcurrentEdit();
        if (!contract.Published.HasValue || contract.Closed.HasValue || contract.PeriodAmount <= 0)
            throw new InvalidData("Ative um contrato com valor por período maior que zero antes de configurar a cobrança.");
        if (!EligibleDate(contract, input.From)) throw new InvalidData("Escolha uma data do calendário de faturamento dentro da vigência do contrato.");
        var last = await LastPeriodAsync(db, contract, ct);
        if (last.HasValue && contract.BillingFrom != input.From)
            throw new InvalidData("A primeira competência fica preservada depois que uma cobrança é gerada.");
        if (input.Automatic)
        {
            if (last.HasValue && Next(contract, last) is null) throw new InvalidData("Todas as competências do contrato já foram geradas.");
            await WorkshopReceivables.ClientNameAsync(db, contract.CompanyId, contract.BranchId, contract.ClientUnitId, allowInactive: false, ct);
        }
        contract.BillingFrom = input.From;
        contract.BillingOwnerId = input.Automatic ? access.User.Id : null;
        Schedule(contract, Next(contract, last));
        contract.Version++;
        audit.Log(id, input.Automatic ? "agua.fornecimento_automatizar" : "agua.fornecimento_cobranca_manual", detail: input.From.ToString("yyyy-MM-dd"));
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> IssueAsync(Guid id, DateOnly period, CancellationToken ct)
    {
        Require();
        await inventory.LockAsync(ct);
        var contract = await FindAsync(id, ct);
        var existing = await Charges.Where(row => row.ContractId == id && row.Period == period)
            .Select(row => (Guid?)row.ReceivableId).SingleOrDefaultAsync(ct);
        if (existing.HasValue) return existing.Value;
        if (period > WaterPricing.Today || Next(contract, await LastPeriodAsync(db, contract, ct)) != period)
            throw new InvalidData("Selecione a primeira competência pendente com vencimento até hoje.");
        return await AddAsync(contract, period, automatic: false, ct);
    }

    public async Task<Guid?> ProcessAsync(QueuedJob job, CancellationToken ct)
    {
        if (db.ProductSlug != "agua-e-gas" || job.Kind != Kind) throw new AccessDenied();
        var input = JsonSerializer.Deserialize<BillingTask>(job.Payload) ?? throw new InvalidData("Cobrança sem competência.");
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        var contract = await db.WaterSupplyContracts.IgnoreQueryFilters().SingleOrDefaultAsync(row => row.Id == input.Contract
            && row.CompanyId == job.CompanyId && row.BranchId == job.BranchId && row.BillingJobId == job.Id, ct);
        if (contract?.BillingOwnerId is not Guid owner) return null;
        await audit.ResolveBranchAutomationAsync(owner, job.CompanyId, job.BranchId, ct, requireFinance: true);
        if (input.Period > WaterPricing.Today || Next(contract, await LastPeriodAsync(db, contract, ct)) != input.Period) return null;
        return await AddAsync(contract, input.Period, automatic: true, ct);
    }

    internal static Task<DateOnly?> LastPeriodAsync(TonniDb db, WaterSupplyContract contract, CancellationToken ct) =>
        db.WaterSupplyCharges.Where(row => row.CompanyId == contract.CompanyId && row.BranchId == contract.BranchId && row.ContractId == contract.Id)
            .MaxAsync(row => (DateOnly?)row.Period, ct);

    internal static DateOnly? Next(WaterSupplyContract row, DateOnly? last)
    {
        if (!row.Published.HasValue || row.Closed.HasValue || row.PeriodAmount <= 0 || row.BillingFrom is not DateOnly start || last >= row.EndsOn)
            return null;
        var next = last is DateOnly date ? WaterSupplyContracts.NextBilling(row.FirstBilling, row.BillingPeriod, date.AddDays(1)) : start;
        return next <= row.EndsOn ? next : null;
    }

    private static bool EligibleDate(WaterSupplyContract row, DateOnly date) => date >= row.FirstBilling && date <= row.EndsOn
        && WaterSupplyContracts.NextBilling(row.FirstBilling, row.BillingPeriod, date) == date;

    private async Task<Guid> AddAsync(WaterSupplyContract contract, DateOnly period, bool automatic, CancellationToken ct)
    {
        var receivable = await WorkshopReceivables.AddWaterSupplyChargeAsync(db, contract, period, ct);
        db.WaterSupplyCharges.Add(new WaterSupplyCharge { CompanyId = contract.CompanyId, BranchId = contract.BranchId,
            ContractId = contract.Id, Period = period, ReceivableId = receivable, Automatic = automatic });
        Schedule(contract, Next(contract, period));
        audit.Log(receivable, automatic ? "agua.fornecimento_cobranca_automatica" : "agua.fornecimento_cobranca_gerada",
            detail: $"{WaterSupplyContracts.Code(contract)} · {period:dd/MM/yyyy}");
        await db.SaveChangesAsync(ct);
        return receivable;
    }

    private static DateTimeOffset Available(DateOnly period) => period <= WaterPricing.Today ? DateTimeOffset.UtcNow
        : ClimateAgenda.At(period, TimeOnly.MinValue);

    private void Schedule(WaterSupplyContract contract, DateOnly? period)
    {
        contract.BillingJobId = null;
        if (!contract.BillingOwnerId.HasValue || !period.HasValue) return;
        var job = new QueuedJob { CompanyId = contract.CompanyId, BranchId = contract.BranchId, Kind = Kind,
            Available = Available(period.Value), Payload = JsonSerializer.Serialize(new BillingTask(contract.Id, period.Value)) };
        db.Jobs.Add(job);
        contract.BillingJobId = job.Id;
    }

    private void Require()
    {
        inventory.Require(manage: true);
        access.Require(Permission.Finance);
    }

    private async Task<WaterSupplyContract> FindAsync(Guid id, CancellationToken ct, bool tracking = true) =>
        await (tracking ? Contracts : Contracts.AsNoTracking()).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private sealed record BillingTask(Guid Contract, DateOnly Period);
}
