using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestExpenseReferenceInput(Guid Operation, int Version, string? Name, string? TaxId = null,
    string? Phone = null, string? Email = null);
public sealed record PestExpenseReferenceRow(Guid Id, string Name, bool Active, int Version, string? TaxId = null,
    string? Phone = null, string? Email = null)
{
    public string Label => Name + (TaxId is null ? "" : $" · {TaxId}") + (Active ? "" : " (arquivado)");
}
public sealed record PestExpenseReferencePage(IReadOnlyList<PestExpenseReferenceRow> Rows, bool More);

public sealed class PestExpenseCatalog(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Suppliers = "fornecedores";
    public const string Categories = "categorias";
    public const int PageSize = 25;
    public bool CanManage => access.Unit.Administrator && access.Unit.Can(Permission.Finance);

    public static string Path(string resource) => "/financeiro/" + resource;

    public void Require(string resource, bool manage = false)
    {
        if (product.Slug != "dedetizacao" || resource is not (Suppliers or Categories)) throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manage) access.RequireAdmin();
    }

    public async Task<PestExpenseReferencePage> ListAsync(string resource, string? search, bool archived, int page, CancellationToken ct)
    {
        Require(resource);
        var term = CompanyService.Text(search, "Busca", 150, false);
        var offset = (Math.Clamp(page, 1, 10000) - 1) * PageSize;
        var result = resource == Suppliers
            ? await PageAsync(SupplierSearch(term).Where(row => row.Active != archived), offset, ct)
            : await PageAsync(Local(db.PestExpenseCategories).Where(row => row.Active != archived && row.Name.Contains(term)), offset, ct);
        await LogAsync(Guid.Empty, resource, "listar", ct);
        return new(result.Take(PageSize).ToArray(), result.Length > PageSize);
    }

    public async Task<PestExpenseReferenceRow> ReadAsync(string resource, Guid id, CancellationToken ct)
    {
        Require(resource);
        var reference = await FindAsync(resource, id, ct) ?? throw new MissingRecord();
        await LogAsync(id, resource, "consultar", ct);
        return Project(reference);
    }

    public async Task<PestExpenseReferenceRow[]> OptionsAsync(string resource, bool includeArchived, Guid? current, CancellationToken ct)
    {
        Require(resource);
        var rows = resource == Suppliers
            ? await ChoicesAsync(Local(db.PestExpenseSuppliers), includeArchived, current, ct)
            : await ChoicesAsync(Local(db.PestExpenseCategories), includeArchived, current, ct);
        await LogAsync(Guid.Empty, resource, "listar", ct);
        return rows;
    }

    public async Task<Guid> SaveAsync(string resource, Guid? id, PestExpenseReferenceInput input, CancellationToken ct)
    {
        Require(resource, true);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o cadastro.");
        var name = CompanyService.Text(input.Name, resource == Suppliers ? "Nome ou razão social" : "Nome da categoria", resource == Suppliers ? 150 : 80);
        var document = resource == Suppliers ? CompanyService.TaxId(input.TaxId) : null;
        var phone = resource == Suppliers ? WorkshopSuppliers.Phone(input.Phone, "Telefone") : "";
        var email = resource == Suppliers ? CompanyService.Email(input.Email, false) : "";

        await LockAsync(ct);
        var row = await FindAsync(resource, key, ct);
        if (id is null && row is not null)
        {
            if (row.Name == name && (row is not PestExpenseSupplier old || old.TaxId == document && old.Phone == phone && old.Email == email))
                return key;
            throw new ConcurrentEdit("Este envio já cadastrou outro registro.");
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null)
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (!row.Active) throw new InvalidData("Restaure o cadastro antes de editar.");
        }
        if (resource == Categories && await Local(db.PestExpenseCategories).AnyAsync(item => item.Id != key && item.Name == name, ct))
            throw new InvalidData("Já existe uma categoria com esse nome nesta filial.");
        if (row is null)
        {
            row = resource == Suppliers
                ? new PestExpenseSupplier { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId }
                : new PestExpenseCategory { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.Add(row);
        }
        else row.Version++;
        row.Name = name;
        if (row is PestExpenseSupplier supplier)
        {
            supplier.TaxId = document;
            supplier.Phone = phone;
            supplier.Email = email;
        }
        await LogAsync(key, resource, id.HasValue ? "editar" : "cadastrar", ct);
        return key;
    }

    public async Task SetActiveAsync(string resource, Guid id, int version, bool active, CancellationToken ct)
    {
        Require(resource, true);
        await LockAsync(ct);
        var row = await FindAsync(resource, id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (active == row.Active) return;
        row.Active = active;
        row.Version++;
        await LogAsync(id, resource, active ? "restaurar" : "arquivar", ct);
    }

    private IQueryable<T> Local<T>(DbSet<T> table) where T : class, IPestExpenseReference =>
        table.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private IQueryable<PestExpenseSupplier> SupplierSearch(string term)
    {
        var digits = string.Concat(term.Where(char.IsAsciiDigit));
        var filterDocument = digits.Length > 0 && term.All(character => char.IsAsciiDigit(character) || character is '.' or '-' or '/' or ' ');
        return Local(db.PestExpenseSuppliers).Where(row => row.Name.Contains(term) || row.Email.Contains(term)
            || filterDocument && row.TaxId != null && row.TaxId.Contains(digits));
    }

    private static async Task<PestExpenseReferenceRow[]> PageAsync<T>(IQueryable<T> rows, int offset, CancellationToken ct) where T : class, IPestExpenseReference =>
        (await rows.AsNoTracking().OrderBy(row => row.Name).ThenBy(row => row.Id).Skip(offset).Take(PageSize + 1).ToArrayAsync(ct))
        .Select(Project).ToArray();

    private static async Task<PestExpenseReferenceRow[]> ChoicesAsync<T>(IQueryable<T> rows, bool includeArchived, Guid? current, CancellationToken ct)
        where T : class, IPestExpenseReference =>
        (await rows.AsNoTracking().Where(row => includeArchived || row.Active || row.Id == current)
            .OrderBy(row => row.Name).ThenBy(row => row.Id).ToArrayAsync(ct)).Select(Project).ToArray();

    private async Task<IPestExpenseReference?> FindAsync(string resource, Guid id, CancellationToken ct) =>
        resource == Suppliers
            ? await Local(db.PestExpenseSuppliers).SingleOrDefaultAsync(row => row.Id == id, ct)
            : await Local(db.PestExpenseCategories).SingleOrDefaultAsync(row => row.Id == id, ct);

    private static PestExpenseReferenceRow Project(IPestExpenseReference row) => row is PestExpenseSupplier supplier
        ? new(row.Id, row.Name, row.Active, row.Version, supplier.TaxId, supplier.Phone, supplier.Email)
        : new(row.Id, row.Name, row.Active, row.Version);

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task LogAsync(Guid id, string resource, string action, CancellationToken ct)
    {
        audit.Log(id, $"dedet.{(resource == Suppliers ? "fornecedor" : "categoria_financeira")}_{action}");
        await db.SaveChangesAsync(ct);
    }
}
