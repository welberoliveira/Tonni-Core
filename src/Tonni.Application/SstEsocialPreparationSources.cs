using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed record EsocialPreparationOrigin(string Kind, Guid Id, Guid Employer, Guid Site, Guid? Group, ushort Number,
    string Prefix, Guid Evidence, int Version, EsocialDeadline Deadline, bool MayPrepare = true);

public sealed partial class SstEsocialSources
{
    internal async Task<IReadOnlyList<EsocialPreparationOrigin>> PreparationOriginsAsync(Guid[] sites, Guid? groupId,
        DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        const int limit = 5000;
        access.Require(Permission.Operations);
        access.Require(Permission.Clinical);
        var employers = SstEsocialProfiles.Employers(db, access.CompanyId, access.BranchId).Where(row => row.Active && row.Document != null);
        var workplaces = Local(db.SstEstablishments).Where(row => row.Active && sites.Contains(row.Id) && employers.Any(unit => unit.Id == row.ClientUnitId));
        var results = new List<EsocialPreparationOrigin>();
        // A CAT pode vencer durante a investigação. O vínculo só abre o formulário depois da conclusão.
        var incidents = from record in Local(db.SstAccidents)
                        join site in workplaces on record.EstablishmentId equals site.Id
                        where record.Active && (access.Unit.Administrator || record.InvestigatorId == access.User.Id)
                            && (!groupId.HasValue || record.GroupId == groupId)
                        select new { record.Id, record.EstablishmentId, record.GroupId, record.Number, record.Version, record.Occurred, record.Status, site.ClientUnitId };
        await foreach (var row in incidents.AsAsyncEnumerable().WithCancellation(ct))
            Add(new(Accident, row.Id, row.ClientUnitId, row.EstablishmentId, row.GroupId, row.Number, "AC", row.Id, row.Version,
                SstEsocialDeadlines.Accident(ClimateAgenda.LocalDay(row.Occurred)), row.Status == SstAccidents.Closed));

        var groupMembers = Local(db.SstGroupWorkers).Where(row => row.GroupId == groupId);
        var medical = MedicalOrigins().Where(row => workplaces.Any(site => site.Id == row.Exam.EstablishmentId && site.ClientUnitId == row.Order.ClientUnitId)
            && (!groupId.HasValue || groupMembers.Any(member => member.WorkerId == row.Exam.WorkerId)))
            .Select(row => new { row.Evidence, row.Order.ClientUnitId, row.Exam.EstablishmentId, row.Order.SequenceNumber, row.Stage.ResultVersion,
                row.Stage.Values, row.Exam.PerformedOn, row.Exam.Kind, row.AdmissionDay });
        await foreach (var row in medical.AsAsyncEnumerable().WithCancellation(ct))
        {
            var fields = JsonSerializer.Deserialize<Dictionary<string, string>>(row.Values);
            if (MedicalIssueDay(fields, row.PerformedOn) is DateOnly day)
                Add(new(Medical, row.Evidence, row.ClientUnitId, row.EstablishmentId, groupId, row.SequenceNumber, RecordCode.OrderPrefix,
                    row.Evidence, row.ResultVersion, SstEsocialDeadlines.Medical(day, row.Kind, row.AdmissionDay)));
        }

        var absences = from record in AccidentAbsences(db, access, true)
                       join incident in Local(db.SstAccidents) on record.AccidentId equals (Guid?)incident.Id
                       join site in workplaces on record.EstablishmentId equals site.Id
                       where !groupId.HasValue || incident.GroupId == groupId
                       select new { record.Id, record.EstablishmentId, incident.GroupId, record.Number, record.Version, record.StartsOn, record.EndsOn, site.ClientUnitId };
        await foreach (var row in absences.AsAsyncEnumerable().WithCancellation(ct))
            Add(new(Absence, row.Id, row.ClientUnitId, row.EstablishmentId, row.GroupId, row.Number, SstCertificates.Prefix, row.Id, row.Version,
                SstEsocialDeadlines.Absence(row.StartsOn, row.EndsOn, null)));

        if (access.Unit.Can(Permission.Reports))
        {
            var exposure = from report in Reports
                           join revision in Local(db.SstTechnicalRevisions) on new { Id = report.Id, Number = report.Published }
                                equals new { Id = revision.ReportId, Number = revision.Number }
                           where workplaces.Any(site => site.Id == report.EstablishmentId && site.ClientUnitId == report.ClientUnitId)
                               && (!groupId.HasValue || report.GroupId == groupId) && report.WorkerId.HasValue
                           select new { report.Id, report.ClientUnitId, report.EstablishmentId, report.GroupId, report.SequenceNumber,
                               Number = revision.Number, Evidence = revision.Id, revision.Snapshot };
            await foreach (var row in exposure.AsAsyncEnumerable().WithCancellation(ct))
            {
                var snapshot = JsonSerializer.Deserialize<SstTechnicalSnapshot>(row.Snapshot);
                if (snapshot is not null && !string.IsNullOrWhiteSpace(snapshot.Registration) && ExposureDay(snapshot) is DateOnly day)
                    Add(new(Exposure, row.Id, row.ClientUnitId, row.EstablishmentId, row.GroupId, row.SequenceNumber, "LT", row.Evidence, row.Number,
                        SstEsocialDeadlines.Exposure(day)));
            }
        }
        return results;

        void Add(EsocialPreparationOrigin origin)
        {
            // CAT e término podem ter a referência alterada pelo XML conferido ou pela comunicação de término.
            if (origin.Kind is not (Accident or Absence)
                && (origin.Deadline.Day is not DateOnly due || due < from || due > to)) return;
            if (results.Count >= limit)
                throw new InvalidData("Selecione um estabelecimento ou período menor para consultar referências do eSocial.");
            results.Add(origin);
        }
    }
}
