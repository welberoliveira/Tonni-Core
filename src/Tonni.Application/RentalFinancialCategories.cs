using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalFinancialCategoryInput(string? Name, string? Kind, string? Description, int Version = 0, Guid Operation = default, string? DreLine = null);
public sealed record RentalFinancialCategoryRow(Guid Id, string Name, string Kind, string Description, bool Active, int Version, int Entries, string? DreLine);
public sealed record RentalFinancialCategoryPage(IReadOnlyList<RentalFinancialCategoryRow> Rows, bool HasNext);
public sealed record RentalFinancialChoice(string Value, string Name, string? Kind = null, bool Active = true)
{
    public string Label => Active ? Name : Name + " (arquivada)";
}

public sealed class RentalFinancialCategories(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/ajustes/categorias-financeiras";
    public const string Title = "Categorias financeiras";
    public const string Income = "Receita";
    public const string Expense = "Despesa";
    public static IReadOnlyList<string> Kinds { get; } = [Income, Expense];

    private IQueryable<RentalFinancialCategory> Local => Within(db, access.CompanyId, access.BranchId);
    private IQueryable<WorkshopCashEntry> Entries => db.WorkshopCashEntries.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public void Require(bool manage = true)
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manage) access.RequireAdmin();
    }

    public async Task<RentalFinancialCategoryPage> ListAsync(string? search, bool archived, int page, int size, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 80, false);
        var query = Local.Where(row => row.Active != archived);
        if (term.Length > 0) query = query.Where(row => row.Name.Contains(term) || row.Description.Contains(term));
        size = Math.Clamp(size, 1, 100);
        var rows = await Project(query.OrderBy(row => row.Kind).ThenBy(row => row.Name).ThenBy(row => row.Id)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * size).Take(size + 1)).ToArrayAsync(ct);
        audit.Log(Guid.Empty, "locacao.categoria_financeira_listar");
        await db.SaveChangesAsync(ct);
        return rows.Length > size ? new(rows[..size], true) : new(rows, false);
    }

    public async Task<RentalFinancialCategoryRow> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Project(Local.Where(row => row.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(id, "locacao.categoria_financeira_consultar");
        await db.SaveChangesAsync(ct);
        return row;
    }

    public Task<RentalFinancialChoice[]> FiltersAsync(CancellationToken ct)
    {
        Require(manage: false);
        return ChoicesAsync(WorkshopCash.RentalCategories.Select(name => new RentalFinancialChoice(name, name)), null, includeArchived: true, ct);
    }

    public Task<RentalFinancialChoice[]> EntryChoicesAsync(Guid? current, CancellationToken ct)
    {
        Require();
        var standard = WorkshopCash.RentalEntryCategories.Select(name => new RentalFinancialChoice(name, name,
            name == WorkshopCash.RentalIncome ? Income : Expense));
        return ChoicesAsync(standard, current, includeArchived: false, ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, RentalFinancialCategoryInput input, CancellationToken ct)
    {
        Require();
        var name = CompanyService.Text(input.Name, "Nome da categoria", 80);
        var description = CompanyService.Text(input.Description, "Descrição", 300, false);
        if (!Kinds.Contains(input.Kind ?? "")) throw new InvalidData("Selecione Receita ou Despesa.");
        var comparer = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
        if (WorkshopCash.ReservedRentalCategoryNames.Any(value => comparer.Compare(value, name, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0)
            || Guid.TryParse(name, out _)) throw new InvalidData("Escolha um nome diferente das categorias do sistema.");
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(ct);
        var key = id ?? (input.Operation == Guid.Empty ? Guid.NewGuid() : input.Operation);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == key, ct);
        var dreLine = RentalDreLines.Normalize(input.DreLine ?? (row?.Kind == input.Kind && id.HasValue ? row?.DreLine : null), input.Kind == Income);
        if (!id.HasValue && row is not null)
        {
            if (row.Name == name && row.Kind == input.Kind && row.Description == description && row.DreLine == dreLine) return row.Id;
            throw new ConcurrentEdit("Esta operação já foi usada para outra categoria.");
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null && row.Version != input.Version) throw new ConcurrentEdit();
        if (await Local.AnyAsync(item => item.Id != key && item.Name == name, ct))
            throw new InvalidData("Já existe uma categoria financeira com esse nome na filial. Consulte também as arquivadas.");
        if (row is null)
        {
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.RentalFinancialCategories.Add(row);
        }
        else
        {
            if (row.Kind != input.Kind && await Entries.AnyAsync(entry => entry.FinancialCategoryId == key, ct))
                throw new InvalidData("Mantenha o tipo da categoria que já possui lançamentos.");
            row.Version++;
        }
        row.Name = name;
        row.Kind = input.Kind!;
        row.Description = description;
        var previousLine = row.DreLine;
        row.DreLine = dreLine;
        audit.Log(key, id.HasValue ? "locacao.categoria_financeira_editar" : "locacao.categoria_financeira_criar",
            detail: previousLine == dreLine ? null : $"{RentalDreLines.Label(previousLine)} → {RentalDreLines.Label(dreLine)}");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return key;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        Require();
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active != active)
        {
            row.Active = active;
            row.Version++;
            audit.Log(id, active ? "locacao.categoria_financeira_restaurar" : "locacao.categoria_financeira_arquivar");
            await db.SaveChangesAsync(ct);
        }
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    internal static IQueryable<RentalFinancialCategory> Within(TonniDb db, Guid company, Guid branch) =>
        db.RentalFinancialCategories.Where(row => row.CompanyId == company && row.BranchId == branch);

    private async Task<RentalFinancialChoice[]> ChoicesAsync(IEnumerable<RentalFinancialChoice> standard, Guid? current, bool includeArchived, CancellationToken ct)
    {
        var rows = await Local.Where(row => row.Active || includeArchived || row.Id == current).OrderBy(row => row.Kind).ThenBy(row => row.Name)
            .Select(row => new { row.Id, row.Name, row.Kind, row.Active }).ToArrayAsync(ct);
        return [.. standard, .. rows.Select(row => new RentalFinancialChoice(row.Id.ToString("D"), row.Name, row.Kind, row.Active))];
    }

    private IQueryable<RentalFinancialCategoryRow> Project(IQueryable<RentalFinancialCategory> rows) => rows.AsNoTracking()
        .Select(row => new RentalFinancialCategoryRow(row.Id, row.Name, row.Kind, row.Description, row.Active, row.Version,
            db.WorkshopCashEntries.Count(entry => entry.CompanyId == row.CompanyId && entry.BranchId == row.BranchId && entry.FinancialCategoryId == row.Id),
            row.DreLine));

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }
}
