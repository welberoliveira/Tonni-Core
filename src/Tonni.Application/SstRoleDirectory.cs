using Microsoft.EntityFrameworkCore;

namespace Tonni.Application;

public sealed record SstRoleDirectoryFilter(string? Search, Guid? Parent, string? Establishment, string? Cbo, string? Name,
    string? State, string? Order, int? Page, int? Size);

public sealed partial class SstStructure
{
    public async Task<SstDirectoryPage<SstRoleDirectoryFilter, SstStructureRow>> RoleDirectoryAsync(
        SstRoleDirectoryFilter input, CancellationToken ct)
    {
        Require(Roles);
        var filter = input with
        {
            Search = CompanyService.Text(input.Search, "Busca", 150, false),
            Establishment = CompanyService.Text(input.Establishment, "Estabelecimento", 150, false),
            Cbo = CompanyService.Text(input.Cbo, "CBO", 12, false),
            Name = CompanyService.Text(input.Name, "Função", 120, false),
            State = input.State ?? "ativos",
            Order = input.Order ?? "nome"
        };
        var size = SstDirectoryPagination.Size(filter.Size);
        var rows = RoleRows(includeWorkerCount: true);
        rows = filter.State switch
        {
            "ativos" => rows.Where(row => row.Active),
            "arquivados" => rows.Where(row => !row.Active),
            "todos" => rows,
            _ => throw new InvalidData("Selecione uma situação de função.")
        };
        if (filter.Parent.HasValue) rows = rows.Where(row => row.Form.Parent == filter.Parent);
        if (filter.Search is { Length: > 0 } search)
            rows = rows.Where(row => row.Title.Contains(search) || row.Context.Contains(search) || row.Form.Cbo!.Contains(search));
        if (filter.Establishment is { Length: > 0 } establishment)
            rows = rows.Where(row => row.EstablishmentName!.Contains(establishment));
        if (filter.Name is { Length: > 0 } name) rows = rows.Where(row => row.Title.Contains(name));
        if (filter.Cbo is { Length: > 0 } cbo)
        {
            var code = CompanyService.RegistrationTerm(cbo) ?? throw new InvalidData("Informe um CBO válido para a busca.");
            rows = rows.Where(row => row.Form.Cbo!.Replace("-", "").Replace(".", "").Replace("/", "").Replace(" ", "").Contains(code));
        }

        var sorted = filter.Order switch
        {
            "nome" => rows.OrderBy(row => row.Title),
            "-nome" => rows.OrderByDescending(row => row.Title),
            "estabelecimento" => rows.OrderBy(row => row.EstablishmentName).ThenBy(row => row.Title),
            "-estabelecimento" => rows.OrderByDescending(row => row.EstablishmentName).ThenBy(row => row.Title),
            "cbo" => rows.OrderBy(row => row.Form.Cbo).ThenBy(row => row.Title),
            "-cbo" => rows.OrderByDescending(row => row.Form.Cbo).ThenBy(row => row.Title),
            _ => throw new InvalidData("Selecione uma ordenação de funções.")
        };
        var total = await rows.CountAsync(ct);
        var page = Math.Clamp(filter.Page ?? 1, 1, SstDirectoryPagination.Pages(total, size));
        var selected = await sorted.ThenBy(row => row.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        await ReadAuditAsync(Branch, "sst.estrutura_listar", Roles, ct);
        return new(filter, page, size, total, selected);
    }

    public async Task<IReadOnlyList<SstChoice>> RoleDirectorySitesAsync(CancellationToken ct)
    {
        Require(Roles);
        return await (from establishment in Local(db.SstEstablishments).AsNoTracking()
                      join unit in Local(db.ClientUnits) on establishment.ClientUnitId equals unit.Id
                      join employer in db.Clients on unit.ClientId equals employer.Id
                      where establishment.Active && unit.Active || Local(db.SstRoles).Any(role => role.EstablishmentId == establishment.Id)
                      orderby establishment.Name, employer.Name, establishment.Id
                      select new SstChoice(establishment.Id, establishment.Name + " · " + employer.Name, null)).ToArrayAsync(ct);
    }

    public async Task<SstChoice> WorkerRoleOptionAsync(Guid id, Guid? establishment, CancellationToken ct)
    {
        Require(Workers);
        return await Local(db.SstRoles).AsNoTracking()
            .Where(role => role.Id == id && (establishment == null || role.EstablishmentId == establishment))
            .Select(role => new SstChoice(role.Id, role.Name + " · " + role.Sector, role.EstablishmentId)).SingleOrDefaultAsync(ct)
            ?? throw new MissingRecord();
    }

    private IQueryable<SstStructureRow> RoleRows(bool includeWorkerCount = false)
    {
        var workers = Rows(Workers).Where(worker => worker.Active);
        return from role in Local(db.SstRoles).AsNoTracking()
               join establishment in Local(db.SstEstablishments) on role.EstablishmentId equals establishment.Id
               select new SstStructureRow
               {
                   Id = role.Id, Title = role.Name, Context = establishment.Name + " · " + role.Sector, Active = role.Active,
                   EstablishmentName = includeWorkerCount ? establishment.Name : null,
                   ActiveWorkerCount = includeWorkerCount
                       ? workers.Count(worker => worker.Form.Role == role.Id && worker.Form.Parent == role.EstablishmentId) : (int?)null,
                   Form = new SstStructureInput
                   {
                       Parent = role.EstablishmentId, Name = role.Name, Sector = role.Sector, Cbo = role.Cbo,
                       Notes = role.Description, Version = role.Version
                   }
               };
    }
}
