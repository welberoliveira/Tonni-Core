using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestResourceInput(Guid Operation, string? Identification, string? Kind, Guid? Responsible, bool Available,
    string? Notes, Guid[]? Members = null, int Version = 0);
public sealed record PestResourceRow(PestFieldResource Record, string Responsible)
{
    public string Code => RecordCode.Format(Record.Number, PestRouting.ResourcePrefix);
}
public sealed record PestResourcePage(IReadOnlyList<PestResourceRow> Rows, bool HasNext);
public sealed record PestResourceDetail(PestResourceRow Item, IReadOnlyList<PestChoice> Members, IReadOnlyList<PestHistory> History);

public sealed partial class PestRouting(TonniDb db, Access access, AccessService audit, Product product, PestVisits visits)
{
    public const string Vehicle = "Veículo";
    public const string Team = "Equipe";
    public const string ResourcePrefix = "RF";
    public const int PageSize = 25;
    public static IReadOnlyList<string> ResourceKinds { get; } = [Vehicle, Team];
    public bool MayManage => access.Unit.Administrator;
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public void Require(bool manage = false)
    {
        if (product.Slug != "dedetizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private static IQueryable<T> Scope<T>(IQueryable<T> items, Guid company, Guid branch) where T : class, IBranchRecord =>
        items.Where(row => row.CompanyId == company && row.BranchId == branch);
    private IQueryable<T> Local<T>(IQueryable<T> items) where T : class, IBranchRecord => Scope(items, Company, Branch);
    private IQueryable<PestFieldResource> Resources => Local(db.PestFieldResources);
    private IQueryable<PestResourceMember> Memberships => Local(db.PestResourceMembers);

    public Task<PestChoice[]> TechniciansAsync(CancellationToken ct) => visits.TechniciansAsync(ct);

    public async Task<PestResourcePage> ResourceListAsync(string? search, string? kind, bool archived, bool available, int page,
        CancellationToken ct)
    {
        Require();
        if (!string.IsNullOrEmpty(kind) && !ResourceKinds.Contains(kind)) throw new InvalidData("Selecione um tipo de recurso.");
        var rows = Resources.AsNoTracking().Where(row => row.Active != archived);
        if (!string.IsNullOrEmpty(kind)) rows = rows.Where(row => row.Kind == kind);
        if (available) rows = rows.Where(row => row.Available);
        var term = CompanyService.Text(search, "Busca", 150, false);
        var query = from row in rows join person in db.Accounts on row.ResponsibleId equals person.Id select new { row, person.Name };
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, ResourcePrefix);
            query = query.Where(item => item.row.Number == number || item.row.Identification.Contains(term) || item.Name.Contains(term));
        }
        var result = await query.OrderBy(item => item.row.Identification).ThenBy(item => item.row.Number)
            .Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        return new(result.Take(PageSize).Select(item => new PestResourceRow(item.row, item.Name)).ToArray(), result.Length > PageSize);
    }

    public async Task<PestChoice[]> ResourceChoicesAsync(string kind, Guid? selected, CancellationToken ct)
    {
        Require(true);
        return await Resources.AsNoTracking().Where(item => item.Kind == kind && (item.Active && item.Available || item.Id == selected))
            .OrderBy(item => item.Identification).Select(item => new PestChoice(item.Id, item.Identification, null, null)).ToArrayAsync(ct);
    }

    public async Task<PestResourceDetail> ResourceAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await (from item in Resources.AsNoTracking()
                         join name in db.Accounts on item.ResponsibleId equals name.Id
                         where item.Id == id select new PestResourceRow(item, name.Name)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var members = await (from item in Memberships.AsNoTracking()
                             join name in db.Accounts on item.AccountId equals name.Id
                             where item.ResourceId == id orderby name.Name
                             select new PestChoice(name.Id, name.Name, null, null)).ToArrayAsync(ct);
        return new(row, members, MayManage ? await HistoryAsync(id, "dedet.recurso_", ct) : []);
    }

    public async Task<Guid> SaveResourceAsync(Guid? id, PestResourceInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (!id.HasValue && input.Operation == Guid.Empty) throw new InvalidData("Identifique o envio do cadastro.");
        if (!id.HasValue && await Resources.Where(item => item.OperationId == input.Operation).Select(item => (Guid?)item.Id)
                .SingleOrDefaultAsync(ct) is Guid previous) return previous;
        if (input.Kind is not (Team or Vehicle) || input.Responsible is not Guid responsible)
            throw new InvalidData("Selecione o tipo e o responsável do recurso.");
        var crew = input.Members ?? [];
        if (crew.Length > 30 || crew.Distinct().Count() != crew.Length || crew.Contains(responsible) || input.Kind == Vehicle && crew.Length > 0)
            throw new InvalidData("Selecione até 30 membros distintos para a equipe, além do responsável.");
        var eligible = (await TechniciansAsync(ct)).Select(item => item.Id).ToHashSet();
        if (!eligible.Contains(responsible) || crew.Any(member => !eligible.Contains(member)))
            throw new InvalidData("Escolha responsáveis e membros habilitados nesta filial.");
        var name = CompanyService.Text(input.Identification, "Identificação", 120);
        var notes = CompanyService.Text(input.Notes, "Observações", 1500, false);
        var row = id.HasValue ? await FindResourceAsync(id.Value, ct) :
            new PestFieldResource { CompanyId = Company, BranchId = Branch, Kind = input.Kind, OperationId = input.Operation };
        if (row.Kind != input.Kind || !row.Active) throw new InvalidData("Restaure o recurso antes de editar. O tipo é definido no cadastro.");
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (await Resources.AnyAsync(item => item.Id != row.Id && item.Kind == row.Kind && item.Identification == name, ct))
            throw new InvalidData("Já existe um recurso desse tipo com esta identificação.");
        var currentMembers = await Memberships.Where(item => item.ResourceId == row.Id).ToArrayAsync(ct);
        var current = currentMembers.Select(item => item.AccountId).ToHashSet();
        if (id.HasValue && (row.Available && !input.Available || responsible != row.ResponsibleId || !current.SetEquals(crew)))
            await RequireFreeResourceAsync(row.Id, ct);
        row.Identification = name;
        row.ResponsibleId = responsible;
        row.Available = input.Available;
        row.Notes = notes;
        if (id.HasValue) row.Version++;
        else
        {
            row.Number = await NextAsync(Resources.Select(item => (int?)item.Number), ct);
            db.PestFieldResources.Add(row);
        }
        db.PestResourceMembers.RemoveRange(currentMembers.Where(item => !crew.Contains(item.AccountId)));
        db.PestResourceMembers.AddRange(crew.Where(member => !current.Contains(member)).Select(member => new PestResourceMember
            { CompanyId = Company, BranchId = Branch, ResourceId = row.Id, AccountId = member }));
        await SaveAsync(row.Id, id.HasValue ? "dedet.recurso_editar" : "dedet.recurso_cadastrar", null, ct);
        return row.Id;
    }

    public async Task SetResourceActiveAsync(Guid id, PestActivation input, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindResourceAsync(id, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Active == input.Active) return;
        if (!input.Active) await RequireFreeResourceAsync(id, ct);
        row.Active = input.Active;
        row.Version++;
        await SaveAsync(id, "dedet.recurso_situacao", input.Active ? "Restaurado" : "Arquivado", ct);
    }

    private async Task<PestFieldResource> FindResourceAsync(Guid id, CancellationToken ct) =>
        await Resources.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();

    private async Task RequireFreeResourceAsync(Guid id, CancellationToken ct)
    {
        if (await Routes.AnyAsync(route => route.Status == Planned && (route.TeamId == id || route.VehicleId == id), ct))
            throw new InvalidData("Conclua, ajuste ou cancele os roteiros programados que usam este recurso.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task SaveAsync(Guid id, string action, string? detail, CancellationToken ct)
    {
        audit.Log(id, action, detail: detail);
        await db.SaveChangesAsync(ct);
    }

    private async Task<PestHistory[]> HistoryAsync(Guid id, string prefix, CancellationToken ct) =>
        await (from entry in Local(db.Audit).AsNoTracking()
               join author in db.Accounts on entry.ActorId equals author.Id
               where entry.EntityId == id && entry.Action.StartsWith(prefix)
               orderby entry.Created descending, entry.Id descending
               select new PestHistory(entry.Action, author.Name, entry.Created, entry.Detail)).Take(100).ToArrayAsync(ct);

    private static async Task<ushort> NextAsync(IQueryable<int?> current, CancellationToken ct)
    {
        var number = (await current.MaxAsync(ct) ?? 0) + 1;
        if (number > ushort.MaxValue) throw new InvalidData("A sequência da filial chegou ao limite.");
        return (ushort)number;
    }

    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;
}
