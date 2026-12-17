using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SstArchive
{
    private IQueryable<SstArchiveDocument> VisibleDocuments(SstThirdParty? party)
    {
        if (party is null) return Visible;
        var workers = SstThirdPartyAccess.OwnWorkers(db, access, party);
        return Visible.Where(row => row.ClientUnitId == party.ClientUnitId && !row.Clinical && !row.Financial && row.CipaCycleId == null
            && (row.ThirdPartyId == party.Id || workers.Any(worker => worker.Id == row.WorkerId))
            && !Local(db.SstTechnicalRevisions).Any(source => source.ArchiveDocumentId == row.Id));
    }

    internal async Task<SstArchivePage> ThirdPartyPageAsync(SstThirdParty party, Guid? worker, int page, CancellationToken ct)
    {
        var filter = worker.HasValue ? new SstArchiveFilter(Worker: worker) : new SstArchiveFilter(ThirdParty: party.Id);
        var rows = await Filtered(filter, party).OrderByDescending(row => row.Number).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize)
            .Take(PageSize + 1).ToArrayAsync(ct);
        await AuditAsync(worker ?? party.Id, "sst.terceiros_documentos_listar", ct);
        return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    }

    internal Task<SstArchiveDetail> ThirdPartyDetailAsync(SstThirdParty party, Guid id, CancellationToken ct) =>
        DetailCoreAsync(id, ct, party);

    internal Task<SstArchiveFile> ThirdPartyFileAsync(SstThirdParty party, Guid id, int revision, bool preview, CancellationToken ct) =>
        FileCoreAsync(id, revision, preview, ct, party);

    internal async Task<Guid> SaveThirdPartyDocumentAsync(SstThirdParty party, Guid? id, SstArchiveInput input, Upload? upload, CancellationToken ct)
    {
        if (!ThirdPartyCategories.Contains(input.Category ?? "")) throw new InvalidData("Selecione uma categoria disponível para o prestador.");
        if (input.Worker is Guid worker)
        {
            var site = await SstThirdPartyAccess.OwnWorkers(db, access, party).Where(row => row.Id == worker &&
                Local(db.Catalog).Any(item => item.Id == row.Id && item.Active)).Select(row => (Guid?)row.EstablishmentId).SingleOrDefaultAsync(ct)
                ?? throw new MissingRecord();
            input = input with { Employer = party.ClientUnitId, Site = site, ThirdParty = null, Clinical = false, Cipa = null };
        }
        else input = input with { Employer = party.ClientUnitId, Site = null, ThirdParty = party.Id, Clinical = false, Cipa = null };
        return await SaveCoreAsync(id, input, upload, null, ct, party: party);
    }

    internal static IReadOnlyList<string> ThirdPartyCategories =>
        AllCategories.Where(category => category is not (Health or Financial or HistoricalPpe)).ToArray();
}
