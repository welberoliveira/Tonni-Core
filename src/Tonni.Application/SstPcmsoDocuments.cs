using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPcmsoAnnualRow(string Kind, int Scheduled, int Convoked, int Performed, int Absent, int Canceled);
public sealed record SstPcmsoAnnual(Guid Program, string Code, string Employer, string Site, string Scope, string Doctor,
    DateOnly From, DateOnly To, string Remarks, int Workers, int NextYear, IReadOnlyList<SstPcmsoAnnualRow> Results,
    SstPcmsoClinicalSummary? ClinicalResults = null, SstPcmsoAnnualComparison? Comparison = null, string Discussion = "");
public sealed record SstPcmsoProgramPreview(Guid Id, string Code, string Title, int Version, string Fingerprint, bool CanPublish, IReadOnlyList<ReportLine> Lines)
{
    [JsonIgnore] public ReportCover? Cover { get; init; }
}

public sealed partial class SstPcmso
{
    public Task<SstPreventionFile> PreviewAsync(Guid id, CancellationToken ct) => PreviewAsync(id, false, ct);

    public async Task<SstPreventionFile> PreviewAsync(Guid id, bool word, CancellationToken ct, string? fingerprint = null)
    {
        var preview = await ReviewProgramAsync(id, ct);
        if (fingerprint is not null && fingerprint != preview.Fingerprint)
            throw new ConcurrentEdit("O programa ou as fontes mudaram. Confira uma nova prévia antes de baixar.");
        var cover = preview.Cover is { } artwork ? artwork with { Preview = true } : null;
        return ProgramFile("Prévia do PCMSO", preview.Lines, cover, $"{preview.Code}-previa", word);
    }

    public async Task<SstPcmsoProgramPreview> ReviewProgramAsync(Guid id, CancellationToken ct)
    {
        RequireManage();
        access.Require(Permission.Reports);
        var row = await FindAsync(id, false, ct);
        if (!row.Active) throw new InvalidData("Restaure o programa antes de gerar a prévia.");
        var snapshot = await SnapshotAsync(row, ct);
        var published = await Local(db.SstPcmsoRevisions).AsNoTracking().AnyAsync(item => item.ProgramId == id && item.SourceVersion == row.Version, ct);
        await LogAsync(id, "sst.pcmso_previa", null, ct);
        return new(id, RecordCode.Format(row.Number, Prefix), row.Title, row.Version, snapshot.Fingerprint, !published, snapshot.Lines) { Cover = snapshot.Cover };
    }

    public async Task<Guid> PublishAsync(Guid id, SstPcmsoPublication input, CancellationToken ct)
    {
        RequireManage();
        access.Require(Permission.Reports);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique a publicação do programa.");
        await LockAsync(ct);
        var row = await FindAsync(id, true, ct);
        var revisions = Local(db.SstPcmsoRevisions).AsNoTracking().Where(item => item.ProgramId == id);
        var prior = await revisions.Where(item => item.OperationId == input.Operation)
            .Select(item => new { item.Id, item.SourceVersion, item.SourceFingerprint }).SingleOrDefaultAsync(ct);
        if (prior is not null)
        {
            if (prior.SourceVersion != input.Version || input.Fingerprint is not null && prior.SourceFingerprint is not null && prior.SourceFingerprint != input.Fingerprint)
                throw new ConcurrentEdit("Identificador de publicação já usado.");
            return prior.Id;
        }
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure o programa antes de publicar.");
        var latest = await revisions.OrderByDescending(item => item.Number)
            .Select(item => new { item.Id, item.Number, item.SourceVersion, item.SourceFingerprint }).FirstOrDefaultAsync(ct);
        if (latest?.SourceVersion == row.Version)
        {
            if (input.Fingerprint is not null && latest.SourceFingerprint != input.Fingerprint)
                throw new ConcurrentEdit("Esta versão já foi publicada. Salve uma nova revisão do programa para emitir os dados atuais.");
            return latest.Id;
        }
        var snapshot = await SnapshotAsync(row, ct);
        if (input.Fingerprint is not null && snapshot.Fingerprint != input.Fingerprint)
            throw new ConcurrentEdit("O programa ou as fontes mudaram. Confira uma nova prévia antes de publicar.");
        var next = (latest?.Number ?? 0) + 1;
        var title = $"PCMSO · Revisão {next}";
        var published = new SstPcmsoRevision
        {
            CompanyId = Company, BranchId = Branch, ProgramId = id, DoctorId = row.DoctorId, Doctor = snapshot.Doctor,
            OperationId = input.Operation, Number = next, SourceVersion = row.Version, Title = row.Title, Scope = snapshot.Scope,
            RevisionNote = row.RevisionNote, Protocols = row.Protocols, StartsOn = row.StartsOn, EndsOn = row.EndsOn,
            Author = access.User.Name[..Math.Min(access.User.Name.Length, 150)], Created = DateTimeOffset.UtcNow,
            Content = PdfReport.CreateStyled(title, snapshot.Lines, snapshot.Cover),
            WordContent = WordReport.CreateStyled(title, snapshot.Lines, snapshot.Cover),
            SourceFingerprint = snapshot.Fingerprint
        };
        db.SstPcmsoRevisions.Add(published);
        await LogAsync(id, "sst.pcmso_emitir", $"Revisão {next}", ct);
        return published.Id;
    }

    public Task<SstPreventionFile> DownloadAsync(Guid id, Guid revision, CancellationToken ct) => DownloadAsync(id, revision, false, ct);

    public async Task<SstPreventionFile> DownloadAsync(Guid id, Guid revision, bool word, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var history = await (from edition in Local(db.SstPcmsoRevisions).AsNoTracking()
                             join program in Local(db.SstPcmsoPrograms).AsNoTracking() on edition.ProgramId equals program.Id
                             where program.Id == id && edition.Id == revision
                             select new { Content = word ? edition.WordContent : edition.Content, Revision = edition.Number, Program = program.Number })
            .SingleOrDefaultAsync(ct);
        if (history?.Content is not { } bytes) throw new MissingRecord();
        await LogAsync(id, "sst.pcmso_exportar", $"Revisão {history.Revision}", ct);
        var name = $"{RecordCode.Format(history.Program, Prefix)}-revisao-{history.Revision}";
        return word ? new(bytes, name + ".docx", WordReport.MediaType) : new(bytes, name + ".pdf");
    }

    public async Task<SstPcmsoAnnual> AnnualAsync(Guid id, DateOnly? from, DateOnly? to, string? remarks, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var today = SstTrainings.Today;
        var start = from ?? new DateOnly(today.Year, 1, 1);
        var end = to ?? new DateOnly(today.Year, 12, 31);
        if (start.Year < 1000 || end.Year >= 9999 || end < start || end.DayNumber - start.DayNumber > 365)
            throw new InvalidData("Selecione um período de até 366 dias para o relatório anual.");
        var detail = await ReadAsync(id, ct);
        if (detail.Published is not { } publication) throw new InvalidData("Publique uma revisão do PCMSO antes de emitir o relatório anual.");
        var linked = LinkedExams(id);
        var period = linked.Where(entry => (entry.PerformedOn ?? entry.Day) >= start && (entry.PerformedOn ?? entry.Day) <= end);
        var counts = await period.GroupBy(row => new { row.Kind, row.Status }).Select(group => new { group.Key.Kind, group.Key.Status, Count = group.Count() }).ToArrayAsync(ct);
        var totals = counts.GroupBy(row => row.Kind).OrderBy(group => group.Key).Select(group =>
        {
            var values = group.ToDictionary(row => row.Status, row => row.Count);
            return new SstPcmsoAnnualRow(group.Key, values.GetValueOrDefault(SstExams.Scheduled), values.GetValueOrDefault(SstExams.Invited),
                values.GetValueOrDefault(SstExams.Performed), values.GetValueOrDefault(SstExams.Absent), values.GetValueOrDefault(SstExams.Canceled));
        }).ToArray();
        var workers = await period.Where(row => row.Status != SstExams.Canceled).Select(row => row.WorkerId).Distinct().CountAsync(ct);
        var nextYear = new DateOnly(end.Year + 1, 1, 1);
        var nextEnd = new DateOnly(end.Year + 1, 12, 31);
        var scheduled = await linked.CountAsync(row => (row.Status == SstExams.Scheduled || row.Status == SstExams.Invited)
            && row.Day >= nextYear && row.Day <= nextEnd, ct);
        var notes = CompanyService.Text(remarks, "Considerações finais", 3000, false);
        var canReadClinical = access.Unit.Can(Permission.Clinical);
        var previous = canReadClinical ? await PreviousAnnualAsync(id, start, ct) : null;
        var clinical = canReadClinical ? await ClinicalSummaryAsync(id, linked, start, end, previous?.Report.ClinicalResults?.Current, ct) : null;
        var report = new SstPcmsoAnnual(id, detail.Code, detail.Employer, detail.Site, publication.Scope, publication.Doctor, start, end,
            notes, workers, scheduled, totals, clinical);
        return previous is null || clinical is null ? report : report with { Comparison = CompareAnnual(report, clinical, previous) };
    }

    public async Task<SstPreventionFile> AnnualFileAsync(Guid id, DateOnly? from, DateOnly? to, string? remarks, bool word, CancellationToken ct)
    {
        var report = await AnnualAsync(id, from, to, remarks, ct);
        if (report.ClinicalResults is not null)
            await LogAsync(id, "sst.pcmso_relatorio_clinico_exportar", word ? "Word" : "PDF", ct);
        await LogAsync(id, "sst.pcmso_relatorio_exportar", word ? "Word" : "PDF", ct);
        return AnnualFile(report, word);
    }

    internal static SstPreventionFile AnnualFile(SstPcmsoAnnual report, bool word, SstPcmsoAnnualEdition? edition = null)
    {
        var lines = new List<string> { $"Programa {report.Code} · {report.Employer}", $"Estabelecimento: {report.Site}",
            $"Recorte: {report.Scope}", $"Médico responsável: {report.Doctor}", $"Período: {report.From:dd/MM/yyyy} a {report.To:dd/MM/yyyy}",
            $"Trabalhadores com exames no período: {report.Workers}", $"Agendamentos registrados para {report.To.Year + 1}: {report.NextYear}",
            "Exames vinculados ao programa" };
        if (edition is { } issued)
        {
            lines.InsertRange(0, [$"{issued.Code} · Emitido em {issued.Issued:dd/MM/yyyy HH:mm} UTC",
                $"{issued.Author} · {issued.Credential} · Revisão {issued.ProgramRevision} do PCMSO"]);
            if (issued.SupersedesId.HasValue) lines.Insert(2, $"Corrige a emissão {issued.SupersedesCode} do mesmo período.");
        }
        lines.AddRange(report.Results.Select(row => $"{row.Kind} · Agendados {row.Scheduled} · Convocados {row.Convoked} · Realizados {row.Performed} · Ausências {row.Absent} · Cancelados {row.Canceled}"));
        if (report.Results.Count == 0) lines.Add("Nenhum exame vinculado no período.");
        if (report.ClinicalResults is { } clinical)
        {
            ClinicalLines(lines, "Resultados clínicos e complementares", clinical.Current);
            if (clinical.Previous is { } previous)
                ClinicalLines(lines, report.Comparison is { } comparison ? $"Relatório anterior · {comparison.Previous.Code}" : "Mesmo período no ano anterior", previous);
        }
        if (report.Comparison is { } baseline)
        {
            lines.AddRange(["", $"Variações em relação a {baseline.Previous.Code}",
                $"{baseline.Previous.From:dd/MM/yyyy} a {baseline.Previous.To:dd/MM/yyyy}"]);
            lines.AddRange(baseline.Rows.Select(row => $"{row.Label}: {row.Display(row.Previous)} → {row.Display(row.Current)} · {row.DisplayChange()}"));
        }
        if (report.Discussion.Length > 0) lines.AddRange(["Discussão das variações", report.Discussion]);
        if (report.Remarks.Length > 0) lines.AddRange(["Considerações finais", report.Remarks]);
        const string title = "Relatório anual do PCMSO";
        var file = $"{report.Code}-relatorio-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}" + (edition is null ? "" : "-" + edition.Code);
        return word ? new(WordReport.Create(title, lines), file + ".docx", WordReport.MediaType)
            : new(PdfReport.Create(title, lines), file + ".pdf");
    }

    private static SstPreventionFile ProgramFile(string title, IEnumerable<ReportLine> lines, ReportCover? cover, string name, bool word) =>
        word ? new(WordReport.CreateStyled(title, lines, cover), name + ".docx", WordReport.MediaType)
            : new(PdfReport.CreateStyled(title, lines, cover), name + ".pdf");

    private sealed record ProgramSnapshot(string Doctor, string Scope, IReadOnlyList<ReportLine> Lines, ReportCover? Cover, string Fingerprint);

    private async Task<ProgramSnapshot> SnapshotAsync(SstPcmsoProgram row, CancellationToken ct)
    {
        var site = await structure.ActiveEstablishmentAsync(row.EstablishmentId, ct);
        var scope = await ScopeAsync(site.Id, row.GroupId, row.RoleId, true, ct);
        var employer = await SiteAsync(site.Id, ct);
        var doctor = await DoctorAsync(row.DoctorId, site.ClientUnitId, row.StartsOn, ct);
        var groupColor = ReportColor.Parse(row.GroupColor);
        List<ReportLine> lines =
        [
            new($"{RecordCode.Format(row.Number, Prefix)} · {row.Title}"), new($"Empregador: {employer.Employer}"),
            new($"Estabelecimento: {site.Name}"), new($"Grupo ou função: {scope}", groupColor), new($"Médico responsável: {doctor.Name} · {doctor.Credential}"),
            new($"Vigência: {row.StartsOn:dd/MM/yyyy} a {row.EndsOn:dd/MM/yyyy}")
        ];
        if (row.LegalRepresentative.Length > 0) lines.Add(new($"Responsável legal: {row.LegalRepresentative}"));
        if (row.ShowWorkerCount) lines.Add(new($"Trabalhadores ativos no recorte: {await Workers(row).CountAsync(ct)}"));
        if (row.RevisionNote.Length > 0) lines.Add(new($"Descrição da revisão: {row.RevisionNote}"));
        lines.AddRange(await ExposureLinesAsync(row, groupColor, ct));
        lines.AddRange([new(""), new("Programa de exames", ReportColor.Parse(row.ExamColor))]);
        foreach (var rule in Protocols(row.Protocols))
        {
            var interval = rule.IntervalMonths.HasValue ? $"A cada {rule.IntervalMonths} meses" : "Sem periodicidade padrão";
            if (row.Model == "Detalhado") lines.AddRange([new(rule.Kind!), new($"Procedimento: {rule.Procedure}"), new(interval), new("")]);
            else lines.Add(new($"{rule.Kind} · {rule.Procedure} · {interval}"));
            if (rule.AgeBands is { Length: > 0 } bands)
                lines.AddRange(bands.Select(band => new ReportLine(band.Description)));
        }
        if (row.Remarks.Length > 0) lines.AddRange([new(""), new("Considerações finais"), new(row.Remarks)]);
        ReportCover? cover = null;
        string? coverHash = null;
        if (row.CoverName is not null)
        {
            if (row.CoverJpeg is not { Length: > 0 } jpeg || row.CoverWidth is not > 0 || row.CoverHeight is not > 0)
                throw new InvalidData("Atualize a imagem da capa antes de emitir o PCMSO.");
            cover = new("PCMSO", "Programa de Controle Médico de Saúde Ocupacional", null, new(jpeg, row.CoverWidth.Value, row.CoverHeight.Value));
            coverHash = Convert.ToHexString(SHA256.HashData(jpeg));
        }
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { row.Id, row.Version, lines, coverHash }, Json)));
        return new(doctor.Name, scope, lines, cover, fingerprint);
    }

    private async Task<IReadOnlyList<ReportLine>> ExposureLinesAsync(SstPcmsoProgram program, ReportColor? color, CancellationToken ct)
    {
        var groups = Local(db.SstGroups).AsNoTracking().Where(row => row.EstablishmentId == program.EstablishmentId && row.Active
            && (!program.GroupId.HasValue || row.Id == program.GroupId)
            && (!program.RoleId.HasValue || Local(db.SstGroupRoles).Any(link => link.EstablishmentId == program.EstablishmentId
                && link.GroupId == row.Id && link.RoleId == program.RoleId)));
        var risks = await (from risk in Local(db.SstRisks).AsNoTracking()
                           join ghe in groups on new { risk.EstablishmentId, Id = risk.GroupId } equals new { ghe.EstablishmentId, ghe.Id }
                           where risk.Active
                           orderby ghe.Name, ghe.Id, risk.Number
                           select new { ghe.Id, ghe.Name, ghe.Environment, risk.Number, risk.Category, risk.Hazard,
                               risk.Probability, risk.Severity, risk.MatrixBand, risk.Exposure, risk.Control }).ToArrayAsync(ct);
        List<ReportLine> lines = [new(""), new("Inventário de riscos por grupo de exposição", color)];
        if (risks.Length == 0) lines.Add(new("Nenhuma avaliação ativa no inventário para este recorte."));
        foreach (var group in risks.GroupBy(risk => new { risk.Id, risk.Name, risk.Environment }))
        {
            lines.Add(new($"GHE: {group.Key.Name} · {group.Key.Environment}", color));
            foreach (var risk in group)
            {
                lines.Add(new($"{RecordCode.Format(risk.Number, "RI")} · {risk.Hazard} · {risk.Category} · {SstPrevention.AssessedRiskLevel(risk.Probability, risk.Severity, risk.MatrixBand) ?? "Pendente de avaliação"}"));
                if (risk.Exposure.Length > 0) lines.Add(new($"Exposição: {risk.Exposure}"));
                if (risk.Control.Length > 0) lines.Add(new($"Controle: {risk.Control}"));
            }
        }
        return lines;
    }

    private async Task UpdatePresentationAsync(SstPcmsoProgram row, SstPcmsoPresentation? settings, Upload? cover, CancellationToken ct)
    {
        if (cover is not null && settings?.RemoveCover == true) throw new InvalidData("Escolha substituir a capa ou removê-la.");
        var groupColor = settings is null ? row.GroupColor : SstReportPresentation.NormalizeColor(settings.GroupColor, "Cor do GHE");
        var examColor = settings is null ? row.ExamColor : SstReportPresentation.NormalizeColor(settings.ExamColor, "Cor dos exames");
        if (cover is not null)
        {
            var file = await SstReportPresentation.ReadCoverAsync(cover, verifier, ct);
            row.CoverName = file.Name;
            row.CoverJpeg = file.Image.Jpeg;
            row.CoverWidth = file.Image.Width;
            row.CoverHeight = file.Image.Height;
        }
        else if (settings?.RemoveCover == true)
        {
            row.CoverName = null;
            row.CoverJpeg = null;
            row.CoverWidth = row.CoverHeight = null;
        }
        row.GroupColor = groupColor;
        row.ExamColor = examColor;
    }

    private IQueryable<SstExam> LinkedExams(Guid program) => from exam in Local(db.SstExams).AsNoTracking()
        join source in Local(db.SstPcmsoExams) on exam.Id equals source.ExamId
        join edition in Local(db.SstPcmsoRevisions) on source.RevisionId equals edition.Id
        where edition.ProgramId == program
        select exam;
}
