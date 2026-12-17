using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstDeviationCategoryInput(Guid Operation, string? Name, Guid? Parent = null, int Version = 0);
public sealed record SstDeviationCategoryRow
{
    public required SstDeviationCategory Record { get; init; }
    public string? ParentName { get; init; }
    public string Code => RecordCode.Format(Record.Number, "DV");
    public string Label => ParentName is null ? Record.Name : $"{ParentName} · {Record.Name}";
}

public sealed record SstDeviationGoalInput
{
    public Guid Operation { get; init; }
    public Guid? Auditor { get; init; }
    public Guid? Leader { get; init; }
    public Guid? Establishment { get; init; }
    public int Year { get; init; }
    public string? Route { get; init; }
    public int?[] Inspections { get; init; } = new int?[12];
    public int?[] Deviations { get; init; } = new int?[12];
    public int Version { get; init; }
}

public sealed record SstDeviationGoalRow
{
    public required SstDeviationGoal Record { get; init; }
    public string Auditor { get; init; } = "";
    public string? Leader { get; init; }
    public string? Establishment { get; init; }
    public SstDeviationGoalInput Input(Guid operation) => new()
    {
        Operation = operation, Auditor = Record.AuditorId, Leader = Record.LeaderId, Establishment = Record.EstablishmentId, Year = Record.Year,
        Route = Record.Route, Inspections = Targets(Record.InspectionTargets), Deviations = Targets(Record.DeviationTargets), Version = Record.Version
    };

    internal static int?[] Targets(string json) => JsonSerializer.Deserialize<int?[]>(json) ?? new int?[12];
}

public sealed class SstDeviationConfiguration(TonniDb db, Access access, AccessService audit, SstStructure structure, SstPrevention prevention)
{
    public const string Path = "/desvios";
    public const string Title = "Controle de desvios";
    public const string CategoriesPath = Path + "/categorias";
    public const string GoalsPath = Path + "/metas";
    public const int PageSize = 25;
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<SstDeviationCategory> Categories => Local(db.SstDeviationCategories);
    private IQueryable<SstDeviationGoal> Goals => Local(db.SstDeviationGoals);
    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    public static bool MayManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations) && unit.Can(Permission.Reports);

    public void RequireAdmin()
    {
        structure.Require();
        access.Require(Permission.Reports);
        access.RequireAdmin();
    }

    private IQueryable<SstDeviationCategoryRow> CategoryRows() =>
        from category in Categories.AsNoTracking()
        join parent in Categories.AsNoTracking() on category.ParentId equals (Guid?)parent.Id into parents
        from parent in parents.DefaultIfEmpty()
        select new SstDeviationCategoryRow { Record = category, ParentName = parent.Name };

    public async Task<SstDeviationCategoryRow[]> CategoryOptionsAsync(Guid? include, CancellationToken ct, bool includeArchived = false)
    {
        structure.Require();
        return await CategoryRows().Where(row => includeArchived || row.Record.Active || row.Record.Id == include)
            .OrderBy(row => row.ParentName ?? row.Record.Name).ThenBy(row => row.Record.ParentId.HasValue).ThenBy(row => row.Record.Name)
            .ToArrayAsync(ct);
    }

    public async Task<SstDeviationCategoryRow[]> CategoryListAsync(string? search, bool archived, int page, CancellationToken ct)
    {
        RequireAdmin();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var code = RecordCode.Parse(term, "DV");
        var query = CategoryRows().Where(row => row.Record.Active != archived);
        if (term.Length > 0)
            query = code.HasValue ? query.Where(row => row.Record.Number == code)
                : query.Where(row => row.Record.Name.Contains(term) || row.ParentName != null && row.ParentName.Contains(term));
        var rows = await query.OrderBy(row => row.ParentName ?? row.Record.Name).ThenBy(row => row.Record.ParentId.HasValue).ThenBy(row => row.Record.Name)
            .Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.desvio_categoria_listar", ct);
        return rows;
    }

    public async Task<SstDeviationCategoryRow> CategoryAsync(Guid id, CancellationToken ct)
    {
        RequireAdmin();
        var row = await CategoryRows().SingleOrDefaultAsync(item => item.Record.Id == id, ct) ?? throw new MissingRecord();
        await AuditAsync(id, "sst.desvio_categoria_consultar", ct);
        return row;
    }

    public async Task<Guid> SaveCategoryAsync(Guid? id, SstDeviationCategoryInput input, CancellationToken ct)
    {
        RequireAdmin();
        await LockAsync(ct);
        var key = RecordId(id, input.Operation);
        var name = CompanyService.Text(input.Name, "Nome da categoria", 100);
        var row = await Categories.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id is null && row is not null)
        {
            if (row.ParentId == input.Parent && row.Name == name) return row.Id;
            throw new ConcurrentEdit("O identificador de cadastro já foi utilizado.");
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null)
        {
            CheckEdit(row, input.Version);
            if (row.ParentId != input.Parent) throw new InvalidData("Mantenha a categoria principal definida no cadastro.");
        }
        if (input.Parent is Guid parent && !await Categories.AnyAsync(item => item.Id == parent && item.Active && item.ParentId == null, ct))
            throw new InvalidData("Selecione uma categoria principal ativa desta filial.");
        if (await Categories.AnyAsync(item => item.Id != key && item.Name == name && item.ParentId == input.Parent, ct))
            throw new InvalidData("Já existe uma categoria com esse nome neste nível.");
        if (row is null)
        {
            var last = await Categories.Select(item => (int?)item.Number).MaxAsync(ct) ?? 0;
            if (last == ushort.MaxValue) throw new InvalidData("A numeração de categorias da filial atingiu o limite.");
            row = new SstDeviationCategory { Id = key, CompanyId = Company, BranchId = Branch, ParentId = input.Parent, Number = (ushort)(last + 1) };
            db.SstDeviationCategories.Add(row);
        }
        else row.Version++;
        row.Name = name;
        await AuditAsync(row.Id, id.HasValue ? "sst.desvio_categoria_editar" : "sst.desvio_categoria_cadastrar", ct);
        return row.Id;
    }

    public async Task SetCategoryActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        RequireAdmin();
        await LockAsync(ct);
        var row = await Categories.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (!active && await Categories.AnyAsync(item => item.ParentId == id && item.Active, ct))
            throw new InvalidData("Arquive as subcategorias ativas antes da categoria principal.");
        if (active && row.ParentId is Guid parent && !await Categories.AnyAsync(item => item.Id == parent && item.Active, ct))
            throw new InvalidData("Restaure a categoria principal antes da subcategoria.");
        row.Active = active;
        row.Version++;
        await AuditAsync(id, active ? "sst.desvio_categoria_restaurar" : "sst.desvio_categoria_arquivar", ct);
    }

    internal IQueryable<SstDeviationGoalRow> GoalRows() =>
        from goal in Goals.AsNoTracking()
        join auditor in db.Accounts.AsNoTracking() on goal.AuditorId equals auditor.Id
        join leader in db.Accounts.AsNoTracking() on goal.LeaderId equals (Guid?)leader.Id into leaders
        from leader in leaders.DefaultIfEmpty()
        join site in Local(db.SstEstablishments).AsNoTracking() on goal.EstablishmentId equals (Guid?)site.Id into sites
        from site in sites.DefaultIfEmpty()
        select new SstDeviationGoalRow { Record = goal, Auditor = auditor.Name, Leader = leader.Name, Establishment = site.Name };

    public async Task<SstDeviationGoalRow[]> GoalListAsync(int year, string? search, bool archived, int page, CancellationToken ct)
    {
        RequireAdmin();
        CheckYear(year);
        var term = CompanyService.Text(search, "Busca", 150, false);
        var rows = await GoalRows().Where(row => row.Record.Year == year && row.Record.Active != archived
                && (term == "" || row.Auditor.Contains(term) || row.Record.Route.Contains(term) || row.Leader != null && row.Leader.Contains(term)))
            .OrderBy(row => row.Auditor).ThenBy(row => row.Record.Id).Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.desvio_meta_listar", ct);
        return rows;
    }

    public async Task<SstDeviationGoalRow> GoalAsync(Guid id, CancellationToken ct)
    {
        RequireAdmin();
        var row = await GoalRows().SingleOrDefaultAsync(item => item.Record.Id == id, ct) ?? throw new MissingRecord();
        await AuditAsync(id, "sst.desvio_meta_consultar", ct);
        return row;
    }

    public async Task<Guid> SaveGoalAsync(Guid? id, SstDeviationGoalInput input, CancellationToken ct)
    {
        RequireAdmin();
        await LockAsync(ct);
        CheckYear(input.Year);
        if (input.Auditor is not Guid auditor || input.Leader == auditor)
            throw new InvalidData("Selecione o auditor e, se houver, outro profissional como líder.");
        if (input.Inspections is not { Length: 12 } || input.Deviations is not { Length: 12 }
            || input.Inspections.Concat(input.Deviations).Any(value => value is < 1 or > 99999)
            || !input.Inspections.Concat(input.Deviations).Any(value => value.HasValue))
            throw new InvalidData("Informe ao menos uma meta mensal entre 1 e 99.999. Deixe em branco os meses sem meta.");
        var key = RecordId(id, input.Operation);
        var route = CompanyService.Text(input.Route, "Rota", 100, false);
        var inspections = JsonSerializer.Serialize(input.Inspections);
        var deviations = JsonSerializer.Serialize(input.Deviations);
        var row = await Goals.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id is null && row is not null)
        {
            if (row.AuditorId == auditor && row.LeaderId == input.Leader && row.EstablishmentId == input.Establishment
                && row.Year == input.Year && row.Route == route
                && SstDeviationGoalRow.Targets(row.InspectionTargets).SequenceEqual(input.Inspections)
                && SstDeviationGoalRow.Targets(row.DeviationTargets).SequenceEqual(input.Deviations)) return row.Id;
            throw new ConcurrentEdit("O identificador de cadastro já foi utilizado.");
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null)
        {
            CheckEdit(row, input.Version);
            if (row.AuditorId != auditor || row.Year != input.Year)
                throw new InvalidData("Mantenha o auditor e o ano definidos no cadastro.");
        }
        else if (await Goals.AnyAsync(item => item.AuditorId == auditor && item.Year == input.Year, ct))
            throw new InvalidData("Já existe uma configuração para o auditor neste ano. Confira também as metas arquivadas.");
        var team = await prevention.AssigneesAsync(ct);
        if (row is null && !team.Any(item => item.Id == auditor)
            || input.Leader is Guid leader && row?.LeaderId != leader && !team.Any(item => item.Id == leader))
            throw new InvalidData("Selecione profissionais ativos com permissão operacional nesta filial.");
        if (input.Establishment is Guid site && row?.EstablishmentId != site)
            await structure.ActiveEstablishmentAsync(site, ct);
        if (row is null)
        {
            row = new SstDeviationGoal { Id = key, CompanyId = Company, BranchId = Branch, AuditorId = auditor, Year = input.Year };
            db.SstDeviationGoals.Add(row);
        }
        else row.Version++;
        row.LeaderId = input.Leader;
        row.EstablishmentId = input.Establishment;
        row.Route = route;
        row.InspectionTargets = inspections;
        row.DeviationTargets = deviations;
        await AuditAsync(row.Id, id.HasValue ? "sst.desvio_meta_editar" : "sst.desvio_meta_cadastrar", ct);
        return row.Id;
    }

    public async Task SetGoalActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        RequireAdmin();
        await LockAsync(ct);
        var row = await Goals.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        await AuditAsync(id, active ? "sst.desvio_meta_restaurar" : "sst.desvio_meta_arquivar", ct);
    }

    internal static void CheckYear(int year)
    {
        if (year is < 1000 or > 9998) throw new InvalidData("Informe um ano válido.");
    }

    private static Guid RecordId(Guid? id, Guid operation) => id ?? (operation == Guid.Empty
        ? throw new InvalidData("Atualize o formulário para obter um identificador de gravação.") : operation);
    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;
    private static void CheckEdit(ISstActiveRecord row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure o registro antes de editar.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
