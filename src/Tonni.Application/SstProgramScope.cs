using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstProgramSiteOption(Guid Id, string Name, Guid Employer, string EmployerName, string? EmployerGroup);
public sealed record SstProgramScopeChoices(IReadOnlyList<SstProgramSiteOption> Sites, IReadOnlyList<SstChoice> Groups,
    IReadOnlyList<SstChoice> ExternalEnvironments);
public sealed record SstProgramGroupSnapshot(Guid Id, string Code, string Name, string Environment);
public sealed record SstProgramExternalSnapshot(Guid Id, ushort Number, string Name, string Kind, string Address)
{
    public string Code => RecordCode.Format(Number, "AE");
}
public sealed record SstProgramScopeSnapshot(string Label, SstProgramExternalSnapshot? ExternalEnvironment, IReadOnlyList<SstProgramGroupSnapshot> Groups);

public sealed partial class SstPrevention
{
    public const string ProgramRiskMatrix = "Padrão Tonni 3 × 3";

    private sealed record ProgramScope(Guid SiteId, Guid Employer, Guid? GroupId, SstProgramExternalSnapshot? External)
    {
        public bool EntireSite => !GroupId.HasValue && External is null;
    }

    public async Task<SstProgramScopeChoices> ProgramScopeChoicesAsync(Guid? currentSite, Guid? currentGroup, Guid? currentExternal, CancellationToken ct)
    {
        Require(Programs);
        var sites = await (from site in Local(db.SstEstablishments).AsNoTracking()
                           join affiliation in Local(db.ClientUnits) on site.ClientUnitId equals affiliation.Id
                           join employer in db.Clients on affiliation.ClientId equals employer.Id
                           where site.Id == currentSite || site.Active && affiliation.Active
                           orderby employer.Name, site.Name, site.Id
                           select new SstProgramSiteOption(site.Id, site.Name, affiliation.Id, employer.Name, affiliation.EmployerGroup)).ToArrayAsync(ct);
        var groups = await Groups().Where(row => row.Active || row.Id == currentGroup)
            .OrderBy(row => row.Group).ThenBy(row => row.Id).Select(row => new SstChoice(row.Id, row.Group, row.EstablishmentId)).ToArrayAsync(ct);
        var siteIds = sites.Select(site => site.Id).ToArray();
        var external = await Local(db.SstExternalEnvironments).AsNoTracking()
            .Where(row => row.Id == currentExternal || row.Active && siteIds.Contains(row.EstablishmentId))
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => new SstChoice(row.Id, row.Name, row.EstablishmentId)).ToArrayAsync(ct);
        return new(sites, groups, external);
    }

    private async Task<ProgramScope> ResolveProgramScopeAsync(Guid? siteId, Guid? groupId, Guid? externalId, CancellationToken ct)
    {
        if (groupId.HasValue && externalId.HasValue) throw new InvalidData("Escolha um grupo de exposição ou um ambiente externo para o recorte.");
        if (groupId.HasValue)
        {
            var group = await ActiveGroupAsync(groupId, ct);
            if (siteId.HasValue && siteId != group.EstablishmentId)
                throw new InvalidData("Selecione um grupo de exposição deste estabelecimento.");
            return new(group.EstablishmentId, group.ClientUnitId, group.Id, null);
        }
        var site = await (from establishment in Local(db.SstEstablishments).AsNoTracking()
                          join affiliation in Local(db.ClientUnits) on establishment.ClientUnitId equals affiliation.Id
                          where establishment.Id == siteId && establishment.Active && affiliation.Active
                          select new { establishment.Id, establishment.ClientUnitId }).SingleOrDefaultAsync(ct)
            ?? throw new InvalidData("Selecione um estabelecimento ativo desta filial.");
        SstProgramExternalSnapshot? external = null;
        if (externalId is Guid id)
            external = await Local(db.SstExternalEnvironments).AsNoTracking()
                .Where(row => row.Id == id && row.EstablishmentId == site.Id && row.Active)
                .Select(row => new SstProgramExternalSnapshot(row.Id, row.SequenceNumber, row.Name, row.Kind, row.Address)).SingleOrDefaultAsync(ct)
                ?? throw new InvalidData("Selecione um ambiente externo ativo deste estabelecimento.");
        return new(site.Id, site.ClientUnitId, null, external);
    }

    private IQueryable<SstGroup> ProgramGroups(ProgramScope scope)
    {
        var externalId = scope.External?.Id;
        return Local(db.SstGroups).AsNoTracking().Where(row => row.EstablishmentId == scope.SiteId && row.Active
            && (!scope.GroupId.HasValue || row.Id == scope.GroupId)
            && (!externalId.HasValue || row.ExternalEnvironmentId == externalId));
    }

    private Task<bool> HasProgramRisksAsync(ProgramScope scope, Guid[] excluded, CancellationToken ct)
    {
        var groups = ProgramGroups(scope);
        return Local(db.SstRisks).AnyAsync(risk => risk.EstablishmentId == scope.SiteId && !excluded.Contains(risk.Id)
            && risk.Active && groups.Any(row => row.Id == risk.GroupId), ct);
    }

    private async Task CheckProgramRiskArchiveAsync(SstRisk risk, Guid[] excluded, CancellationToken ct)
    {
        var external = await Local(db.SstGroups).Where(group => group.Id == risk.GroupId).Select(group => group.ExternalEnvironmentId).SingleAsync(ct);
        var programs = await Local(db.SstRiskPrograms).Where(program => program.EstablishmentId == risk.EstablishmentId && program.Active
            && (program.GroupId == risk.GroupId || program.GroupId == null && (program.ExternalEnvironmentId == null || program.ExternalEnvironmentId == external)))
            .Select(program => new { program.EstablishmentId, program.GroupId, program.ExternalEnvironmentId }).Distinct().ToArrayAsync(ct);
        foreach (var program in programs)
        {
            var scope = await ResolveProgramScopeAsync(program.EstablishmentId, program.GroupId, program.ExternalEnvironmentId, ct);
            if (!await HasProgramRisksAsync(scope, excluded, ct))
                throw new InvalidData("O PGR ativo precisa de pelo menos um risco no inventário do recorte.");
        }
    }

    private async Task<int> ProgramWorkerCountAsync(ProgramScope scope, CancellationToken ct)
    {
        var groups = ProgramGroups(scope);
        var assignments = Local(db.SstGroupWorkers);
        return await (from person in Local(db.SstWorkers)
                      join worker in Local(db.Catalog) on person.Id equals worker.Id
                      where person.EstablishmentId == scope.SiteId && worker.Active
                          && (scope.EntireSite || assignments.Any(link => link.WorkerId == person.Id && groups.Any(exposure => exposure.Id == link.GroupId)))
                      select person.Id).CountAsync(ct);
    }
}
