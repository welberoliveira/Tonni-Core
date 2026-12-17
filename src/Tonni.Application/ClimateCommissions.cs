using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateCommissionRuleInput(Guid Operation, Guid Technician, string Mode, decimal Rate, bool Active, int Version = 0);
public sealed record ClimateCommissionRuleView
{
    public Guid Id { get; init; }
    public Guid Technician { get; init; }
    public string Name { get; init; } = "";
    public string Mode { get; init; } = "";
    public decimal Rate { get; init; }
    public bool Active { get; init; }
    public int Version { get; init; }
}
public sealed record ClimateCommissionCandidate(Guid Order, string Number, DateOnly Day, string Technician, string Mode, decimal Rate, decimal Basis, decimal Amount);
public sealed record ClimateCommissionBatch(IReadOnlyList<ClimateCommissionCandidate> Orders, string Confirmation);
public sealed record ClimateCommissionPayment(Guid? SourceBill, Guid? Expense, string Status, bool CanRelease, bool SourceCleared);
public sealed record ClimateCommissionRow(Guid Id, string Code, Guid Order, string OrderNumber, DateOnly Day, string Technician,
    string Client, string Mode, decimal Rate, decimal Basis, decimal Amount, string Status);

public sealed partial class ClimateCosts
{
    public const string CommissionPercent = "Percentual sobre serviço";
    public const string CommissionFixed = "Valor fixo por OS";
    public static IReadOnlyList<string> CommissionModes { get; } = [CommissionPercent, CommissionFixed];
    private const int CommissionBatchLimit = 200;

    public async Task<IReadOnlyList<ClimateChoice>> CommissionTechniciansAsync(CancellationToken ct, bool withoutRule = false)
    {
        Require(true);
        var rules = Local(db.ClimateCommissionRules);
        var people = await (from member in Local(db.Memberships).AsNoTracking()
                            join person in db.Accounts.AsNoTracking() on member.AccountId equals person.Id
                            where member.Active && person.Active && (!withoutRule || !rules.Any(rule => rule.TechnicianId == person.Id))
                            orderby person.Name
                            select new { person.Id, person.Name, member.Permissions }).ToArrayAsync(ct);
        return people.Where(row => row.Permissions.Contains(Permission.Operations)).Select(row => new ClimateChoice(row.Id, row.Name)).ToArray();
    }

    private IQueryable<ClimateCommissionRuleView> CommissionRules() =>
        from rule in Local(db.ClimateCommissionRules).AsNoTracking()
        join person in db.Accounts.IgnoreQueryFilters().AsNoTracking() on rule.TechnicianId equals person.Id
        select new ClimateCommissionRuleView { Id = rule.Id, Technician = rule.TechnicianId, Name = person.Name, Mode = rule.Mode,
            Rate = rule.Rate, Active = rule.Active, Version = rule.Version };

    public async Task<IReadOnlyList<ClimateCommissionRuleView>> CommissionRulesAsync(int page, CancellationToken ct)
    {
        Require(true);
        return await CommissionRules().OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
    }

    public async Task<ClimateCommissionRuleView> CommissionRuleAsync(Guid id, CancellationToken ct)
    {
        Require(true);
        return await CommissionRules().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<Guid> SaveCommissionRuleAsync(Guid? id, ClimateCommissionRuleInput input, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var key = id ?? input.Operation;
        if (key == Guid.Empty || input.Technician == Guid.Empty || !CommissionModes.Contains(input.Mode) || input.Rate <= 0
            || input.Rate > (input.Mode == CommissionPercent ? 100 : MaxAmount) || input.Rate != decimal.Round(input.Rate, 2))
            throw new InvalidData("Informe um técnico e um valor positivo. O percentual deve ser de até 100%.");
        var rows = Local(db.ClimateCommissionRules);
        var row = await rows.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        if (!id.HasValue && row is not null)
        {
            if (row.TechnicianId == input.Technician && row.Mode == input.Mode && row.Rate == input.Rate && row.Active == input.Active) return key;
            throw new ConcurrentEdit();
        }
        if (row is not null && row.Version != input.Version) throw new ConcurrentEdit();
        if (row is not null && row.TechnicianId != input.Technician)
            throw new InvalidData("Cadastre outra regra para um técnico diferente.");
        if ((row is null || input.Active) && !(await CommissionTechniciansAsync(ct)).Any(item => item.Id == input.Technician))
            throw new InvalidData("Selecione um técnico ativo com acesso à operação desta filial.");
        if (row is null)
        {
            if (await rows.AnyAsync(item => item.TechnicianId == input.Technician, ct))
                throw new ConcurrentEdit("Já existe regra para esse técnico nesta filial.");
            row = new() { Id = key, TechnicianId = input.Technician, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.ClimateCommissionRules.Add(row);
        }
        else row.Version++;
        row.Mode = input.Mode;
        row.Rate = input.Rate;
        row.Active = input.Active;
        audit.Log(key, id.HasValue ? "clima.comissao_regra_editar" : "clima.comissao_regra_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    internal async Task AccrueCommissionAsync(WorkOrder order, WorkEvent closing, Guid? charge, CancellationToken ct)
    {
        if (order.AssignedId is not Guid technician || order.Closed is null) return;
        var rule = await CommissionRules().SingleOrDefaultAsync(row => row.Technician == technician && row.Active, ct);
        if (rule is null || await Local(db.ClimateCostEntries).AnyAsync(row => row.OrderId == order.Id && row.Category == Commission, ct)) return;
        if (closing.Stage != "ordens" && !await Local(db.WorkEvents).AnyAsync(row => row.OrderId == order.Id && row.Stage == "ordens" && !row.Held, ct)) return;
        var shares = rule.Mode == CommissionPercent ? await ClimateCommercial.ServiceSharesAsync(db, order.CompanyId, order.BranchId, [order.Id], ct) : [];
        var candidate = Candidate(order, rule, charge ?? await OrderChargeAsync(order.Id, ct), shares.GetValueOrDefault(order.Id, 1m));
        if (candidate.View.Amount > 0) AddCommission(candidate, closing.ActorId, "clima.comissao_apurar");
    }

    public async Task<ClimateCommissionBatch> PreviewCommissionsAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        Require(true);
        var rows = await RetroactiveAsync(from, to, ct);
        return new(rows.Select(row => row.View).ToArray(), Confirmation(rows));
    }

    public async Task<int> GenerateCommissionsAsync(DateOnly from, DateOnly to, string? confirmation, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var rows = await RetroactiveAsync(from, to, ct);
        if (rows.Length == 0) return 0;
        if (Confirmation(rows) != confirmation) throw new ConcurrentEdit("As ordens ou as regras mudaram. Gere uma nova prévia.");
        foreach (var row in rows) AddCommission(row, access.User.Id, "clima.comissao_retroativa");
        await db.SaveChangesAsync(ct);
        return rows.Length;
    }

    private sealed record CandidateRow(ClimateCommissionCandidate View, Guid Rule, int RuleVersion, Guid? Charge);
    private static string Confirmation(CandidateRow[] rows) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(rows)));

    private async Task<CandidateRow[]> RetroactiveAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (from.Year < 2000 || to > Today || to < from || to.DayNumber - from.DayNumber > 365)
            throw new InvalidData("Selecione até 366 dias, terminando até a data de hoje.");
        var start = ClimateAgenda.At(from, TimeOnly.MinValue);
        var end = ClimateAgenda.At(to.AddDays(1), TimeOnly.MinValue);
        var rules = Local(db.ClimateCommissionRules).AsNoTracking().Where(row => row.Active);
        var costs = Local(db.ClimateCostEntries).Where(row => row.Category == Commission);
        var visits = Local(db.WorkEvents).Where(row => row.Stage == "ordens" && !row.Held);
        var rows = await (from order in Local(db.Orders).AsNoTracking()
                          join rule in rules on order.AssignedId equals (Guid?)rule.TechnicianId
                          join technician in db.Accounts.IgnoreQueryFilters().AsNoTracking() on rule.TechnicianId equals technician.Id
                          where !order.Archived && order.Closed >= start && order.Closed < end && (rule.Mode == CommissionFixed || order.Amount > 0)
                              && !costs.Any(row => row.OrderId == order.Id) && visits.Any(row => row.OrderId == order.Id)
                          orderby order.Closed, order.Id
                          select new { Order = order, Rule = rule, Technician = technician.Name }).Take(CommissionBatchLimit + 1).ToArrayAsync(ct);
        if (rows.Length > CommissionBatchLimit) throw new InvalidData("Reduza o período para gerar até 200 comissões de uma vez.");
        var orders = rows.Select(row => row.Order.Id).ToArray();
        var charges = await Local(db.ClimateBills).AsNoTracking().Where(row => row.OrderId.HasValue && orders.Contains(row.OrderId.Value) && row.EventId != null)
            .OrderByDescending(row => row.SequenceNumber).Select(row => new { Order = row.OrderId!.Value, row.Id }).ToArrayAsync(ct);
        var linked = charges.GroupBy(row => row.Order).ToDictionary(group => group.Key, group => (Guid?)group.First().Id);
        var shares = await ClimateCommercial.ServiceSharesAsync(db, access.CompanyId, access.BranchId,
            rows.Where(row => row.Rule.Mode == CommissionPercent).Select(row => row.Order.Id).ToArray(), ct);
        return rows.Select(row => Candidate(row.Order, new() { Id = row.Rule.Id, Technician = row.Rule.TechnicianId, Name = row.Technician,
            Mode = row.Rule.Mode, Rate = row.Rule.Rate, Active = row.Rule.Active, Version = row.Rule.Version },
            linked.GetValueOrDefault(row.Order.Id), shares.GetValueOrDefault(row.Order.Id, 1m))).Where(row => row.View.Amount > 0).ToArray();
    }

    private static CandidateRow Candidate(WorkOrder order, ClimateCommissionRuleView rule, Guid? charge, decimal serviceShare)
    {
        var basis = decimal.Round(order.Amount * serviceShare, 2, MidpointRounding.AwayFromZero);
        var amount = rule.Mode == CommissionFixed ? rule.Rate : decimal.Round(basis * rule.Rate / 100, 2, MidpointRounding.AwayFromZero);
        return new(new(order.Id, order.Number, ClimateAgenda.LocalDay(order.Closed!.Value), rule.Name, rule.Mode, rule.Rate, basis, amount),
            rule.Id, rule.Version, charge);
    }

    private void AddCommission(CandidateRow candidate, Guid actor, string action)
    {
        var view = candidate.View;
        var entry = new ClimateCostEntry
        {
            Id = Guid.NewGuid(), CompanyId = access.CompanyId, BranchId = access.BranchId, OrderId = view.Order, AuthorId = actor,
            OccurredOn = view.Day, Category = Commission, Description = $"Comissão da ordem {view.Number}", Beneficiary = view.Technician,
            Amount = view.Amount, CommissionRuleId = candidate.Rule, CommissionMode = view.Mode, CommissionRate = view.Rate,
            CommissionBasis = view.Basis, CommissionRuleVersion = candidate.RuleVersion, CommissionSourceBillId = candidate.Charge
        };
        db.ClimateCostEntries.Add(entry);
        audit.Log(entry.Id, action);
    }

    private Task<Guid?> OrderChargeAsync(Guid order, CancellationToken ct) =>
        Local(db.ClimateBills).AsNoTracking().Where(row => row.OrderId == order && row.EventId != null)
            .OrderByDescending(row => row.SequenceNumber).Select(row => (Guid?)row.Id).FirstOrDefaultAsync(ct);
}
