using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed record SstPpeSheetSelection(Guid? Site, Guid? Project, Guid[]? Workers, bool IncludeTransferred);
internal sealed record SstPpeProjectLink(Guid Id, string Label);

public sealed partial class SstPpe
{
    private const int SheetLinkedWorkerLimit = 1000;

    public async Task<IReadOnlyList<SstChoice>> ProjectChoicesAsync(bool report, bool includeInactive, CancellationToken ct, Guid? existing = null)
    {
        if (report) RequireReport();
        else Require();
        var query = Local(db.SstProjects).AsNoTracking()
            .Where(row => report ? row.Status != SstRelationships.Proposal : row.Status == SstRelationships.Current || row.Id == existing);
        if (report && !includeInactive)
        {
            query = query.Where(row => Local(db.ClientUnits).Any(unit => unit.Id == row.ClientUnitId && unit.Active)
                && (!row.EstablishmentId.HasValue || Local(db.SstEstablishments).Any(site => site.Id == row.EstablishmentId && site.Active)));
        }
        var choices = await (from project in query
                             join unit in Local(db.ClientUnits) on project.ClientUnitId equals unit.Id
                             join client in db.Clients on unit.ClientId equals client.Id
                             join site in Local(db.SstEstablishments) on project.EstablishmentId equals site.Id into sites
                             from site in sites.DefaultIfEmpty()
                             orderby project.Name, project.Number
                             select new { project.Id, project.Number, project.Name, Employer = client.Name, Site = site == null ? null : site.Name,
                                 project.EstablishmentId }).ToArrayAsync(ct);
        return choices.Select(row => new SstChoice(row.Id,
            $"{ProjectLabel(row.Number, row.Name)} · {row.Employer}{(row.Site is null ? "" : $" · {row.Site}")}", row.EstablishmentId)).ToArray();
    }

    private async Task<SstPpeProjectLink?> DeliveryProjectAsync(Guid? selected, SstEstablishment site, Guid worker, DateOnly day,
        SstPpeDelivery? draft, CancellationToken ct)
    {
        if (selected is null || selected == Guid.Empty) return null;
        if (draft is not null && draft.ProjectId == selected && draft.WorkerId == worker && draft.EstablishmentId == site.Id && draft.DeliveredOn == day
            && draft.ProjectLabel is { } retained)
            return new(selected.Value, retained);
        var project = await Local(db.SstProjects).AsNoTracking().Where(row => row.Id == selected &&
            row.ClientUnitId == site.ClientUnitId && (row.EstablishmentId == null || row.EstablishmentId == site.Id)
            && row.Status == SstRelationships.Current && row.StartsOn <= day && (row.EndsOn == null || row.EndsOn >= day))
            .Select(row => new { row.Id, row.Number, row.Name }).SingleOrDefaultAsync(ct);
        if (project is null) throw new InvalidData("Selecione um projeto do empregador e do estabelecimento com vigência na data da entrega.");
        return new(project.Id, ProjectLabel(project.Number, project.Name));
    }

    private static string ProjectLabel(ushort number, string name) => $"{RecordCode.Format(number, "CS")} · {name}";

    internal async Task<SstPpeSheetSelection> ResolveSheetAsync(SstPpeSheet scope, CancellationToken ct)
    {
        RequireReport();
        ValidateSheetScope(scope);
        var project = await SheetProjectAsync(scope.Project, scope.Establishment, scope.Inactivity.EmployersAndSites, ct);
        if (!scope.OtherProjects)
            return new(scope.Establishment, project?.Id, scope.All ? null : scope.Workers, false);

        var workforce = SheetWorkforce(project, scope.Establishment, scope.Inactivity);
        var anchors = scope.Workers.Distinct().ToArray();
        if (!scope.All) workforce = workforce.Where(row => anchors.Contains(row.Id));
        var selected = await workforce.Select(row => row.Id).Take(SheetLinkedWorkerLimit + 1).ToArrayAsync(ct);
        if (!scope.All && selected.Length != anchors.Length)
            throw new InvalidData("Selecione trabalhadores do projeto ou estabelecimento de origem.");
        return new(null, null, await ExpandWorkersAsync(selected, ct), true);
    }

    private async Task<Guid[]> ExpandWorkersAsync(Guid[] selected, CancellationToken ct)
    {
        if (selected.Length > SheetLinkedWorkerLimit) throw TooManyLinkedWorkers();
        var visited = selected.ToHashSet();
        var next = selected;
        var transfers = Local(db.SstWorkerTransferItems).AsNoTracking();
        while (next.Length > 0)
        {
            var edges = await transfers.Where(row => next.Contains(row.SourceWorkerId) || next.Contains(row.DestinationWorkerId))
                .Select(row => new { row.SourceWorkerId, row.DestinationWorkerId }).ToArrayAsync(ct);
            next = edges.SelectMany(row => new[] { row.SourceWorkerId, row.DestinationWorkerId }).Where(visited.Add).ToArray();
            if (visited.Count > SheetLinkedWorkerLimit) throw TooManyLinkedWorkers();
        }
        return [.. visited];
    }

    private static InvalidData TooManyLinkedWorkers() =>
        new("Reduza a seleção. A consulta de histórico aceita até 1.000 vínculos de trabalhadores.");

    private async Task<SstProject?> SheetProjectAsync(Guid? project, Guid? site, bool includeInactive, CancellationToken ct)
    {
        if (!project.HasValue) return null;
        var row = await Local(db.SstProjects).AsNoTracking().SingleOrDefaultAsync(item => item.Id == project
            && item.Status != SstRelationships.Proposal, ct);
        if (row is null) throw new InvalidData("Selecione um projeto da filial.");
        if (!includeInactive && (!await Local(db.ClientUnits).AnyAsync(unit => unit.Id == row.ClientUnitId && unit.Active, ct)
            || row.EstablishmentId is Guid bound && !await Local(db.SstEstablishments).AnyAsync(item => item.Id == bound && item.Active, ct)))
            throw new InvalidData("Inclua empregadores e estabelecimentos inativos para consultar este projeto.");
        if (site.HasValue && (row.EstablishmentId.HasValue && site != row.EstablishmentId
            || !await Local(db.SstEstablishments).AnyAsync(item => item.Id == site && item.ClientUnitId == row.ClientUnitId
                && (includeInactive || item.Active), ct)))
            throw new InvalidData("Selecione um estabelecimento do projeto informado.");
        return row;
    }

    private IQueryable<CatalogItem> SheetWorkforce(SstProject? project, Guid? site, SstPpeInactivity inactivity)
    {
        var sites = Local(db.SstEstablishments).AsNoTracking();
        if (site is Guid selected) sites = sites.Where(row => row.Id == selected);
        if (project is not null)
        {
            var employer = project.ClientUnitId;
            sites = sites.Where(row => row.ClientUnitId == employer);
            if (project.EstablishmentId is Guid bound) sites = sites.Where(row => row.Id == bound);
        }
        if (!inactivity.EmployersAndSites)
            sites = sites.Where(row => row.Active && Local(db.ClientUnits).Any(unit => unit.Id == row.ClientUnitId && unit.Active));
        var workers = from person in Local(db.SstWorkers).AsNoTracking()
                      join siteRow in sites on person.EstablishmentId equals siteRow.Id
                      join item in Local(db.Catalog).AsNoTracking() on person.Id equals item.Id
                      where inactivity.Workers || item.Active
                      select item;
        if (project is null) return workers;
        var id = project.Id;
        return workers.Where(item => Local(db.SstPpeDeliveries).Any(row =>
            row.ProjectId == id && row.WorkerId == item.Id && row.ConfirmedAt != null));
    }
}
