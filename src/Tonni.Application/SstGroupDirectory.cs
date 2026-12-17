using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstGroupDirectoryFilter(string? Search, Guid? Parent, string? Name, string? Environment,
    string? Role, string? Project, bool Archived, string? Order, int? Page, int? Size);
public sealed record SstGroupDirectoryRow(Guid Id, string Name, ushort Number, Guid SiteId, string Site, Guid EmployerUnit,
    string Environment, string? Additional, string? External, int Workers, int Roles, IReadOnlyList<string>? Projects = null)
{
    public string Code => RecordCode.Format(Number, "GH");
}

public sealed partial class SstStructure
{
    public async Task<SstDirectoryPage<SstGroupDirectoryFilter, SstGroupDirectoryRow>> GroupDirectoryAsync(
        SstGroupDirectoryFilter input, CancellationToken ct)
    {
        Require(Groups);
        var filter = input with
        {
            Search = CompanyService.Text(input.Search, "Busca", 150, false),
            Name = CompanyService.Text(input.Name, "Nome do grupo", 150, false),
            Environment = CompanyService.Text(input.Environment, "Ambiente", 150, false),
            Role = CompanyService.Text(input.Role, "Função ou setor", 120, false),
            Project = CompanyService.Text(input.Project, "Projeto", 150, false),
            Order = input.Order ?? "nome"
        };
        var size = SstDirectoryPagination.Size(filter.Size);
        var roleLinks = Local(db.SstGroupRoles).AsNoTracking();
        var projects = Local(db.SstProjects).AsNoTracking();
        var query = from exposure in Local(db.SstGroups).AsNoTracking()
                    join site in Local(db.SstEstablishments).AsNoTracking() on exposure.EstablishmentId equals site.Id
                    join external in Local(db.SstExternalEnvironments).AsNoTracking() on exposure.ExternalEnvironmentId equals (Guid?)external.Id into environments
                    from external in environments.DefaultIfEmpty()
                    where exposure.Active != filter.Archived && (!filter.Parent.HasValue || site.Id == filter.Parent)
                    select new { Group = exposure, Site = site, External = external == null ? null : external.Name };
        if (filter.Name is { Length: > 0 } name) query = query.Where(row => row.Group.Name.Contains(name));
        if (filter.Search is { Length: > 0 } search)
        {
            var number = RecordCode.Parse(search, "GH");
            query = query.Where(row => row.Group.Name.Contains(search) || row.Site.Name.Contains(search)
                || row.Group.Environment.Contains(search) || row.Group.AdditionalEnvironments!.Contains(search)
                || row.External!.Contains(search) || number.HasValue && row.Group.SequenceNumber == number);
        }
        if (filter.Environment is { Length: > 0 } environment) query = query.Where(row => row.Group.Environment.Contains(environment)
            || row.Group.AdditionalEnvironments!.Contains(environment) || row.External!.Contains(environment));
        if (filter.Role is { Length: > 0 } roleName)
        {
            var matching = from link in roleLinks join role in Local(db.SstRoles).AsNoTracking() on link.RoleId equals role.Id
                           where role.Active && (role.Name.Contains(roleName) || role.Sector.Contains(roleName)) select link.GroupId;
            query = query.Where(row => matching.Contains(row.Group.Id));
        }
        if (filter.Project is { Length: > 0 } projectName) query = query.Where(row => projects.Any(project => project.ClientUnitId == row.Site.ClientUnitId
            && (project.EstablishmentId == null || project.EstablishmentId == row.Site.Id) && project.Name.Contains(projectName)));
        var ordered = filter.Order switch
        {
            "nome" => query.OrderBy(row => row.Group.Name),
            "-nome" => query.OrderByDescending(row => row.Group.Name),
            "estabelecimento" => query.OrderBy(row => row.Site.Name).ThenBy(row => row.Group.Name),
            "-estabelecimento" => query.OrderByDescending(row => row.Site.Name).ThenBy(row => row.Group.Name),
            _ => throw new InvalidData("Selecione uma ordenação de GHE.")
        };
        var total = await query.CountAsync(ct);
        var page = Math.Clamp(filter.Page ?? 1, 1, SstDirectoryPagination.Pages(total, size));
        var workers = from link in Local(db.SstGroupWorkers).AsNoTracking()
                      join worker in Local(db.Catalog).AsNoTracking() on link.WorkerId equals worker.Id
                      where worker.Active select link.GroupId;
        var groups = await ordered.ThenBy(row => row.Group.Id).Skip((page - 1) * size).Take(size)
            .Select(row => new SstGroupDirectoryRow(row.Group.Id, row.Group.Name, row.Group.SequenceNumber, row.Site.Id, row.Site.Name,
                row.Site.ClientUnitId, row.Group.Environment, row.Group.AdditionalEnvironments, row.External,
                workers.Count(groupId => groupId == row.Group.Id), roleLinks.Count(link => link.GroupId == row.Group.Id), null)).ToArrayAsync(ct);
        var units = groups.Select(row => row.EmployerUnit).Distinct().ToArray();
        var sites = groups.Select(row => row.SiteId).Distinct().ToArray();
        var available = await projects.Where(project => units.Contains(project.ClientUnitId)
                && (!project.EstablishmentId.HasValue || sites.Contains(project.EstablishmentId.Value)))
            .OrderBy(project => project.Name).ThenBy(project => project.Id)
            .Select(row => new { row.ClientUnitId, row.EstablishmentId, row.Name }).ToArrayAsync(ct);
        var byEmployer = available.ToLookup(row => row.ClientUnitId);
        var items = groups.Select(group => group with { Projects = byEmployer[group.EmployerUnit]
            .Where(row => row.EstablishmentId == null || row.EstablishmentId == group.SiteId).Select(row => row.Name).Distinct().ToArray() }).ToArray();
        await ReadAuditAsync(Branch, "sst.estrutura_listar", Groups, ct);
        return new(filter, page, size, total, items);
    }

    public async Task<IReadOnlyList<SstChoice>> GroupDirectorySitesAsync(CancellationToken ct)
    {
        Require(Groups);
        return await (from site in Local(db.SstEstablishments).AsNoTracking()
                      join unit in Local(db.ClientUnits) on site.ClientUnitId equals unit.Id
                      join employer in db.Clients on unit.ClientId equals employer.Id
                      where site.Active && unit.Active || Local(db.SstGroups).Any(exposure => exposure.EstablishmentId == site.Id)
                      orderby site.Name, employer.Name, site.Id
                      select new SstChoice(site.Id, site.Name + " · " + employer.Name)).ToArrayAsync(ct);
    }
}
