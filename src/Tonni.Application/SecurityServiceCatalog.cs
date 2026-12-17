using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityServiceInput(string Name, string? Description, int Version = 0);

public sealed class SecurityServiceCatalog(TonniDb db, Access access, AccessService audit, SecurityOperations security)
{
    public const string Path = "/servicos";
    public const string Title = "Serviços técnicos";

    private IQueryable<SecurityService> Rows => InBranch(db, access.CompanyId, access.BranchId);
    internal static IQueryable<SecurityService> InBranch(TonniDb db, Guid company, Guid branch) =>
        db.SecurityServices.Where(item => item.CompanyId == company && item.BranchId == branch);

    public void Require(bool manage = false) => security.Require(admin: manage);

    public async Task<SecurityService[]> ListAsync(string? search, bool archived, int offset, int count, CancellationToken ct)
    {
        Require();
        var rows = Rows.AsNoTracking().Where(item => item.Active != archived);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var sequence = RecordCode.Parse(term, "SV").GetValueOrDefault();
            rows = rows.Where(item => item.SequenceNumber == sequence || item.Name.Contains(term));
        }
        return await rows.OrderBy(item => item.Name).ThenBy(item => item.SequenceNumber).Skip(offset).Take(count).ToArrayAsync(ct);
    }

    public async Task<SecurityService[]> ChoicesAsync(Guid[] retained, CancellationToken ct)
    {
        Require();
        return await Rows.AsNoTracking().Where(item => item.Active || retained.Contains(item.Id))
            .OrderBy(item => item.Name).ThenBy(item => item.SequenceNumber).ToArrayAsync(ct);
    }

    public async Task<SecurityService> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Rows.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<Guid> SaveAsync(Guid? id, SecurityServiceInput input, CancellationToken ct)
    {
        Require(manage: true);
        await LockAsync(ct);
        var name = CompanyService.Text(input.Name, "Nome do serviço", 150);
        var description = CompanyService.Text(input.Description, "Descrição do serviço", 400, false);
        var row = id is Guid existing ? await FindAsync(existing, ct) : new SecurityService { CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id.HasValue)
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (!row.Active) throw new InvalidData("Restaure o serviço antes de editar.");
            if (row.Name == name && row.Description == description) return row.Id;
        }
        if (await Rows.AnyAsync(item => item.Id != row.Id && item.Name == name, ct))
            throw new InvalidData("Já existe um serviço com esse nome na filial.");
        row.Name = name;
        row.Description = description;
        if (id.HasValue) row.Version++;
        else db.SecurityServices.Add(row);
        audit.Log(row.Id, id.HasValue ? "seguranca.servico_editar" : "seguranca.servico_cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        Require(manage: true);
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "seguranca.servico_restaurar" : "seguranca.servico_arquivar");
        await db.SaveChangesAsync(ct);
    }

    private async Task<SecurityService> FindAsync(Guid id, CancellationToken ct) =>
        await Rows.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }
}
