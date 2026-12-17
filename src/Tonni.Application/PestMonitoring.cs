using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestAssetInput(Guid? Client, Guid? Address, Guid? Area, string? Category, string? Name, string? Reference,
    string? Notes, int Version = 0, Guid? Operation = null);
public sealed record PestAssetFilter(Guid? Client = null, Guid? Area = null, string? Category = null, string? Search = null, bool Archived = false);
public sealed record PestChoice(Guid Id, string Name, Guid? Client = null, Guid? Area = null);
public sealed record PestAssetView(PestAsset Record, string Client, string? Address, string? Area)
{
    public string Code => RecordCode.Format(Record.Number, PestMonitoring.AssetPrefix);
}
public sealed record PestAssetPage(IReadOnlyList<PestAssetView> Rows, bool HasNext);
public sealed record PestAssetDetail(PestAssetView Item, IReadOnlyList<PestAssetView> Children, IReadOnlyList<PestHistory> History);
public sealed record PestHistory(string Action, string Author, DateTimeOffset At, string? Detail);
public sealed record PestActivation(bool Active, int Version);

public sealed partial class PestMonitoring(TonniDb db, Access access, AccessService audit, Product product, WorkService work)
{
    public const string AssetPrefix = "MP";
    public const string Area = "Área atendida";
    public const string Point = "Ponto de monitoramento";
    public const string Target = "Praga-alvo";
    public const int PageSize = 25;
    public static IReadOnlyList<string> Categories { get; } = [Area, Point, Target];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;
    public bool MayManage => access.Unit.Administrator;
    public bool MayReport => access.Unit.Can(Permission.Reports);

    public void Require(bool manage = false)
    {
        if (product.Slug != "dedetizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : IBranchRecord => rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<PestAsset> Assets => Local(db.PestAssets);
    private IQueryable<PestInspection> Inspections => Local(db.PestInspections);

    public Task<PestChoice[]> ClientsAsync(CancellationToken ct)
    {
        Require();
        return (from unit in Local(db.ClientUnits).AsNoTracking() join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                where unit.Active orderby client.Name select new PestChoice(unit.Id, client.Name, null, null)).ToArrayAsync(ct);
    }

    public Task<PestChoice[]> AddressesAsync(CancellationToken ct)
    {
        Require();
        return Local(db.ClientAddresses).AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name)
            .Select(row => new PestChoice(row.Id, row.Name, row.ClientUnitId, null)).ToArrayAsync(ct);
    }

    public Task<PestChoice[]> ChoicesAsync(string category, Guid? client, CancellationToken ct)
    {
        Require();
        return (from row in Assets.AsNoTracking()
                join unit in Local(db.ClientUnits) on row.ClientUnitId equals unit.Id
                join customer in db.Clients on unit.ClientId equals customer.Id
                where row.Active && unit.Active && row.Category == category && (!client.HasValue || row.ClientUnitId == client)
                orderby customer.Name, row.Name, row.Number
                select new PestChoice(row.Id, row.Reference + " · " + row.Name + " · " + customer.Name, row.ClientUnitId, row.AreaId)).ToArrayAsync(ct);
    }

    private IQueryable<PestAssetView> AssetViews(IQueryable<PestAsset> assets) => from row in assets.AsNoTracking()
        join unit in Local(db.ClientUnits) on row.ClientUnitId equals unit.Id
        join client in db.Clients on unit.ClientId equals client.Id
        join address in Local(db.ClientAddresses) on row.AddressId equals (Guid?)address.Id into locations
        from address in locations.DefaultIfEmpty()
        join area in Assets on row.AreaId equals (Guid?)area.Id into parents
        from area in parents.DefaultIfEmpty()
        select new PestAssetView(row, client.Name, address == null ? null : address.Name, area == null ? null : area.Name);

    public async Task<PestAssetPage> ListAssetsAsync(PestAssetFilter filter, int page, CancellationToken ct)
    {
        Require();
        var query = from asset in Assets.AsNoTracking()
                    join unit in Local(db.ClientUnits) on asset.ClientUnitId equals unit.Id
                    join client in db.Clients on unit.ClientId equals client.Id
                    where (asset.Active && unit.Active) != filter.Archived
                        && (!filter.Client.HasValue || asset.ClientUnitId == filter.Client)
                        && (!filter.Area.HasValue || asset.AreaId == filter.Area)
                    select new { Asset = asset, Client = client.Name };
        if (!string.IsNullOrEmpty(filter.Category))
        {
            if (!Categories.Contains(filter.Category)) throw new InvalidData("Selecione uma categoria de manejo válida.");
            query = query.Where(row => row.Asset.Category == filter.Category);
        }
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, AssetPrefix);
            query = number.HasValue ? query.Where(item => item.Asset.Number == number) : query.Where(item => item.Asset.Name.Contains(term)
                || item.Asset.Reference.Contains(term) || item.Client.Contains(term));
        }
        var rows = await AssetViews(query.OrderBy(row => row.Asset.Name).ThenBy(row => row.Asset.Number)
            .Skip(Offset(page)).Take(PageSize + 1).Select(row => row.Asset)).ToArrayAsync(ct);
        return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    }

    public async Task<PestAssetDetail> AssetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await AssetViews(Assets.Where(item => item.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var children = row.Record.Category == Area ? await AssetViews(Assets.Where(item => item.AreaId == id && item.Active)
            .OrderBy(item => item.Category).ThenBy(item => item.Name).Take(PageSize)).ToArrayAsync(ct) : [];
        await SaveAuditAsync(id, "dedet.manejo_consultar", ct);
        return new(row, children, await HistoryAsync(id, ["dedet.manejo_cadastrar", "dedet.manejo_editar", "dedet.manejo_situacao"], ct));
    }

    public async Task<Guid> SaveAssetAsync(Guid? id, PestAssetInput input, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var operation = input.Operation is Guid token && token != Guid.Empty ? token : Guid.NewGuid();
        if (!id.HasValue && await Assets.AsNoTracking().Where(row => row.OperationId == operation).Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(ct) is Guid saved) return saved;
        if (input.Client is not Guid customer || !await DbScope.ActiveClientAsync(db, Company, Branch, customer, ct)) throw new InvalidData("Selecione um cliente ativo da filial.");
        if (input.Category is not { } category || !Categories.Contains(category)) throw new InvalidData("Selecione uma categoria de manejo válida.");
        if (category == Area && input.Area.HasValue || category == Point && !input.Area.HasValue) throw new InvalidData("Selecione uma área de origem para o ponto de monitoramento.");
        var address = input.Address;
        if (input.Area is Guid parent)
        {
            var area = await FindAssetAsync(parent, false, ct);
            if (!area.Active || area.Category != Area || area.ClientUnitId != customer || address.HasValue && address != area.AddressId)
                throw new InvalidData("Selecione uma área ativa do mesmo cliente e local.");
            address = area.AddressId;
        }
        if (address.HasValue && !await Local(db.ClientAddresses).AnyAsync(row => row.Id == address && row.ClientUnitId == customer && row.Active, ct))
            throw new InvalidData("Selecione um endereço ativo do cliente indicado.");
        var row = id.HasValue ? await FindAssetAsync(id.Value, true, ct) : new PestAsset
            { CompanyId = Company, BranchId = Branch, ClientUnitId = customer, AddressId = address, AreaId = input.Area, Category = category, OperationId = operation };
        if (id.HasValue)
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (!row.Active) throw new InvalidData("Restaure o cadastro antes de editar.");
            if (row.Category != category || row.ClientUnitId != customer || row.AreaId != input.Area || row.AddressId != address)
                throw new InvalidData("Cliente, local, área de origem e categoria são definidos no cadastro.");
        }
        var reference = CompanyService.Text(input.Reference, "Identificação", 50);
        if (await Assets.AnyAsync(item => item.Id != row.Id && item.Category == category && item.ClientUnitId == customer
            && item.AddressId == address && item.AreaId == input.Area && item.Reference == reference, ct))
            throw new InvalidData("Já existe um cadastro com esta identificação no local e na categoria selecionados.");
        row.Name = CompanyService.Text(input.Name, "Nome", 150);
        row.Reference = reference;
        row.Notes = CompanyService.Text(input.Notes, "Descrição", 1500, false);
        if (id.HasValue) row.Version++;
        else
        {
            row.Number = await NextAsync(Assets.Select(item => (int?)item.Number), ct);
            db.PestAssets.Add(row);
        }
        await SaveAuditAsync(row.Id, id.HasValue ? "dedet.manejo_editar" : "dedet.manejo_cadastrar", ct);
        return row.Id;
    }

    public async Task ActivateAssetAsync(Guid id, PestActivation input, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var row = await FindAssetAsync(id, true, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Active == input.Active) return;
        if (input.Active)
        {
            if (!await DbScope.ActiveClientAsync(db, Company, Branch, row.ClientUnitId, ct)) throw new InvalidData("Restaure o cliente antes de restaurar o cadastro.");
            if (row.AreaId is Guid area && !await Assets.AnyAsync(item => item.Id == area && item.Active, ct))
                throw new InvalidData("Restaure a área de origem primeiro.");
            if (row.AddressId.HasValue && !await Local(db.ClientAddresses).AnyAsync(item => item.Id == row.AddressId && item.Active, ct))
                throw new InvalidData("Restaure o endereço de origem primeiro.");
        }
        else
        {
            if (await Assets.AnyAsync(item => item.AreaId == id && item.Active, ct)) throw new InvalidData("Arquive primeiro os pontos e os alvos ativos desta área.");
            if (await Inspections.AnyAsync(item => item.Status == Draft && (item.AreaId == id || item.PointId == id || item.PestId == id), ct))
                throw new InvalidData("Confirme ou cancele as inspeções em rascunho antes de arquivar o cadastro.");
        }
        row.Active = input.Active;
        row.Version++;
        await SaveAuditAsync(id, "dedet.manejo_situacao", ct, input.Active ? "Restaurado" : "Arquivado");
    }

    private async Task<PestAsset> FindAssetAsync(Guid id, bool tracking, CancellationToken ct)
    {
        var rows = tracking ? Assets : Assets.AsNoTracking();
        return await rows.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    private async Task<PestHistory[]> HistoryAsync(Guid id, string[] actions, CancellationToken ct) => await (from entry in Local(db.Audit).AsNoTracking()
        join author in db.Accounts.AsNoTracking() on entry.ActorId equals author.Id
        where entry.EntityId == id && actions.Contains(entry.Action) orderby entry.Created descending, entry.Id descending
        select new PestHistory(entry.Action, author.Name, entry.Created, entry.Detail)).Take(100).ToArrayAsync(ct);

    private async Task SaveAuditAsync(Guid id, string action, CancellationToken ct, string? detail = null)
    {
        audit.Log(id, action, detail: detail);
        await db.SaveChangesAsync(ct);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;

    private static async Task<ushort> NextAsync(IQueryable<int?> numbers, CancellationToken ct)
    {
        var next = (await numbers.MaxAsync(ct) ?? 0) + 1;
        if (next > ushort.MaxValue) throw new InvalidData("A sequência de manejo chegou ao limite.");
        return (ushort)next;
    }
}
