using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPpeArchiveTarget(SstChoice Worker, SstAgendaSite Site);
public sealed record SstPpeHistoricalSheet(Guid Id, ushort Number, int Revision, string Title, string Worker, string Establishment,
    DateOnly From, DateOnly To)
{
    public string Code => RecordCode.Format(Number, "AD");
    public string FileName => $"Ficha-EPI-{Code}-R{Revision:D3}.pdf";
}

public sealed partial class SstArchive
{
    public async Task<SstPpeArchiveTarget> PpeTargetAsync(Guid worker, CancellationToken ct)
    {
        Require();
        return await (from person in Local(db.SstWorkers).AsNoTracking()
                      join item in Local(db.Catalog) on person.Id equals item.Id
                      join site in Local(db.SstEstablishments) on person.EstablishmentId equals site.Id
                      join unit in Local(db.ClientUnits) on site.ClientUnitId equals unit.Id
                      join client in db.Clients on unit.ClientId equals client.Id
                      where person.Id == worker
                      select new SstPpeArchiveTarget(new(person.Id, item.Code + " · " + item.Name, site.Id),
                          new(site.Id, unit.Id, client.Name, site.Name))).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
    }

    internal async Task<IReadOnlyList<SstChoice>> HistoricalPpeWorkersAsync(SstPpeInactivity inactivity, CancellationToken ct)
    {
        Require();
        var sheets = EligiblePpeSheets(inactivity);
        return await Local(db.Catalog).AsNoTracking().Where(item => sheets.Any(row => row.WorkerId == item.Id))
            .OrderBy(item => item.Name).Select(item => new SstChoice(item.Id, item.Code + " · " + item.Name)).ToArrayAsync(ct);
    }

    internal async Task<IReadOnlyList<SstPpeHistoricalSheet>> HistoricalPpeSheetsAsync(SstPpeSheet filter, SstPpeSheetSelection selection,
        bool download, CancellationToken ct)
    {
        Require();
        var rows = EligiblePpeSheets(filter.Inactivity, selection.IncludeTransferred)
            .Where(row => row.StartsOn <= filter.To && (row.EndsOn ?? row.StartsOn) >= filter.From);
        if (selection.Site.HasValue) rows = rows.Where(row => row.SiteId == selection.Site);
        if (selection.Workers is { } workers) rows = rows.Where(row => row.WorkerId.HasValue && workers.Contains(row.WorkerId.Value));
        var items = await rows.OrderBy(row => row.Worker).ThenBy(row => row.StartsOn).ThenBy(row => row.Number)
            .Select(row => new SstPpeHistoricalSheet(row.Id, row.Number, row.Revision, row.Title, row.Worker, row.Establishment,
                row.StartsOn!.Value, (row.EndsOn ?? row.StartsOn)!.Value)).Take(1001).ToArrayAsync(ct);
        if (items.Length > 1000) throw new InvalidData("Reduza o período ou o número de trabalhadores para consultar as fichas retroativas.");
        await AuditAsync(Branch, download ? "sst.epi_retro_exportar" : "sst.epi_retro_consultar", ct);
        return items;
    }

    private IQueryable<SstArchiveRow> EligiblePpeSheets(SstPpeInactivity inactivity, bool includeTransferred = false)
    {
        var documents = Visible.Where(row => row.Active && row.WorkerId.HasValue && row.EstablishmentId.HasValue);
        if (!inactivity.Workers)
            documents = documents.Where(row => Local(db.Catalog).Any(worker => worker.Id == row.WorkerId && worker.Active)
                || includeTransferred && Local(db.SstWorkerTransferItems).Any(item => item.SourceWorkerId == row.WorkerId));
        if (!inactivity.EmployersAndSites)
            documents = documents.Where(row => Local(db.SstEstablishments).Any(site => site.Id == row.EstablishmentId && site.Active
                && Local(db.ClientUnits).Any(unit => unit.Id == site.ClientUnitId && unit.Active)));
        return Rows(documents).Where(row => row.Category == HistoricalPpe && row.StartsOn.HasValue);
    }
}
