using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateFinancialCategoryInput(Guid Operation, int Version, string? Kind, string? Name);
public sealed record ClimateFinancialCategoryRow(Guid Id, string Kind, string Name, bool Active, int Version)
{
    public string Label => Active ? Name : Name + " (arquivada)";
    public string KindLabel => Kind == ClimateBilling.Income ? "Receita" : "Despesa";
}

public sealed class ClimateFinancialCategories(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/financeiro/categorias";
    public const string Title = "Categorias financeiras";
    private IQueryable<ClimateFinancialCategory> Local => InBranch(db, access.CompanyId, access.BranchId);
    public bool MayManage => ClimatePermissions.CanManageFinance(access.Unit);

    public void Require(bool manage = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manage && !MayManage) throw new AccessDenied();
    }

    public async Task<ClimateFinancialCategoryRow[]> ListAsync(string? search, bool archived, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 80, false);
        var rows = Local.Where(row => row.Active != archived);
        if (term.Length > 0) rows = rows.Where(row => row.Name.Contains(term));
        var result = await Project(rows).ToArrayAsync(ct);
        await LogAsync(Guid.Empty, "clima.categoria_financeira_listar", ct);
        return result;
    }

    public async Task<ClimateFinancialCategoryRow> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var result = await Project(Local.Where(row => row.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await LogAsync(id, "clima.categoria_financeira_consultar", ct);
        return result;
    }

    public Task<ClimateFinancialCategoryRow[]> EntryChoicesAsync(CancellationToken ct)
    {
        Require(true);
        return ChoicesAsync(db, access.CompanyId, access.BranchId, false, ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateFinancialCategoryInput input, CancellationToken ct)
    {
        Require(true);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o cadastro da categoria.");
        if (input.Kind is not (ClimateBilling.Income or ClimateBilling.Expense)) throw new InvalidData("Selecione Receita ou Despesa.");
        var name = CompanyService.Text(input.Name, "Nome da categoria", 80);
        if (CultureInfo.GetCultureInfo("pt-BR").CompareInfo.Compare(name, ClimateBilling.ClosingCategory,
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0)
            throw new InvalidData("Escolha um nome diferente da categoria usada no fechamento do mês.");

        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id is null && row is not null)
        {
            if (row.Kind == input.Kind && row.Name == name) return key;
            throw new ConcurrentEdit("Este envio já foi usado para cadastrar outra categoria.");
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null && row.Version != input.Version) throw new ConcurrentEdit();
        if (row is not null && row.Kind != input.Kind) throw new InvalidData("O tipo da categoria fica fixo após o cadastro.");
        if (await Local.AnyAsync(item => item.Id != key && item.Kind == input.Kind && item.Name == name, ct))
            throw new InvalidData("Já existe uma categoria desse tipo com esse nome na filial.");

        if (row is null)
        {
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId, Kind = input.Kind };
            db.ClimateFinancialCategories.Add(row);
        }
        else row.Version++;
        row.Name = name;
        await LogAsync(key, id.HasValue ? "clima.categoria_financeira_editar" : "clima.categoria_financeira_criar", ct);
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
        await LogAsync(id, active ? "clima.categoria_financeira_restaurar" : "clima.categoria_financeira_arquivar", ct);
    }

    internal static Task<ClimateFinancialCategoryRow[]> ChoicesAsync(TonniDb db, Guid company, Guid branch, bool includeArchived, CancellationToken ct) =>
        Project(InBranch(db, company, branch).Where(row => includeArchived || row.Active)).ToArrayAsync(ct);

    internal static async Task<(Guid? Id, string Label)> ResolveAsync(TonniDb db, Guid company, Guid branch, string kind, Guid? selected,
        Guid? previousId, string? previousKind, string? snapshot, string? legacy, CancellationToken ct)
    {
        if (selected == Guid.Empty) return (null, "");
        var sameKind = kind == previousKind;
        if (sameKind && previousId.HasValue && (!selected.HasValue || selected == previousId))
            return (previousId, snapshot ?? "");
        if (selected is Guid id)
        {
            var label = await InBranch(db, company, branch).AsNoTracking().Where(row => row.Id == id && row.Active && row.Kind == kind)
                .Select(row => row.Name).SingleOrDefaultAsync(ct)
                ?? throw new InvalidData("Selecione uma categoria ativa do tipo informado nesta filial.");
            return (id, label);
        }
        return (null, legacy ?? (sameKind && !previousId.HasValue ? snapshot ?? "" : ""));
    }

    private static IQueryable<ClimateFinancialCategory> InBranch(TonniDb db, Guid company, Guid branch) =>
        db.ClimateFinancialCategories.Where(row => row.CompanyId == company && row.BranchId == branch);

    private static IQueryable<ClimateFinancialCategoryRow> Project(IQueryable<ClimateFinancialCategory> query) =>
        query.AsNoTracking().OrderBy(row => row.Kind).ThenBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new ClimateFinancialCategoryRow(row.Id, row.Kind, row.Name, row.Active, row.Version));

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
