using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopAuxiliaryKind(string Key, string Label, string Permission, int NameLength);
public sealed record WorkshopAuxiliaryInput(Guid Operation, int Version, string? Name);
public sealed record WorkshopAuxiliaryRow(Guid Id, ushort Number, string Name, bool Active, int Version)
{
    public string Code => RecordCode.Format(Number, WorkshopAuxiliaries.Prefix);
}
public sealed record WorkshopAuxiliaryPage(WorkshopAuxiliaryKind Kind, string Search, bool Archived, int Page,
    IReadOnlyList<WorkshopAuxiliaryRow> Rows, bool More);

public sealed class WorkshopAuxiliaries(TonniDb db, Access access, AccessService audit)
{
    public const string Path = "/auxiliares";
    public const string Title = "Cadastros auxiliares";
    public const string Brands = "marcas";
    public const string ProductTypes = "tipos-produto";
    public const string SaleMethods = "metodos-venda";
    public const string ExpenseCategories = "categorias-despesa";
    public const string Prefix = "AX";
    private const int PageSize = 25;
    private static readonly WorkshopAuxiliaryKind[] Groups =
    [
        new(Brands, "Marcas de produto", Permission.Operations, 100),
        new(ProductTypes, "Tipos de produto", Permission.Operations, 80),
        new(SaleMethods, "Métodos de venda", Permission.Finance, 30),
        new(ExpenseCategories, "Categorias de despesa", Permission.Finance, 80)
    ];

    public static bool CanOpen(AllowedUnit unit) => unit.Administrator && Groups.Any(group => unit.Can(group.Permission));

    public IReadOnlyList<WorkshopAuxiliaryKind> Available()
    {
        if (db.ProductSlug != "extintores") throw new MissingRecord();
        if (!CanOpen(access.Unit)) throw new AccessDenied();
        return Groups.Where(group => access.Unit.Can(group.Permission)).ToArray();
    }

    public WorkshopAuxiliaryKind Require(string? kind)
    {
        var available = Available();
        if (kind is null) return available[0];
        var group = Groups.SingleOrDefault(group => group.Key == kind) ?? throw new MissingRecord();
        if (!access.Unit.Can(group.Permission)) throw new AccessDenied();
        return group;
    }

    public async Task<WorkshopAuxiliaryPage> BrowseAsync(string? kind, string? search, bool archived, int page, CancellationToken ct)
    {
        var group = Require(kind);
        var term = CompanyService.Text(search, "Busca", 100, false);
        var rows = ForBranch(db, access, group.Key).AsNoTracking().Where(row => row.Active != archived);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, Prefix);
            rows = rows.Where(row => row.Name.Contains(term) || row.Number == number);
        }
        page = Math.Clamp(page, 1, 10000);
        var results = await rows.OrderBy(row => row.Name).ThenBy(row => row.Number)
            .Skip((page - 1) * PageSize).Take(PageSize + 1).Select(row => new WorkshopAuxiliaryRow(row.Id, row.Number, row.Name, row.Active, row.Version))
            .ToArrayAsync(ct);
        audit.Log(access.BranchId, "oficina.auxiliar_listar", detail: group.Key);
        await db.SaveChangesAsync(ct);
        return new(group, term, archived, page, results.Take(PageSize).ToArray(), results.Length > PageSize);
    }

    public async Task<WorkshopAuxiliaryRow> ReadAsync(string kind, Guid id, CancellationToken ct)
    {
        Require(kind);
        var row = await FindAsync(kind, id, ct);
        return new(row.Id, row.Number, row.Name, row.Active, row.Version);
    }

    public async Task<Guid> SaveAsync(string kind, Guid? id, WorkshopAuxiliaryInput input, CancellationToken ct)
    {
        var group = Require(kind);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o envio do cadastro auxiliar.");
        var name = CompanyService.Text(input.Name, "Nome", group.NameLength);
        if (kind == SaleMethods && WorkshopCounter.Methods.Contains(name, StringComparer.OrdinalIgnoreCase))
            throw new InvalidData("Essa forma de pagamento já faz parte das opções do balcão.");
        await LockAsync(ct);

        var rows = ForBranch(db, access, kind);
        var row = await ForBranch(db, access).SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id.HasValue && (row is null || row.Kind != kind)) throw new MissingRecord();
        if (row is not null && row.Kind != kind) throw new ConcurrentEdit("Este envio já foi usado em outro cadastro auxiliar.");
        if (!id.HasValue && row is not null)
        {
            if (input.Version == 0 && row.Version == 1 && row.Name == name) return row.Id;
            throw new ConcurrentEdit("Este envio já cadastrou outro item. Reabra a ficha.");
        }
        if ((row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (row is { Active: false }) throw new InvalidData("Restaure o cadastro antes de editar.");
        if (await rows.AnyAsync(item => item.Id != key && item.Name == name, ct))
            throw new InvalidData("Já existe um item com esse nome neste grupo. Consulte também os arquivados.");
        if (row is null)
        {
            var last = await ForBranch(db, access).MaxAsync(item => (ushort?)item.Number, ct) ?? 0;
            if (last == ushort.MaxValue) throw new InvalidData("A filial atingiu o limite de cadastros auxiliares.");
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId, Kind = kind, Number = (ushort)(last + 1) };
            db.WorkshopAuxiliaries.Add(row);
        }
        else row.Version++;

        row.Name = name;
        audit.Log(row.Id, id.HasValue ? "oficina.auxiliar_editar" : "oficina.auxiliar_cadastrar", detail: kind);
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetActiveAsync(string kind, Guid id, bool active, int version, CancellationToken ct)
    {
        Require(kind);
        await LockAsync(ct);
        var row = await FindAsync(kind, id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        audit.Log(row.Id, active ? "oficina.auxiliar_restaurar" : "oficina.auxiliar_arquivar", detail: kind);
        await db.SaveChangesAsync(ct);
    }

    internal static IQueryable<WorkshopAuxiliary> ForBranch(TonniDb db, Access access, string? kind = null)
    {
        var rows = db.WorkshopAuxiliaries.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        return kind is null ? rows : rows.Where(row => row.Kind == kind);
    }

    internal static Task<string[]> ActiveNamesAsync(TonniDb db, Access access, string kind, CancellationToken ct) =>
        ForBranch(db, access, kind).AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name).Select(row => row.Name).ToArrayAsync(ct);

    internal static async Task<string?> ResolveNameAsync(TonniDb db, Access access, string kind, string? name, string? current,
        bool requiredFromCatalog, CancellationToken ct)
    {
        if (name is null || name.Length == 0 || name == current) return name;
        var entry = await ForBranch(db, access, kind).AsNoTracking().Where(row => row.Name == name)
            .Select(row => new { row.Active, row.Name }).SingleOrDefaultAsync(ct);
        if (entry is { Active: false }) throw new InvalidData("Escolha um item ativo do cadastro auxiliar.");
        if (entry is null && requiredFromCatalog) throw new InvalidData("Selecione um item do cadastro auxiliar nesta filial.");
        return entry?.Name ?? name;
    }

    private async Task<WorkshopAuxiliary> FindAsync(string kind, Guid id, CancellationToken ct) =>
        await ForBranch(db, access, kind).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }
}
