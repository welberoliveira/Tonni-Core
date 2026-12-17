using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopCatalogServiceInput(Guid Operation, int Version, string? Name, string? Kind,
    string? TaxCode, decimal? IssRate, decimal? DefaultPrice, bool Active);
public sealed record WorkshopCatalogServiceRow(Guid Id, ushort Number, string Name, string Kind, string? TaxCode, decimal? IssRate,
    decimal? DefaultPrice, bool Active, int Version)
{
    public string Code => RecordCode.Format(Number, WorkshopServiceCatalog.Prefix);
}
public sealed record WorkshopCatalogServicePage(IReadOnlyList<WorkshopCatalogServiceRow> Rows, int Page, int Pages, int Total, string Status, string Search);
public sealed record WorkshopCatalogSnapshot(Guid Id, string Name, string? TaxCode, decimal? IssRate);

public sealed class WorkshopServiceCatalog(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/servicos";
    public const string Title = "Catálogo de serviços";
    public const string Prefix = "SV";
    public const string Other = "Serviço complementar";
    private const int PageSize = 25;
    public static IReadOnlyList<string> Kinds { get; } = [WorkshopQuotes.Maintenance, WorkshopQuotes.Recharge, Other];

    public static bool CanRead(AllowedUnit unit) => unit.Active && (unit.Can(Permission.Operations) || unit.Can(Permission.Finance));
    public bool SeeFinancial => access.Unit.Can(Permission.Finance);
    public bool Manage => access.Unit.Active && access.Unit.Administrator && SeeFinancial;
    private IQueryable<WorkshopCatalogService> Rows => BranchRows(db, access.CompanyId, access.BranchId);

    public void Require(bool manage = false)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        if (!CanRead(access.Unit) || manage && !Manage) throw new AccessDenied();
    }

    public async Task<WorkshopCatalogServicePage> BrowseAsync(string? search, string? status, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        status = string.IsNullOrWhiteSpace(status) ? "todos" : status;
        var rows = status switch
        {
            "todos" => Rows.AsNoTracking(),
            "ativos" => Rows.AsNoTracking().Where(row => row.Active),
            "inativos" => Rows.AsNoTracking().Where(row => !row.Active),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        if (term.Length > 0)
        {
            var sequence = RecordCode.Parse(term, Prefix);
            rows = rows.Where(row => row.Name.Contains(term) || row.Kind.Contains(term) || row.Number == sequence);
        }
        var total = await rows.CountAsync(ct);
        var pages = Math.Max(1, (int)Math.Ceiling(total / (decimal)PageSize));
        page = Math.Clamp(page, 1, pages);
        var results = await Project(rows.OrderBy(row => row.Name).ThenBy(row => row.Number)
            .Skip((page - 1) * PageSize).Take(PageSize), SeeFinancial).ToArrayAsync(ct);
        if (SeeFinancial) await AuditAsync(access.BranchId, "oficina.servico_catalogo_listar", ct);
        return new(results, page, pages, total, status, term);
    }

    public async Task<WorkshopCatalogServiceRow> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var result = await Project(Rows.AsNoTracking().Where(row => row.Id == id), SeeFinancial).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (SeeFinancial) await AuditAsync(id, "oficina.servico_catalogo_consultar", ct);
        return result;
    }

    public async Task<Guid> SaveAsync(Guid? id, WorkshopCatalogServiceInput input, CancellationToken ct)
    {
        Require(true);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o cadastro do serviço.");
        var name = CompanyService.Text(input.Name, "Nome do serviço", 150);
        var kind = CompanyService.Text(input.Kind, "Tipo de serviço", 25);
        if (!Kinds.Contains(kind)) throw new InvalidData("Selecione um tipo de serviço válido.");
        var tax = CompanyService.Text(input.TaxCode, "Código de tributação nacional", 6, false);
        if (tax.Length > 0 && (tax.Length != 6 || !tax.All(char.IsAsciiDigit)))
            throw new InvalidData("Informe os seis algarismos do código de tributação nacional.");
        if (input.IssRate is decimal rate && (rate is < 0 or > 100 || rate != decimal.Round(rate, 2) || tax.Length == 0))
            throw new InvalidData("Para informar o percentual de ISS, preencha o código de tributação e use até duas casas decimais.");
        if (input.DefaultPrice is decimal price && (price is < 0 or > 999_999_999_999m || price != decimal.Round(price, 2)))
            throw new InvalidData("Informe um valor padrão não negativo com até duas casas decimais.");
        var submission = AccessService.Hash(JsonSerializer.Serialize(input with { Name = name, Kind = kind, TaxCode = tax }));
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var found = await Rows.SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && found is null) throw new MissingRecord();
        if (!id.HasValue && found is not null)
        {
            if (found.Submission == submission) return key;
            throw new ConcurrentEdit("Este envio já foi usado para cadastrar um serviço.");
        }
        if ((found?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (await Rows.AnyAsync(row => row.Id != key && row.Name == name && row.Kind == kind, ct))
            throw new InvalidData("Já existe um serviço com esse nome e tipo nesta filial.");
        if (found is null)
        {
            var last = await Rows.MaxAsync(row => (ushort?)row.Number, ct);
            if (last == ushort.MaxValue) throw new InvalidData("A filial atingiu o limite de códigos de serviços.");
            found = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId, Number = (ushort)((last ?? 0) + 1),
                Submission = submission };
            db.WorkshopCatalogServices.Add(found);
        }
        else found.Version++;
        found.Name = name;
        found.Kind = kind;
        found.TaxCode = tax.Length == 0 ? null : tax;
        found.IssRate = input.IssRate;
        found.DefaultPrice = input.DefaultPrice;
        found.Active = input.Active;
        try { await AuditAsync(key, id.HasValue ? "oficina.servico_catalogo_editar" : "oficina.servico_catalogo_criar", ct); }
        catch (DbUpdateConcurrencyException) { throw new ConcurrentEdit(); }
        return key;
    }

    public Task<WorkshopCatalogServiceRow[]> ChoicesAsync(CancellationToken ct)
    {
        Require();
        if (!SeeFinancial) throw new AccessDenied();
        return Project(Rows.AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.Number), true).ToArrayAsync(ct);
    }

    internal static Task<Dictionary<Guid, WorkshopCatalogService>> SelectedAsync(TonniDb db, Guid company, Guid branch,
        IEnumerable<Guid?> requested, CancellationToken ct)
    {
        var ids = requested.OfType<Guid>().Distinct().ToArray();
        return ids.Length == 0 ? Task.FromResult(new Dictionary<Guid, WorkshopCatalogService>()) :
            BranchRows(db, company, branch).AsNoTracking().Where(row => row.Active && ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
    }

    private static IQueryable<WorkshopCatalogService> BranchRows(TonniDb db, Guid company, Guid branch) =>
        db.WorkshopCatalogServices.Where(row => row.CompanyId == company && row.BranchId == branch);

    private static IQueryable<WorkshopCatalogServiceRow> Project(IQueryable<WorkshopCatalogService> source, bool finance) =>
        source.Select(row => new WorkshopCatalogServiceRow(row.Id, row.Number, row.Name, row.Kind,
            finance ? row.TaxCode : null, finance ? row.IssRate : null, finance ? row.DefaultPrice : null, row.Active, row.Version));

    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
