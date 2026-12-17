using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstAccidentAbsence(Guid Id, ushort Number, DateOnly StartsOn, DateOnly EndsOn, string Status, int Version,
    bool Eligible, IReadOnlyList<SstAccidentEsocial> Events)
{
    public string Code => RecordCode.Format(Number, SstCertificates.Prefix);
}

public sealed partial class SstAccidents
{
    private IQueryable<SstCertificate> VisibleCertificates => SstCertificates.VisibleRows(db, access);

    public bool MayLinkAbsences(SstAccident row) => CanPrepare && row.Active && (Administrator || row.InvestigatorId == access.User.Id);

    internal static DateOnly OccurrenceDay(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, SaoPaulo).DateTime);

    private Task<bool> HasEarlierLinkedAbsenceAsync(Guid accident, DateOnly occurrence, CancellationToken ct) =>
        Local(db.SstCertificates).AnyAsync(row => row.AccidentId == accident && row.StartsOn < occurrence, ct);

    private async Task<ILookup<Guid, SstAccidentAbsence>> LinkedAbsencesAsync(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return Array.Empty<SstAccidentAbsence>().ToLookup(row => row.Id);
        var linked = await VisibleCertificates.AsNoTracking()
            .Where(row => row.AccidentId.HasValue && ids.Contains(row.AccidentId.Value))
            .OrderBy(row => row.StartsOn).ThenBy(row => row.Number)
            .Select(row => new { row.AccidentId, row.Id, row.Number, row.StartsOn, row.EndsOn, row.Status, row.Version, row.CountsAsAbsence })
            .ToArrayAsync(ct);
        var certificates = linked.Select(row => row.Id).ToArray();
        var current = certificates.Length == 0 ? [] : await SstEsocialEvents.CurrentVisibleRevisions(db, access)
            .Where(row => row.Record.Kind == SstEsocialSources.Absence && certificates.Contains(row.Record.SourceId))
            .OrderBy(row => row.Record.Environment).ThenBy(row => row.Record.SequenceNumber)
            .Select(row => new { row.Record.Id, row.Record.SequenceNumber, row.Record.SourceId, row.Record.Environment, row.Status, row.Record.AbsenceEndOn })
            .ToArrayAsync(ct);
        var events = current.ToLookup(row => row.SourceId);
        return linked.ToLookup(row => row.AccidentId!.Value, row => new SstAccidentAbsence(row.Id, row.Number, row.StartsOn, row.EndsOn,
            row.Status, row.Version, row.Status == SstCertificates.Registered && row.CountsAsAbsence,
            events[row.Id].Select(item => new SstAccidentEsocial(item.Id, RecordCode.Format(item.SequenceNumber, SstEsocialEvents.Prefix),
                row.AccidentId!.Value, item.Environment, item.Status, item.AbsenceEndOn)).ToArray()));
    }

    public async Task<IReadOnlyList<SstAccidentAbsence>> AbsenceCandidatesAsync(Guid id, string? search, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Clinical);
        var accident = await Visible.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (!MayLinkAbsences(accident)) return [];
        var start = OccurrenceDay(accident.Occurred);
        var term = CompanyService.Text(search, "Protocolo do atestado", 16, false);
        var number = RecordCode.Parse(term, SstCertificates.Prefix);
        var candidates = VisibleCertificates.AsNoTracking().Where(row => row.AccidentId == null && row.WorkerId == accident.WorkerId
            && row.EstablishmentId == accident.EstablishmentId && row.StartsOn >= start && row.Status == SstCertificates.Registered && row.CountsAsAbsence);
        if (term.Length > 0) candidates = candidates.Where(row => row.Number == number);
        var rows = await candidates.OrderByDescending(row => row.StartsOn).ThenByDescending(row => row.Number).Take(50)
            .Select(row => new { row.Id, row.Number, row.StartsOn, row.EndsOn, row.Status, row.Version }).ToArrayAsync(ct);
        await AuditAsync(id, "sst.acidente_afastamentos_consultar", ct);
        return rows.Select(row => new SstAccidentAbsence(row.Id, row.Number, row.StartsOn, row.EndsOn, row.Status, row.Version, true, [])).ToArray();
    }

    public async Task SetAbsenceAsync(Guid id, Guid certificate, int version, bool attach, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Clinical);
        await using var own = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(ct);
        var accident = await FindAsync(id, ct);
        if (!MayLinkAbsences(accident)) throw new AccessDenied();
        var row = await VisibleCertificates.SingleOrDefaultAsync(item => item.Id == certificate && item.WorkerId == accident.WorkerId
            && item.EstablishmentId == accident.EstablishmentId, ct) ?? throw new MissingRecord();
        if (attach && row.AccidentId == id || !attach && row.AccidentId is null) return;
        if (row.Version != version) throw new ConcurrentEdit();
        if (attach)
        {
            if (row.AccidentId.HasValue) throw new InvalidData("Este afastamento já está vinculado a outra ocorrência.");
            if (row.Status != SstCertificates.Registered || !row.CountsAsAbsence || row.StartsOn < OccurrenceDay(accident.Occurred))
                throw new InvalidData("Use um afastamento confirmado, com início na data da ocorrência ou depois.");
        }
        else
        {
            if (row.AccidentId != id) throw new MissingRecord();
            if (await Local(db.SstEsocialEvents).AnyAsync(item => item.Kind == SstEsocialSources.Absence && item.SourceId == certificate, ct))
                throw new InvalidData("O vínculo integra o histórico do S-2230 da ocorrência.");
        }
        row.AccidentId = attach ? id : null;
        row.Version++;
        await AuditAsync(row.Id, attach ? "sst.acidente_afastamento_vincular" : "sst.acidente_afastamento_desvincular", ct);
        if (own is not null) await own.CommitAsync(ct);
    }
}
