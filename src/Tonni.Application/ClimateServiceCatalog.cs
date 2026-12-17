using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateServiceCatalogInput(Guid Operation, int Version, string? Name, string? Unit, decimal? DefaultPrice, bool Active);
public sealed record ClimateServiceCatalogEntry(Guid Id, ushort Number, string Name, string Unit, decimal? DefaultPrice, bool Active, int Version)
{
    public string Code => RecordCode.Format(Number, ClimateServiceCatalog.Prefix);
}
public sealed record ClimateServiceCatalogDirectory(IReadOnlyList<ClimateServiceCatalogEntry> Rows, string State,
    int Page, int Size, int Pages, int Total, int Active, int Inactive);

public sealed class ClimateServiceCatalog(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/servicos";
    public const string Title = "Catálogo de serviços";
    public const string Prefix = "SV";
    public static IReadOnlyList<string> Units { get; } = ["Hora", "Serviço", "Visita"];
    public static bool CanRead(AllowedUnit unit) => unit.Active && unit.Can(Permission.Operations);
    public bool MayReadPrices => access.Unit.Can(Permission.Finance);
    public bool MayManage => CanRead(access.Unit) && ClimatePermissions.CanManageFinance(access.Unit);
    private IQueryable<ClimateCatalogService> Rows => InBranch(db, access.CompanyId, access.BranchId);

    internal static IQueryable<ClimateCatalogService> InBranch(TonniDb db, Guid company, Guid branch) =>
        db.ClimateCatalogServices.Where(row => row.CompanyId == company && row.BranchId == branch);

    public void Require(bool manage = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        if (!CanRead(access.Unit) || manage && !MayManage) throw new AccessDenied();
    }

    public async Task<ClimateServiceCatalogDirectory> DirectoryAsync(string? search, string? state, int page, int size, CancellationToken ct)
    {
        Require();
        state = string.IsNullOrEmpty(state) ? "todos" : state;
        if (state is not ("todos" or "ativos" or "inativos") || !ClimateAssets.ReferencePageSizes.Contains(size))
            throw new InvalidData("Confira a situação e a quantidade de serviços por página.");
        var rows = Rows.AsNoTracking();
        var term = CompanyService.Text(search, "Busca", 120, false);
        if (term.Length != 0)
        {
            var number = RecordCode.Parse(term, Prefix);
            rows = rows.Where(row => row.Name.Contains(term) || row.Unit.Contains(term) || row.Number == number);
        }
        var counts = await rows.GroupBy(_ => 1)
            .Select(group => new { Total = group.Count(), Active = group.Count(row => row.Active) }).SingleOrDefaultAsync(ct);
        var total = counts?.Total ?? 0;
        var active = counts?.Active ?? 0;
        var inactive = total - active;
        var matched = state == "ativos" ? active : state == "inativos" ? inactive : total;
        var pages = Math.Max(1, (matched + size - 1) / size);
        page = Math.Clamp(page, 1, pages);
        var visible = state switch
        {
            "ativos" => rows.Where(row => row.Active),
            "inativos" => rows.Where(row => !row.Active),
            _ => rows
        };
        var items = await Project(visible.OrderBy(row => row.Name).ThenBy(row => row.Number)
            .Skip((page - 1) * size).Take(size), MayReadPrices).ToArrayAsync(ct);
        audit.Log(access.BranchId, "clima.servico_listar");
        await db.SaveChangesAsync(ct);
        return new(items, state, page, size, pages, total, active, inactive);
    }

    public async Task<ClimateServiceCatalogEntry> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var found = await Project(Rows.AsNoTracking().Where(row => row.Id == id), MayReadPrices).SingleOrDefaultAsync(ct)
            ?? throw new MissingRecord();
        audit.Log(id, "clima.servico_consultar");
        await db.SaveChangesAsync(ct);
        return found;
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateServiceCatalogInput input, CancellationToken ct)
    {
        Require(true);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o cadastro do serviço.");
        var name = CompanyService.Text(input.Name, "Nome do serviço", 120);
        var unit = CompanyService.Text(input.Unit, "Cobrado por", 8);
        if (!Units.Contains(unit)) throw new InvalidData("Selecione Hora, Serviço ou Visita.");
        if (input.DefaultPrice is decimal amount && (amount is < 0 or > 999999999999.99m || amount != decimal.Round(amount, 2)))
            throw new InvalidData("Informe um valor padrão não negativo com até duas casas decimais.");
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var row = await Rows.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        if (id is null && row is not null)
        {
            if (row.Name == name && row.Unit == unit && row.DefaultPrice == input.DefaultPrice && row.Active == input.Active) return key;
            throw new ConcurrentEdit("Este envio já foi usado para cadastrar outro serviço.");
        }
        if ((row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (await Rows.AnyAsync(item => item.Id != key && item.Name == name && item.Unit == unit, ct))
            throw new InvalidData("Já existe um serviço com esse nome e unidade de cobrança na filial.");
        if (row is null)
        {
            var last = await Rows.MaxAsync(item => (ushort?)item.Number, ct);
            if (last == ushort.MaxValue) throw new InvalidData("A filial atingiu o limite de códigos de serviços.");
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId, Number = (ushort)((last ?? 0) + 1) };
            db.ClimateCatalogServices.Add(row);
        }
        else row.Version++;
        row.Name = name;
        row.Unit = unit;
        row.DefaultPrice = input.DefaultPrice;
        row.Active = input.Active;
        audit.Log(key, id.HasValue ? "clima.servico_editar" : "clima.servico_cadastrar");
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ConcurrentEdit(); }
        return key;
    }

    internal static Task<ClimateServiceCatalogEntry[]> QuoteOptionsAsync(TonniDb db, Guid company, Guid branch, CancellationToken ct) =>
        Project(InBranch(db, company, branch).AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.Number), true)
            .ToArrayAsync(ct);

    private static IQueryable<ClimateServiceCatalogEntry> Project(IQueryable<ClimateCatalogService> rows, bool prices) =>
        rows.Select(row => new ClimateServiceCatalogEntry(row.Id, row.Number, row.Name, row.Unit, prices ? row.DefaultPrice : null, row.Active, row.Version));
}
