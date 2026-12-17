using System.Security.Cryptography;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SstEsocialEvents
{
    private sealed record AbsenceBeginning(SstEsocialEvent Record, SstEsocialEventRevision Revision, EsocialSource Source);

    public async Task<EsocialEventInput> BeginAbsenceEndAsync(Guid initial, CancellationToken ct)
    {
        Require();
        var record = await FindAsync(initial, ct);
        var beginning = await AcceptedBeginningAsync(db, access, protection, record, ct);
        var source = await sources.ReadAsync(record.Kind, record.SourceId, ct);
        CheckBeginningSource(source, beginning);
        if (await Local(db.SstEsocialEvents).AnyAsync(row => row.AbsenceStartId == initial, ct))
            throw new ConcurrentEdit("A comunicação de término já foi preparada para este início. Abra o evento vinculado.");
        audit.Log(initial, "sst.esocial_termino_preparar");
        await db.SaveChangesAsync(ct);
        return new(Guid.NewGuid(), record.Kind, record.EmployerId, record.SourceId, record.Environment,
            AbsenceStartId: initial, AbsenceEndOn: source.AbsenceThrough);
    }

    private async Task<(Guid? Ending, bool MayPrepare)> AbsenceEndLinkAsync(SstEsocialEvent record,
        IReadOnlyList<SstEsocialEventRevision> revisions, CancellationToken ct)
    {
        if (record.Kind != SstEsocialSources.Absence || record.AbsenceStartId.HasValue) return (null, false);
        var ending = await Local(db.SstEsocialEvents).AsNoTracking().Where(row => row.AbsenceStartId == record.Id)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
        if (ending.HasValue)
            return (await Events.AsNoTracking().AnyAsync(row => row.Id == ending, ct) ? ending : null, false);
        var accepted = revisions.FirstOrDefault(row => row.Status == Accepted && row.Receipt != "" && row.Xml != "");
        if (accepted is null || InFlight(revisions[0].Status)) return (null, false);
        try
        {
            if (!IsStandaloneBeginning(protection, accepted)) return (null, false);
            var source = await sources.ReadAsync(record.Kind, record.SourceId, ct);
            return (null, SameBeginningSource(source, Snapshot(accepted)));
        }
        catch (Exception error) when (error is MissingRecord or InvalidData or EsaFormatException or CryptographicException)
        {
            return (null, false);
        }
    }

    private static async Task<AbsenceBeginning> AcceptedBeginningAsync(TonniDb db, Access access, IDataProtectionProvider protection,
        SstEsocialEvent record, CancellationToken ct)
    {
        if (record.Kind != SstEsocialSources.Absence || record.AbsenceStartId.HasValue)
            throw new InvalidData("Selecione uma comunicação de início do S-2230.");
        var revisions = SstEsocialProfiles.Scope(db.SstEsocialEventRevisions.AsNoTracking(), access.CompanyId, access.BranchId)
            .Where(row => row.EventId == record.Id);
        var latest = await revisions.Where(row => row.Number == record.CurrentRevision).Select(row => row.Status).SingleAsync(ct);
        if (InFlight(latest)) throw new ConcurrentEdit("Aguarde o retorno da comunicação de início antes de preparar ou transmitir o término.");
        var accepted = await revisions.Where(row => row.Status == Accepted && row.Receipt != "" && row.Xml != "")
            .OrderByDescending(row => row.Number).FirstOrDefaultAsync(ct)
            ?? throw new InvalidData("Confirme o aceite do início no mesmo ambiente antes de preparar o término.");
        if (!IsStandaloneBeginning(protection, accepted))
            throw new InvalidData("O início aceito já informa o término do afastamento.");
        return new(record, accepted, Snapshot(protection, accepted));
    }

    private static bool InFlight(string status) => status is Queued or Pending or Uncertain;

    private static bool IsStandaloneBeginning(IDataProtectionProvider protection, SstEsocialEventRevision revision)
    {
        var xml = Esocial.Read(Unprotect(protection, revision, revision.Xml));
        var ns = xml.Name.Namespace;
        var absence = xml.Element(ns + "evtAfastTemp")?.Element(ns + "infoAfastamento");
        return absence?.Element(ns + "iniAfastamento") is not null && absence.Element(ns + "fimAfastamento") is null;
    }

    private static bool SameBeginningSource(EsocialSource current, EsocialSource accepted) =>
        current.Employer == accepted.Employer && current.Evidence == accepted.Evidence
        && current.Registration == accepted.Registration && current.EventDay == accepted.EventDay;

    private static void CheckBeginningSource(EsocialSource current, AbsenceBeginning beginning)
    {
        if (!SameBeginningSource(current, beginning.Source))
            throw new ConcurrentEdit("A origem do afastamento mudou. Confira o início aceito antes de continuar.");
    }

    private static async Task<(EsocialSource Source, string? WorkerDocument)> ReadEventSourceAsync(TonniDb db, Access access,
        IDataProtectionProvider protection, SstEsocialEvent record, EsocialSource source, DateOnly? endingDate, CancellationToken ct)
    {
        if (record.AbsenceStartId is not Guid parent) return (source, null);
        var start = await VisibleEvents(db, access).AsNoTracking().SingleOrDefaultAsync(row => row.Id == parent
            && row.SourceId == record.SourceId && row.EmployerId == record.EmployerId && row.Environment == record.Environment, ct)
            ?? throw new MissingRecord();
        var beginning = await AcceptedBeginningAsync(db, access, protection, start, ct);
        CheckBeginningSource(source, beginning);
        if (endingDate is not DateOnly day || day < beginning.Source.EventDay || day == DateOnly.MaxValue)
            throw new InvalidData("Informe o último dia do afastamento, igual ou posterior ao início aceito.");
        var ending = new EsocialAbsenceEnding(start.Id, beginning.Revision.Id, RecordCode.Format(start.SequenceNumber, Prefix),
            beginning.Revision.Receipt, day);
        var document = Unprotect(protection, beginning.Revision, beginning.Revision.WorkerDocument);
        return (source with { AbsenceEnding = ending }, document);
    }

    internal static async Task<EsocialSource> ReadSourceForDispatchAsync(TonniDb db, Access access,
        IDataProtectionProvider protection, SstEsocialEvent record, CancellationToken ct)
    {
        var source = await new SstEsocialSources(db, access).ReadAsync(record.Kind, record.SourceId, ct);
        return (await ReadEventSourceAsync(db, access, protection, record, source, record.AbsenceEndOn, ct)).Source;
    }

    internal static async Task EnsureSeparateEndingAsync(TonniDb db, SstEsocialEvent record, XElement xml, CancellationToken ct)
    {
        if (record.Kind != SstEsocialSources.Absence || record.AbsenceStartId.HasValue) return;
        var ns = xml.Name.Namespace;
        if (xml.Element(ns + "evtAfastTemp")?.Element(ns + "infoAfastamento")?.Element(ns + "fimAfastamento") is not null
            && await SstEsocialProfiles.Scope(db.SstEsocialEvents.AsNoTracking(), record.CompanyId, record.BranchId)
                .AnyAsync(row => row.AbsenceStartId == record.Id, ct))
            throw new InvalidData("Existe uma comunicação separada de término. Preserve a comunicação de início sem término no mesmo XML.");
    }
}
