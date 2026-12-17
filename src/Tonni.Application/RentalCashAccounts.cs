using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalCashAccountInput(string? Name, string? Kind, int Version = 0, Guid Operation = default);
public sealed record RentalCashAccountRow(Guid Id, string Name, string Kind, bool Active, int Version, decimal Balance);

public sealed class RentalCashAccounts(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/financeiro/contas";
    public const string MainName = "Conta principal";
    public static IReadOnlyList<string> Kinds { get; } = ["Caixa físico", "Bancária", "Outra"];
    private IQueryable<RentalCashAccount> Local => InBranch(db, access.CompanyId, access.BranchId);

    public bool MayManage => access.Unit.Administrator && access.Unit.Can(Permission.Finance);

    public void Require(bool manage = false)
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manage) access.RequireAdmin();
    }

    public async Task<RentalCashAccountRow[]> ListAsync(CancellationToken ct)
    {
        Require();
        var accounts = await Local.AsNoTracking().OrderByDescending(row => row.Active).ThenBy(row => row.Name).ThenBy(row => row.Id).ToArrayAsync(ct);
        var balances = await BalancesAsync(ct);
        audit.Log(Guid.Empty, "locacao.caixa_conta_consultar");
        await db.SaveChangesAsync(ct);
        return [new(Guid.Empty, MainName, "Principal", true, 0, balances.GetValueOrDefault(Guid.Empty)),
            .. accounts.Select(row => View(row, balances.GetValueOrDefault(row.Id)))];
    }

    public async Task<RentalCashAccountRow> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var record = id == Guid.Empty ? null : await Local.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var balance = (await BalancesAsync(ct)).GetValueOrDefault(id);
        audit.Log(id, "locacao.caixa_conta_consultar");
        await db.SaveChangesAsync(ct);
        return record is null ? new(id, MainName, "Principal", true, 0, balance) : View(record, balance);
    }

    public async Task<Guid> SaveAsync(Guid? id, RentalCashAccountInput input, CancellationToken ct)
    {
        Require(true);
        var name = CompanyService.Text(input.Name, "Nome", 100);
        if (string.Equals(name, MainName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidData("Escolha um nome diferente de Conta principal.");
        if (!Kinds.Contains(input.Kind ?? "")) throw new InvalidData("Selecione um tipo de conta.");
        await LockAsync(ct);
        var key = id ?? (input.Operation == Guid.Empty ? Guid.NewGuid() : input.Operation);
        if (key == Guid.Empty) throw new InvalidData("A Conta principal recebe o histórico da filial.");
        var current = await Local.SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id is null && current is not null)
        {
            if (current.Name == name && current.Kind == input.Kind) return current.Id;
            throw new ConcurrentEdit("Identificador já usado em outra conta.");
        }
        if (id.HasValue && current is null) throw new MissingRecord();
        if (current is not null && current.Version != input.Version) throw new ConcurrentEdit();
        if (await Local.AnyAsync(row => row.Name == name && row.Id != key, ct))
            throw new InvalidData("Já existe uma conta com esse nome na filial.");
        if (current is null)
        {
            current = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.RentalCashAccounts.Add(current);
        }
        else current.Version++;
        current.Name = name;
        current.Kind = input.Kind!;
        audit.Log(key, id.HasValue ? "locacao.caixa_conta_editar" : "locacao.caixa_conta_criar");
        await db.SaveChangesAsync(ct);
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
        audit.Log(id, active ? "locacao.caixa_conta_restaurar" : "locacao.caixa_conta_arquivar");
        await db.SaveChangesAsync(ct);
    }

    public Task<RentalCashAccountChoice[]> OptionsAsync(bool includeInactive, CancellationToken ct)
    {
        Require();
        return ChoicesAsync(db, access.CompanyId, access.BranchId, includeInactive, ct);
    }

    internal static Guid? Normalize(Guid? id) => id == Guid.Empty ? null : id;

    internal static async Task<RentalCashAccountChoice[]> ChoicesAsync(TonniDb db, Guid company, Guid branch, bool includeInactive, CancellationToken ct)
    {
        var selected = await InBranch(db, company, branch).AsNoTracking().Where(row => includeInactive || row.Active)
            .OrderByDescending(row => row.Active).ThenBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new RentalCashAccountChoice(row.Id, row.Name, row.Active)).ToArrayAsync(ct);
        return [new(Guid.Empty, MainName, true), .. selected];
    }

    internal static async Task<string> NameAsync(TonniDb db, Guid company, Guid branch, Guid? id, bool requireActive, CancellationToken ct)
    {
        if (!Normalize(id).HasValue) return MainName;
        return await InBranch(db, company, branch).AsNoTracking().Where(row => row.Id == id && (!requireActive || row.Active))
            .Select(row => row.Name).SingleOrDefaultAsync(ct)
            ?? throw new InvalidData(requireActive ? "Selecione uma conta de caixa ativa da filial." : "Selecione uma conta de caixa da filial.");
    }

    internal async Task<decimal> CurrentBalanceAsync(CancellationToken ct)
    {
        Require();
        return (await BalancesAsync(ct)).Values.Sum();
    }

    private async Task<Dictionary<Guid, decimal>> BalancesAsync(CancellationToken ct)
    {
        var today = WorkshopPayables.Today;
        var company = access.CompanyId;
        var branch = access.BranchId;
        var receipts = await db.WorkshopReceiptPayments.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.ReceivedOn <= today)
            .GroupBy(row => row.CashAccountId).Select(rows => new CashBalance(rows.Key, rows.Sum(row => row.Amount))).ToArrayAsync(ct);
        var payments = await db.WorkshopPayablePayments.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.PaidOn <= today)
            .GroupBy(row => row.CashAccountId).Select(rows => new CashBalance(rows.Key, -rows.Sum(row => row.Amount))).ToArrayAsync(ct);
        var manual = await db.WorkshopCashEntries.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch
                && row.CancelledAt == null && row.Day <= today)
            .GroupBy(row => row.CashAccountId).Select(rows => new CashBalance(rows.Key, rows.Sum(row => row.Kind == WorkshopCash.EntryIn ? row.Amount : -row.Amount)))
            .ToArrayAsync(ct);
        return receipts.Concat(payments).Concat(manual).GroupBy(row => row.Account.GetValueOrDefault())
            .ToDictionary(rows => rows.Key, rows => rows.Sum(row => row.Amount));
    }

    private static IQueryable<RentalCashAccount> InBranch(TonniDb db, Guid company, Guid branch) =>
        db.RentalCashAccounts.Where(row => row.CompanyId == company && row.BranchId == branch);

    private static RentalCashAccountRow View(RentalCashAccount row, decimal balance) => new(row.Id, row.Name, row.Kind, row.Active, row.Version, balance);

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private sealed record CashBalance(Guid? Account, decimal Amount);
}

public sealed record RentalCashAccountChoice(Guid Id, string Name, bool Active)
{
    [JsonIgnore] public string Label => Active ? Name : Name + " (arquivada)";
}
