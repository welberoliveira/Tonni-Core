using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstOccupationalFilter(string? Group, Guid? Employer, Guid? Site, Guid? ExternalEnvironment);
public sealed record SstOccupationalOptions(IReadOnlyList<string> Groups, IReadOnlyList<SstChoice> Employers, IReadOnlyList<SstChoice> Sites,
    IReadOnlyList<SstChoice> ExternalEnvironments);
public sealed record SstOccupationalWorker(Guid Id, Guid RoleId, string Name, string Registration);
public sealed record SstOccupationalRole(Guid Id, string Sector, string Name, string Cbo, IReadOnlyList<SstOccupationalWorker> Workers);
public sealed record SstOccupationalRisk(Guid Id, string Code, string Name, string Category);
public sealed record SstOccupationalGroup(Guid Id, string Code, string Name, string Environment, SstChoice? ExternalEnvironment,
    IReadOnlyList<SstOccupationalRole> Roles, IReadOnlyList<SstOccupationalRisk> Risks);
public sealed record SstOccupationalView(SstChoice Employer, SstChoice Site, string? EmployerGroup, SstChoice? ExternalEnvironment,
    IReadOnlyList<SstOccupationalGroup> Groups, IReadOnlyList<SstOccupationalRole> UnassignedRoles)
{
    public int WorkerCount => Groups.SelectMany(group => group.Roles).Concat(UnassignedRoles)
        .SelectMany(role => role.Workers).DistinctBy(worker => worker.Id).Count();
    public int RiskCount => Groups.Sum(group => group.Risks.Count);
}

public sealed partial class SstStructure
{
    public const string TreePath = "/estrutura-ocupacional/arvore";
    public const string MapPath = "/estrutura-ocupacional/mapa";
    public bool MayExportOccupationalStructure => access.Unit.Can(Permission.Reports);

    public async Task<SstOccupationalOptions> OccupationalOptionsAsync(SstOccupationalFilter filter, CancellationToken ct)
    {
        Require();
        var groupName = CompanyService.Text(filter.Group, "Grupo do empregador", 100, false);
        var employers = Employers();
        var groups = await employers.Where(row => row.EmployerGroup != null && row.EmployerGroup != "")
            .Select(row => row.EmployerGroup!).Distinct().OrderBy(name => name).ToArrayAsync(ct);
        var choices = await (from affiliation in employers
                             join employer in db.Clients on affiliation.ClientId equals employer.Id
                             where groupName == "" || affiliation.EmployerGroup == groupName
                             orderby employer.Name, affiliation.Id
                             select new SstChoice(affiliation.Id, employer.Name, null)).ToArrayAsync(ct);
        if (!filter.Employer.HasValue)
        {
            if (filter.Site.HasValue || filter.ExternalEnvironment.HasValue) throw new InvalidData("Selecione o empregador primeiro.");
            return new(groups, choices, [], []);
        }
        if (!choices.Any(item => item.Id == filter.Employer.Value)) throw new MissingRecord();
        var sites = await Sites(filter).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new SstChoice(row.Id, row.Name, null)).ToArrayAsync(ct);
        if (!filter.Site.HasValue)
        {
            if (filter.ExternalEnvironment.HasValue) throw new InvalidData("Selecione o estabelecimento primeiro.");
            return new(groups, choices, sites, []);
        }
        if (!sites.Any(item => item.Id == filter.Site.Value)) throw new MissingRecord();
        var external = await ExternalEnvironmentChoicesAsync(filter.Site, ct);
        if (filter.ExternalEnvironment is Guid externalId && !external.Any(item => item.Id == externalId)) throw new MissingRecord();
        return new(groups, choices, sites, external);
    }

    public async Task<SstOccupationalView> OccupationalViewAsync(SstOccupationalFilter filter, bool export, CancellationToken ct)
    {
        Require();
        if (export) access.Require(Permission.Reports);
        if (!filter.Employer.HasValue || filter.Site is not Guid siteId)
            throw new InvalidData("Selecione um empregador e um estabelecimento.");
        var groupName = CompanyService.Text(filter.Group, "Grupo do empregador", 100, false);
        var site = await (from establishment in Sites(filter).Where(row => row.Id == siteId)
                          join affiliation in Employers() on establishment.ClientUnitId equals affiliation.Id
                          join employer in db.Clients on affiliation.ClientId equals employer.Id
                          where groupName == "" || affiliation.EmployerGroup == groupName
                          select new { establishment.Name, EmployerId = affiliation.Id, Employer = employer.Name, affiliation.EmployerGroup })
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var external = (await ExternalEnvironmentChoicesAsync(siteId, ct)).ToDictionary(row => row.Id);
        SstChoice? selectedExternal = null;
        if (filter.ExternalEnvironment is Guid externalId && !external.TryGetValue(externalId, out selectedExternal)) throw new MissingRecord();

        var groups = await Local(db.SstGroups).AsNoTracking().Where(row => row.EstablishmentId == siteId && row.Active
                && (!filter.ExternalEnvironment.HasValue || row.ExternalEnvironmentId == filter.ExternalEnvironment))
            .OrderBy(row => row.Name).ThenBy(row => row.Id).ToArrayAsync(ct);
        var selectedGroups = groups.Select(row => row.Id).ToArray();
        var roles = await Local(db.SstRoles).AsNoTracking().Where(row => row.EstablishmentId == siteId && row.Active)
            .OrderBy(row => row.Sector).ThenBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new SstOccupationalRole(row.Id, row.Sector, row.Name, row.Cbo, Array.Empty<SstOccupationalWorker>())).ToArrayAsync(ct);
        var workers = await (from person in Local(db.SstWorkers).AsNoTracking()
                             join item in Local(db.Catalog) on person.Id equals item.Id
                             where person.EstablishmentId == siteId && item.Active
                             orderby item.Name, item.Id
                             select new SstOccupationalWorker(person.Id, person.RoleId, item.Name, item.Code)).ToArrayAsync(ct);
        var roleLinks = (await Local(db.SstGroupRoles).AsNoTracking()
            .Where(row => row.EstablishmentId == siteId && selectedGroups.Contains(row.GroupId)).ToListAsync(ct)).ToLookup(row => row.GroupId, row => row.RoleId);
        var allocations = (await Local(db.SstGroupWorkers).AsNoTracking()
            .Where(row => row.EstablishmentId == siteId && selectedGroups.Contains(row.GroupId)).ToListAsync(ct)).ToLookup(row => row.GroupId, row => row.WorkerId);
        var risks = (await Local(db.SstRisks).AsNoTracking().Where(row => row.EstablishmentId == siteId && row.Active && selectedGroups.Contains(row.GroupId))
            .OrderBy(row => row.Hazard).ThenBy(row => row.Id)
            .Select(row => new { row.GroupId, row.Id, row.Number, row.Hazard, row.Category }).ToArrayAsync(ct))
            .ToLookup(row => row.GroupId, row => new SstOccupationalRisk(row.Id, RecordCode.Format(row.Number, "RI"), row.Hazard, row.Category));

        var workersByRole = workers.ToLookup(worker => worker.RoleId);
        var grouped = groups.Select(row =>
        {
            var includedRoles = roleLinks[row.Id].ToHashSet();
            var allocated = allocations[row.Id].ToHashSet();
            return new SstOccupationalGroup(row.Id, RecordCode.Format(row.SequenceNumber, "GH"), row.Name, row.Environment,
                row.ExternalEnvironmentId is Guid id ? external.GetValueOrDefault(id) : null,
                roles.Where(role => includedRoles.Contains(role.Id)).Select(role => role with
                {
                    Workers = workersByRole[role.Id].Where(worker => allocated.Contains(worker.Id)).ToArray()
                }).ToArray(), risks[row.Id].ToArray());
        }).ToArray();

        var unassigned = new List<SstOccupationalRole>();
        if (!filter.ExternalEnvironment.HasValue)
        {
            var included = grouped.SelectMany(row => row.Roles).Select(role => role.Id).ToHashSet();
            var allocated = grouped.SelectMany(row => row.Roles).SelectMany(role => role.Workers).Select(worker => worker.Id).ToHashSet();
            foreach (var role in roles)
            {
                var unallocated = workersByRole[role.Id].Where(worker => !allocated.Contains(worker.Id)).ToArray();
                if (!included.Contains(role.Id) || unallocated.Length > 0) unassigned.Add(role with { Workers = unallocated });
            }
        }
        await ReadAuditAsync(siteId, export ? "sst.estrutura_exportar" : "sst.estrutura_visualizar", "estrutura ocupacional", ct);
        return new(new(site.EmployerId, site.Employer), new(siteId, site.Name), site.EmployerGroup, selectedExternal, grouped, unassigned);
    }

    public async Task<IReadOnlyList<SstChoice>> ExternalEnvironmentChoicesAsync(Guid? establishment, CancellationToken ct)
    {
        Require();
        return await (from external in Local(db.SstExternalEnvironments).AsNoTracking()
                      join site in Local(db.SstEstablishments) on external.EstablishmentId equals site.Id
                      join affiliation in Employers() on site.ClientUnitId equals affiliation.Id
                      where external.Active && site.Active && (!establishment.HasValue || site.Id == establishment)
                      orderby external.Name, external.Id
                      select new SstChoice(external.Id, external.Name, external.EstablishmentId)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<SstStructureRow>> ExportExternalEnvironmentsAsync(Guid? site, string? search, bool archived,
        Guid[]? selected, CancellationToken ct)
    {
        Require(ExternalEnvironments);
        access.Require(Permission.Reports);
        var rows = SearchRows(Rows(ExternalEnvironments).Where(row => row.Active != archived), ExternalEnvironments, search, site);
        var ids = selected?.Distinct().ToArray() ?? [];
        if (ids.Length > 0) rows = rows.Where(row => ids.Contains(row.Id));
        var result = await rows.OrderBy(row => row.Title).ThenBy(row => row.Id).Take(5001).ToArrayAsync(ct);
        if (ids.Length > 0 && result.Length != ids.Length) throw new MissingRecord();
        if (result.Length > 5000) throw new InvalidData("Refine a consulta para exportar até 5.000 ambientes externos.");
        await ReadAuditAsync(site ?? Branch, "sst.estrutura_exportar", ExternalEnvironments, ct);
        return result;
    }

    private async Task<Guid> SaveExternalEnvironmentAsync(Guid? id, SstStructureInput input, CancellationToken ct)
    {
        var site = await ActiveEstablishmentAsync(input.Parent, ct);
        var kind = CompanyService.Text(input.ExternalKind, "Tipo de ambiente", 25);
        if (!ExternalKinds.Contains(kind)) throw new InvalidData("Selecione um tipo de ambiente externo.");
        var name = CompanyService.Text(input.Name, "Ambiente externo", 150);
        var address = CompanyService.Text(input.Address, "Endereço", 250, false);
        var notes = CompanyService.Text(input.Notes, "Observações", 1000, false);
        var row = id.HasValue ? await FindAsync(db.SstExternalEnvironments, id.Value, ct)
            : new SstExternalEnvironment { CompanyId = Company, BranchId = Branch, EstablishmentId = site.Id };
        if (id.HasValue)
        {
            CheckEdit(row.Active, row.Version, input.Version);
            RequireSameParent(row.EstablishmentId, site.Id);
            row.Version++;
        }
        else db.SstExternalEnvironments.Add(row);
        row.Name = name;
        row.Kind = kind;
        row.Address = address;
        row.Notes = notes;
        return row.Id;
    }

    private IQueryable<ClientUnit> Employers() => Local(db.ClientUnits).AsNoTracking().Where(row => row.Active);
    private IQueryable<SstEstablishment> Sites(SstOccupationalFilter filter) =>
        Local(db.SstEstablishments).AsNoTracking().Where(row => row.Active && row.ClientUnitId == filter.Employer);
}
