using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateCashAccountInput(Guid Operation, int Version, string? Name, string? Kind, DateOnly? OpeningOn, decimal OpeningBalance);
public sealed record ClimateCashAccountRow(Guid Id, string Name, string Kind, DateOnly? OpeningOn, decimal OpeningBalance,
    bool Active, int Version, decimal Balance, bool HasMovements);
public sealed record ClimateCashAccountDirectory(IReadOnlyList<ClimateCashAccountRow> Rows);
public sealed record ClimateCashAccountFilter(DateOnly? From, DateOnly? To, int Page = 1);
public sealed record ClimateCashAccountMovement(Guid Id, string Number, Guid BillId, string BillNumber, string Description, string Kind,
    DateOnly Date, DateTimeOffset Created, decimal Amount, string Method, string Actor, Guid? ReversesId);
public sealed record ClimateCashAccountStatement(ClimateCashAccountRow Account, ClimateCashAccountFilter Filter, decimal Previous,
    decimal OpeningInPeriod, decimal Incoming, decimal Outgoing, IReadOnlyList<ClimateCashAccountMovement> Rows, bool More)
{
    public decimal Closing => Previous + OpeningInPeriod + Incoming - Outgoing;
}

public sealed class ClimateCashAccounts(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/financeiro/contas";
    public const string Title = "Contas e caixa";
    public const string Unassigned = "Baixas sem conta informada";
    public static IReadOnlyList<string> Kinds { get; } = ["Caixa físico", "Bancária", "Outra"];
    private const int PageSize = 25;
    private const int ExportLimit = 10000;
    private readonly Guid company = access.CompanyId;
    private readonly Guid branch = access.BranchId;
    private IQueryable<ClimateCashAccount> Local => InBranch(db, company, branch);

    public bool MayManage => ClimatePermissions.CanManageFinance(access.Unit);

    public void Require(bool manage = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manage && !MayManage) throw new AccessDenied();
    }

    public async Task<ClimateCashAccountDirectory> ListAsync(CancellationToken ct)
    {
        Require();
        var today = ClimateBilling.Today;
        var accounts = await Local.AsNoTracking().OrderByDescending(row => row.Active).ThenBy(row => row.Name).ThenBy(row => row.Id).ToArrayAsync(ct);
        var totals = await Movements().Where(row => row.Date <= today).GroupBy(row => row.AccountId).Select(rows => new
        {
            Account = rows.Key, Balance = rows.Sum(row => row.Amount)
        }).ToArrayAsync(ct);
        var balances = totals.ToDictionary(row => row.Account.GetValueOrDefault(), row => row.Balance);
        var rows = accounts.Select(row => View(row, balances.GetValueOrDefault(row.Id), balances.ContainsKey(row.Id), today)).ToList();
        if (balances.TryGetValue(Guid.Empty, out var unassigned))
            rows.Add(View(null, unassigned, true, today));
        await LogAsync(Guid.Empty, "clima.caixa_contas_consultar", ct);
        return new(rows);
    }

    public async Task<ClimateCashAccountStatement> StatementAsync(Guid id, ClimateCashAccountFilter filter, bool export, CancellationToken ct)
    {
        Require();
        var today = ClimateBilling.Today;
        var from = filter.From ?? new DateOnly(1000, 1, 1);
        var to = filter.To ?? today;
        if (from.Year < 1000 || to < from || to > today) throw new InvalidData("Confira o período do extrato. A data final deve ser até hoje.");

        var record = id == Guid.Empty ? null : await Local.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var account = id == Guid.Empty ? (Guid?)null : id;
        var movements = Movements().Where(row => row.AccountId == account);
        var summary = await movements.GroupBy(_ => 1).Select(rows => new
        {
            Current = rows.Sum(row => row.Date <= today ? row.Amount : 0m),
            Previous = rows.Sum(row => row.Date < from ? row.Amount : 0m),
            Incoming = rows.Sum(row => row.Date >= from && row.Date <= to && row.Amount > 0m ? row.Amount : 0m),
            Outgoing = rows.Sum(row => row.Date >= from && row.Date <= to && row.Amount < 0m ? -row.Amount : 0m)
        }).SingleOrDefaultAsync(ct);
        if (record is null && summary is null) throw new MissingRecord();
        var previous = summary?.Previous ?? 0m;
        var opening = 0m;
        if (record?.OpeningOn is DateOnly day)
        {
            if (day < from) previous += record.OpeningBalance;
            else if (day <= to) opening = record.OpeningBalance;
        }
        var page = Math.Clamp(filter.Page, 1, 10000);
        var limit = export ? ExportLimit : PageSize;
        var entries = await movements.Where(row => row.Date >= from && row.Date <= to)
            .OrderByDescending(row => row.Date).ThenByDescending(row => row.Created).ThenByDescending(row => row.Number)
            .Skip(export ? 0 : (page - 1) * PageSize).Take(limit + 1).ToArrayAsync(ct);
        if (export && entries.Length > limit) throw new InvalidData("Reduza o período para exportar até 10.000 movimentos de uma vez.");
        var rows = entries.Take(limit).Select(row => new ClimateCashAccountMovement(row.Id,
            RecordCode.Format(row.Number, ClimateBilling.MovementPrefix), row.BillId, RecordCode.Format(row.BillNumber, ClimateBilling.Prefix),
            row.Description, row.Kind, row.Date, row.Created, row.Amount, row.Method, row.Actor, row.ReversesId)).ToArray();
        await LogAsync(id, export ? "clima.caixa_extrato_exportar" : "clima.caixa_extrato_consultar", ct);
        return new(View(record, summary?.Current ?? 0m, summary is not null, today), filter with { Page = page },
            previous, opening, summary?.Incoming ?? 0m, summary?.Outgoing ?? 0m, rows, entries.Length > limit);
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateCashAccountInput input, CancellationToken ct)
    {
        Require(true);
        var name = CompanyService.Text(input.Name, "Nome", 100);
        if (!Kinds.Contains(input.Kind ?? "") || string.Equals(name, Unassigned, StringComparison.OrdinalIgnoreCase))
            throw new InvalidData("Informe um nome próprio e selecione o tipo de conta.");
        if (input.OpeningBalance != decimal.Round(input.OpeningBalance, 2) || Math.Abs(input.OpeningBalance) > 999_999_999_999.99m)
            throw new InvalidData("Informe um saldo inicial em reais com até duas casas decimais.");
        if (input.OpeningOn is DateOnly day && (day.Year < 1000 || day > ClimateBilling.Today) || input.OpeningOn is null && input.OpeningBalance != 0)
            throw new InvalidData("Informe a data do saldo inicial, até hoje.");
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique a conta ou o envio do cadastro.");

        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id is null && row is not null)
        {
            if (row.Name == name && row.Kind == input.Kind && row.OpeningOn == input.OpeningOn && row.OpeningBalance == input.OpeningBalance)
                return row.Id;
            throw new ConcurrentEdit("Este envio já foi usado por outra conta.");
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null && row.Version != input.Version) throw new ConcurrentEdit();
        if (await Local.AnyAsync(item => item.Id != key && item.Name == name, ct)) throw new InvalidData("Já existe uma conta com esse nome na filial.");
        if (row is null)
        {
            row = new() { Id = key, CompanyId = company, BranchId = branch };
            db.ClimateCashAccounts.Add(row);
        }
        else
        {
            if ((row.OpeningOn != input.OpeningOn || row.OpeningBalance != input.OpeningBalance)
                && await db.ClimateSettlements.AnyAsync(item => item.CompanyId == company && item.BranchId == branch && item.CashAccountId == key, ct))
                throw new InvalidData("O saldo inicial fica fixo após a primeira movimentação da conta.");
            row.Version++;
        }
        row.Name = name;
        row.Kind = input.Kind!;
        row.OpeningOn = input.OpeningOn;
        row.OpeningBalance = input.OpeningBalance;
        await LogAsync(key, id.HasValue ? "clima.caixa_conta_editar" : "clima.caixa_conta_criar", ct);
        return key;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        await LogAsync(id, active ? "clima.caixa_conta_restaurar" : "clima.caixa_conta_arquivar", ct);
    }

    internal static Task<ClimateChoice[]> OptionsAsync(TonniDb db, Guid company, Guid branch, CancellationToken ct) =>
        InBranch(db, company, branch).AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new ClimateChoice(row.Id, row.Name)).ToArrayAsync(ct);

    internal static async Task ValidateAccountAsync(TonniDb db, Guid company, Guid branch, Guid id, DateOnly date, CancellationToken ct)
    {
        var account = await InBranch(db, company, branch).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.Active, ct)
            ?? throw new InvalidData("Selecione uma conta ativa desta filial.");
        if (account.OpeningOn is DateOnly opened && date < opened)
            throw new InvalidData("A baixa deve ocorrer na data do saldo inicial da conta ou depois.");
    }

    private static IQueryable<ClimateCashAccount> InBranch(TonniDb db, Guid company, Guid branch) =>
        db.ClimateCashAccounts.Where(row => row.CompanyId == company && row.BranchId == branch);

    private IQueryable<Movement> Movements() =>
        from payment in db.ClimateSettlements.AsNoTracking()
        join bill in db.ClimateBills.AsNoTracking() on new { payment.CompanyId, payment.BranchId, Id = payment.BillId }
            equals new { bill.CompanyId, bill.BranchId, bill.Id }
        where payment.CompanyId == company && payment.BranchId == branch
        select new Movement
        {
            AccountId = payment.CashAccountId, Id = payment.Id, BillId = bill.Id, Number = payment.SequenceNumber,
            BillNumber = bill.SequenceNumber, Kind = bill.Kind, Description = bill.Description, Date = payment.PaidOn,
            Created = payment.Created, Amount = bill.Kind == ClimateBilling.Expense ? -payment.Amount : payment.Amount,
            Method = payment.Method, Actor = payment.Actor, ReversesId = payment.ReversesId
        };

    private static ClimateCashAccountRow View(ClimateCashAccount? row, decimal balance, bool hasMovements, DateOnly today) =>
        row is null ? new(Guid.Empty, Unassigned, "Histórico sem vínculo", null, 0, true, 0, balance, hasMovements)
            : new(row.Id, row.Name, row.Kind, row.OpeningOn, row.OpeningBalance, row.Active, row.Version,
                balance + (row.OpeningOn is DateOnly day && day <= today ? row.OpeningBalance : 0m), hasMovements);

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct)) throw new MissingRecord();
    }

    private async Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }

    private sealed class Movement
    {
        public Guid? AccountId { get; init; }
        public Guid Id { get; init; }
        public Guid BillId { get; init; }
        public ushort Number { get; init; }
        public ushort BillNumber { get; init; }
        public string Kind { get; init; } = "";
        public string Description { get; init; } = "";
        public DateOnly Date { get; init; }
        public DateTimeOffset Created { get; init; }
        public decimal Amount { get; init; }
        public string Method { get; init; } = "";
        public string Actor { get; init; } = "";
        public Guid? ReversesId { get; init; }
    }
}
