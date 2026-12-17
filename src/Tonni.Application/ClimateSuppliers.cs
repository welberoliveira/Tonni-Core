using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateSupplierInput(Guid Operation, int Version, string? Name, string? TaxId = null, string? Phone = null);
public readonly record struct ClimateSupplierChange(Guid Id, int Version);
public sealed record ClimateSupplierOption(Guid Id, string Name, bool Active)
{
    public string Label => Active ? Name : Name + " (arquivado)";
}
public sealed record ClimateSupplierRow(Guid Id, string Name, string? TaxId, string Phone, bool Active, int Version,
    decimal TotalPaid, decimal Pending, int Expenses);
public sealed record ClimateSupplierDirectory(IReadOnlyList<ClimateSupplierRow> Rows, string State, int Page, int Size, int Pages,
    int Total, int Active, int Inactive);

public sealed class ClimateSuppliers(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/financeiro/fornecedores";
    public const string Title = "Fornecedores";
    public const string All = "todos";
    public const string Active = "ativos";
    public const string Inactive = "inativos";
    private IQueryable<ClimateSupplier> Local => InBranch(db, access.CompanyId, access.BranchId);
    public bool MayManage => ClimatePermissions.CanManageFinance(access.Unit);

    public void Require(bool manage = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manage && !MayManage) throw new AccessDenied();
    }

    public async Task<ClimateSupplierDirectory> DirectoryAsync(string? search, string? state, int page, int size, CancellationToken ct)
    {
        Require();
        if (!ClimateAssets.ReferencePageSizes.Contains(size) || state is not (null or "" or All or Active or Inactive))
            throw new InvalidData("Confira a situação e a quantidade de fornecedores por página.");
        state = string.IsNullOrEmpty(state) ? All : state;
        var matching = Local.AsNoTracking();
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var digits = term.All(ch => char.IsAsciiDigit(ch) || ch is '.' or '-' or '(' or ')' or '/' or '+' || char.IsWhiteSpace(ch))
                ? string.Concat(term.Where(char.IsAsciiDigit)) : "";
            matching = matching.Where(row => row.Name.Contains(term) || (digits.Length > 0
                && (row.PhoneDigits.Contains(digits) || row.TaxId != null && row.TaxId.Contains(digits))));
        }
        var counts = await matching.GroupBy(_ => 1)
            .Select(rows => new { Total = rows.Count(), Active = rows.Count(row => row.Active) }).SingleOrDefaultAsync(ct);
        var total = counts?.Total ?? 0;
        var active = counts?.Active ?? 0;
        var inactive = total - active;
        var filtered = state switch { Active => active, Inactive => inactive, _ => total };
        var pages = Math.Clamp((filtered + size - 1) / size, 1, 10000);
        page = Math.Clamp(page, 1, pages);
        var selected = (state switch
        {
            Active => matching.Where(row => row.Active),
            Inactive => matching.Where(row => !row.Active),
            _ => matching
        }).OrderBy(row => row.Name).ThenBy(row => row.Id).Skip((page - 1) * size).Take(size);
        var rows = await selected.ToArrayAsync(ct);
        var totals = await TotalsAsync(rows.Select(row => row.Id).ToArray(), ct);
        await LogAsync(Guid.Empty, "clima.fornecedores_listar", ct);
        return new(rows.Select(row => View(row, totals.GetValueOrDefault(row.Id))).ToArray(), state, page, size, pages, total, active, inactive);
    }

    public async Task<ClimateSupplierRow> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Local.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var totals = await TotalsAsync([id], ct);
        await LogAsync(id, "clima.fornecedor_consultar", ct);
        return View(row, totals.GetValueOrDefault(id));
    }

    public Task<ClimateSupplierOption[]> EntryChoicesAsync(Guid? current, CancellationToken ct)
    {
        Require(true);
        return OptionsAsync(db, access.CompanyId, access.BranchId, false, current, ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateSupplierInput input, CancellationToken ct)
    {
        Require(true);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o cadastro do fornecedor.");
        var name = CompanyService.Text(input.Name, "Nome ou razão social", 150);
        var taxId = CompanyService.TaxId(input.TaxId);
        var phone = WorkshopSuppliers.Phone(input.Phone, "Telefone");

        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id is null && row is not null)
        {
            if (row.Name == name && row.TaxId == taxId && row.Phone == phone) return key;
            throw new ConcurrentEdit("Este envio já foi usado para cadastrar outro fornecedor.");
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null && row.Version != input.Version) throw new ConcurrentEdit();
        if (taxId is not null && await Local.AnyAsync(item => item.Id != key && item.TaxId == taxId, ct))
            throw new InvalidData("Já existe um fornecedor com esse documento na filial.");
        if (row is null)
        {
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.ClimateSuppliers.Add(row);
        }
        else row.Version++;
        row.Name = name;
        row.TaxId = taxId;
        row.Phone = phone;
        row.PhoneDigits = string.Concat(phone.Where(char.IsAsciiDigit));
        await LogAsync(key, id.HasValue ? "clima.fornecedor_editar" : "clima.fornecedor_criar", ct);
        return key;
    }

    public async Task SetActiveAsync(IReadOnlyList<ClimateSupplierChange>? changes, bool active, CancellationToken ct)
    {
        Require(true);
        if (changes is null || changes.Count is < 1 or > 100
            || changes.Any(change => change.Id == Guid.Empty || change.Version < 1)
            || changes.DistinctBy(change => change.Id).Count() != changes.Count)
            throw new InvalidData("Selecione de 1 a 100 fornecedores com a versão atual.");
        await LockAsync(ct);
        var versions = changes.ToDictionary(change => change.Id, change => change.Version);
        var ids = versions.Keys.ToArray();
        var rows = await Local.Where(row => ids.Contains(row.Id)).ToArrayAsync(ct);
        if (rows.Length != ids.Length) throw new MissingRecord();
        if (rows.Any(row => row.Version != versions[row.Id])) throw new ConcurrentEdit("A lista mudou. Confira a seleção antes de enviar.");
        foreach (var row in rows.Where(row => row.Active != active))
        {
            row.Active = active;
            row.Version++;
            audit.Log(row.Id, active ? "clima.fornecedor_restaurar" : "clima.fornecedor_arquivar");
        }
        await db.SaveChangesAsync(ct);
    }

    internal static Task<ClimateSupplierOption[]> OptionsAsync(TonniDb db, Guid company, Guid branch, bool includeArchived, Guid? current,
        CancellationToken ct) =>
        InBranch(db, company, branch).AsNoTracking().Where(row => includeArchived || row.Active || row.Id == current)
            .OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new ClimateSupplierOption(row.Id, row.TaxId == null ? row.Name : row.Name + " · " + row.TaxId, row.Active)).ToArrayAsync(ct);

    internal static Guid? NewSelection(Guid? selected) => selected == Guid.Empty ? null : selected;

    internal static async Task<(Guid? Id, string Name)> ResolveAsync(TonniDb db, Guid company, Guid branch, string kind, Guid? selected,
        Guid? previousId, string? previousName, CancellationToken ct)
    {
        if (kind != ClimateBilling.Expense)
        {
            if (NewSelection(selected).HasValue) throw new InvalidData("Vincule fornecedor somente a despesas.");
            return (null, "");
        }
        if (selected == Guid.Empty) return (null, "");
        if (previousId.HasValue && (!selected.HasValue || selected == previousId)) return (previousId, previousName ?? "");
        if (selected is not Guid id) return (null, "");
        var name = await InBranch(db, company, branch).AsNoTracking().Where(row => row.Id == id && row.Active)
            .Select(row => row.Name).SingleOrDefaultAsync(ct)
            ?? throw new InvalidData("Selecione um fornecedor ativo desta filial.");
        return (id, name);
    }

    private async Task<Dictionary<Guid, Totals>> TotalsAsync(Guid[] ids, CancellationToken ct)
    {
        var company = access.CompanyId;
        var branch = access.BranchId;
        return await db.ClimateBills.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch
                && row.Kind == ClimateBilling.Expense && row.SupplierId.HasValue && ids.Contains(row.SupplierId.Value))
            .GroupBy(row => row.SupplierId!.Value)
            .Select(rows => new Totals(rows.Key, rows.Sum(row => row.Settled), rows.Sum(row => row.Cancelled == null ? row.Amount - row.Settled : 0m),
                rows.Count()))
            .ToDictionaryAsync(row => row.Supplier, ct);
    }

    private static IQueryable<ClimateSupplier> InBranch(TonniDb db, Guid company, Guid branch) =>
        db.ClimateSuppliers.Where(row => row.CompanyId == company && row.BranchId == branch);

    private static ClimateSupplierRow View(ClimateSupplier row, Totals? totals) =>
        new(row.Id, row.Name, row.TaxId, row.Phone, row.Active, row.Version, totals?.Paid ?? 0m, totals?.Pending ?? 0m, totals?.Count ?? 0);

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }

    private sealed record Totals(Guid Supplier, decimal Paid, decimal Pending, int Count);
}
