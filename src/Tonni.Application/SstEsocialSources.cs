using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record EsocialSourceOption
{
    public Guid Id { get; init; }
    public Guid Employer { get; init; }
    public string Code { get; init; } = "";
    public string Label { get; init; } = "";
    public ushort Number { get; init; }
}

public sealed record EsocialAbsenceEnding(Guid StartEvent, Guid StartRevision, string StartCode, string StartReceipt, DateOnly Day);

public sealed record EsocialSource(Guid Employer, Guid? Order, Guid Evidence, int Version, string Reference, string Establishment,
    string Worker, string Registration, DateOnly EventDay, string Professional, string Context,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? ValidUntil = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccidentType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? AbsenceThrough = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EsocialAbsenceEnding? AbsenceEnding = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? AdmissionDay = null)
{
    internal bool SameTransmissionSource(EsocialSource other) =>
        (this with { AdmissionDay = null }) == (other with { AdmissionDay = null });
}

public sealed partial class SstEsocialSources(TonniDb db, Access access)
{
    public const string Accident = "S-2210";
    public const string Medical = "S-2220";
    public const string Absence = "S-2230";
    public const string Exposure = "S-2240";
    public static IReadOnlyDictionary<string, string> Kinds { get; } = new Dictionary<string, string>
    {
        [Accident] = "Comunicação de acidente de trabalho",
        [Medical] = "Monitoramento da saúde do trabalhador",
        [Absence] = "Afastamento temporário",
        [Exposure] = "Condições ambientais do trabalho"
    };

    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        SstEsocialProfiles.Scope(rows.AsNoTracking(), access.CompanyId, access.BranchId);
    private IQueryable<WorkOrder> Orders => Local(db.Orders).Where(row => !row.Archived
        && (access.Unit.Administrator || row.AssignedId == access.User.Id));
    private IQueryable<SstAccident> Accidents => Local(db.SstAccidents).Where(row => row.Active && row.Status == SstAccidents.Closed
        && (access.Unit.Administrator || row.InvestigatorId == access.User.Id));
    private IQueryable<SstTechnicalReport> Reports => PublishedPpps(db, access);

    internal static IQueryable<SstTechnicalReport> PublishedPpps(TonniDb db, Access access) =>
        SstEsocialProfiles.Scope(db.SstTechnicalReports.AsNoTracking(), access.CompanyId, access.BranchId)
            .Where(row => access.Unit.Can(Permission.Reports) && row.Active && row.Kind == SstTechnicalReports.Ppp
                && row.Published > 0 && (access.Unit.Administrator || row.CreatorId == access.User.Id));

    internal static IQueryable<SstCertificate> AccidentAbsences(TonniDb db, Access access, bool forPreparation)
    {
        var accidents = SstEsocialProfiles.Scope(db.SstAccidents.AsNoTracking(), access.CompanyId, access.BranchId)
            .Where(row => access.Unit.Administrator || row.InvestigatorId == access.User.Id);
        if (forPreparation) accidents = accidents.Where(row => row.Active);
        var certificates = SstCertificates.VisibleRows(db, access).AsNoTracking().Where(row => row.AccidentId.HasValue
            && accidents.Any(accident => accident.Id == row.AccidentId));
        return forPreparation ? certificates.Where(row => row.Status == SstCertificates.Registered && row.CountsAsAbsence) : certificates;
    }

    public async Task<IReadOnlyList<EsocialSourceOption>> OptionsAsync(string kind, Guid? employer, string? search, Guid? selected, CancellationToken ct)
    {
        if (employer is null) return [];
        var kindPrefix = kind switch
        {
            Accident => "AC", Medical => RecordCode.OrderPrefix, Absence => SstCertificates.Prefix, Exposure => "LT", _ => throw new MissingRecord()
        };
        var candidates = kind switch
        {
            Accident => from accident in Accidents
                        join site in Local(db.SstEstablishments) on accident.EstablishmentId equals site.Id
                        select new EsocialSourceOption { Id = accident.Id, Employer = site.ClientUnitId, Number = accident.Number,
                            Label = accident.Worker + " · " + accident.Establishment },
            Medical => from document in Local(db.IssuedStageDocuments)
                       join order in Orders on document.OrderId equals order.Id
                       join exam in Local(db.SstExams) on (Guid?)order.Id equals exam.OrderId
                       where document.Kind == "aso" && exam.Status == SstExams.Performed
                       select new EsocialSourceOption { Id = document.Id, Employer = order.ClientUnitId, Number = order.SequenceNumber,
                           Label = exam.Worker + " · " + order.Title },
            Absence => from certificate in AccidentAbsences(db, access, true)
                       join site in Local(db.SstEstablishments) on certificate.EstablishmentId equals site.Id
                       select new EsocialSourceOption { Id = certificate.Id, Employer = site.ClientUnitId, Number = certificate.Number,
                           Label = certificate.Worker + " · " + certificate.Establishment },
            _ => Reports.Select(row => new EsocialSourceOption { Id = row.Id, Employer = row.ClientUnitId, Number = row.SequenceNumber, Label = row.Title })
        };
        var term = search?.Trim();
        candidates = candidates.Where(row => row.Employer == employer);
        if (!string.IsNullOrEmpty(term))
        {
            var number = RecordCode.Parse(term, kindPrefix);
            candidates = candidates.Where(row => row.Label.Contains(term) || number != null && row.Number == number || row.Id == selected);
        }
        var rows = await candidates.OrderByDescending(row => row.Id == selected).ThenByDescending(row => row.Number).ThenBy(row => row.Id)
            .Take(100).ToListAsync(ct);
        return rows.Select(row => row with { Code = RecordCode.Format(row.Number, kindPrefix) }).ToArray();
    }

    public Task<EsocialSource> ReadAsync(string kind, Guid source, CancellationToken ct) => kind switch
    {
        Accident => ReadAccidentAsync(source, ct),
        Medical => ReadMedicalAsync(source, ct),
        Absence => ReadAbsenceAsync(source, ct),
        Exposure => ReadExposureAsync(source, ct),
        _ => throw new MissingRecord()
    };

    private async Task<EsocialSource> ReadAccidentAsync(Guid source, CancellationToken ct)
    {
        var row = await (from accident in Accidents
                         join site in Local(db.SstEstablishments) on accident.EstablishmentId equals site.Id
                         where accident.Id == source
                         select new { Accident = accident, Employer = site.ClientUnitId }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var local = TimeZoneInfo.ConvertTime(row.Accident.Occurred, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));
        return new(row.Employer, null, source, row.Accident.Version, RecordCode.Format(row.Accident.Number, "AC"), row.Accident.Establishment,
            row.Accident.Worker, row.Accident.Registration, DateOnly.FromDateTime(local.DateTime), row.Accident.Investigator, row.Accident.Findings,
            AccidentType: row.Accident.AccidentType);
    }

    private async Task<EsocialSource> ReadAbsenceAsync(Guid source, CancellationToken ct)
    {
        var row = await (from certificate in AccidentAbsences(db, access, true)
                         join accident in Local(db.SstAccidents) on certificate.AccidentId equals (Guid?)accident.Id
                         join site in Local(db.SstEstablishments) on certificate.EstablishmentId equals site.Id
                         where certificate.Id == source
                         select new { site.ClientUnitId, certificate.Id, certificate.Version, certificate.Number, certificate.Worker, certificate.Registration,
                             certificate.Establishment, certificate.StartsOn, certificate.EndsOn, Accident = accident.Number }).SingleOrDefaultAsync(ct)
            ?? throw new MissingRecord();
        return new(row.ClientUnitId, null, row.Id, row.Version, RecordCode.Format(row.Number, SstCertificates.Prefix), row.Establishment,
            row.Worker, row.Registration, row.StartsOn, "", $"Ocorrência {RecordCode.Format(row.Accident, "AC")} · Afastamento por acidente ou doença do trabalho",
            AbsenceThrough: row.EndsOn);
    }

    private sealed class MedicalOrigin
    {
        public Guid Evidence { get; init; }
        public required WorkOrder Order { get; init; }
        public required WorkEvent Stage { get; init; }
        public required SstExam Exam { get; init; }
        public DateOnly? AdmissionDay { get; init; }
    }

    private IQueryable<MedicalOrigin> MedicalOrigins() =>
        from document in Local(db.IssuedStageDocuments)
        join order in Orders on document.OrderId equals order.Id
        join stage in Local(db.WorkEvents) on document.EventId equals stage.Id
        join exam in Local(db.SstExams) on (Guid?)order.Id equals exam.OrderId
        where document.Kind == "aso" && stage.Stage == "aso" && !stage.Held && exam.Status == SstExams.Performed
        select new MedicalOrigin
        {
            Evidence = document.Id, Order = order, Stage = stage, Exam = exam,
            AdmissionDay = Local(db.SstWorkers).Where(worker => worker.Id == exam.WorkerId && worker.EstablishmentId == exam.EstablishmentId)
                .Select(worker => worker.AdmittedOn).FirstOrDefault()
        };

    private async Task<EsocialSource> ReadMedicalAsync(Guid source, CancellationToken ct)
    {
        var row = await MedicalOrigins().SingleOrDefaultAsync(item => item.Evidence == source, ct) ?? throw new MissingRecord();
        var fields = JsonSerializer.Deserialize<Dictionary<string, string>>(row.Stage.Values);
        if (MedicalIssueDay(fields, row.Exam.PerformedOn) is not DateOnly day)
            throw new InvalidData("O ASO emitido precisa ter uma data compatível com o exame realizado e vinculado à ordem.");
        return new(row.Order.ClientUnitId, row.Order.Id, source, row.Stage.ResultVersion, $"{row.Order.Number} · ASO {day:dd/MM/yyyy}",
            row.Exam.Establishment, row.Exam.Worker, row.Exam.Registration, day, row.Exam.Professional,
            $"{row.Exam.Kind} · {RecordCode.Format(row.Exam.Number, SstExams.Prefix)} · {row.Exam.PerformedOn:dd/MM/yyyy}",
            SstAsoValidity.Recorded(fields, day), AdmissionDay: row.Exam.Kind == "Admissional" ? row.AdmissionDay : null);
    }

    private async Task<EsocialSource> ReadExposureAsync(Guid source, CancellationToken ct)
    {
        var row = await (from report in Reports
                         join revision in Local(db.SstTechnicalRevisions) on new { Id = report.Id, Number = report.Published }
                            equals new { Id = revision.ReportId, revision.Number }
                         where report.Id == source
                         select new { Report = report, Revision = revision }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var values = JsonSerializer.Deserialize<SstTechnicalSnapshot>(row.Revision.Snapshot) ?? throw new MissingRecord();
        var day = ExposureDay(values) ?? throw new InvalidData("O PPP precisa ter o início da exposição registrado na revisão publicada.");
        if (string.IsNullOrWhiteSpace(values.Worker) || string.IsNullOrWhiteSpace(values.Registration))
            throw new InvalidData("Use uma revisão publicada de PPP individual com matrícula do trabalhador.");
        return new(row.Report.ClientUnitId, null, row.Revision.Id, row.Revision.Number, $"{SstTechnicalReports.Code(row.Report)} · revisão {row.Revision.Number}",
            values.Establishment, values.Worker, values.Registration, day, values.Professional,
            string.Join(" · ", values.Risks.Select(risk => $"{risk.Code} {risk.Hazard}")));
    }

    private static DateOnly? MedicalIssueDay(Dictionary<string, string>? fields, DateOnly? examined) =>
        DateOnly.TryParseExact(fields?.GetValueOrDefault("emissao"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            && examined.HasValue && day >= examined ? day : null;

    private static DateOnly? ExposureDay(SstTechnicalSnapshot snapshot)
    {
        if (snapshot.ExposureFrom.HasValue) return snapshot.ExposureFrom;
        const string prefix = "Período de exposição: ";
        var line = snapshot.Lines.FirstOrDefault(text => text.StartsWith(prefix, StringComparison.Ordinal));
        return line is not null && DateOnly.TryParseExact(line[prefix.Length..].Split(" a ")[0], "dd/MM/yyyy", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var previousDay) ? previousDay : null;
    }
}
