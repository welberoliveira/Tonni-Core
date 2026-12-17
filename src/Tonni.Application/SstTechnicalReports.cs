using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstTechnicalInput
{
    public Guid Operation { get; init; }
    public string? Kind { get; init; }
    public string? Title { get; init; }
    public Guid? Employer { get; init; }
    public Guid? Site { get; init; }
    public Guid? Group { get; init; }
    public Guid? Worker { get; init; }
    public Guid? Professional { get; init; }
    public Guid? Template { get; init; }
    public DateOnly? Day { get; init; }
    public DateOnly? ExposureFrom { get; init; }
    public DateOnly? ExposureTo { get; init; }
    public SstPppFields? Ppp { get; init; }
    public string? Representative { get; init; }
    public string? Method { get; init; }
    public string? Conclusion { get; init; }
    public string? GroupColor { get; init; }
    public string? Note { get; init; }
    public bool IncludeWorkerCount { get; init; }
    public bool? IncludeCompanyLogo { get; init; }
    public bool RemoveCover { get; init; }
    public int Version { get; init; }
}
public sealed record SstPppFields(string? Classification = null, string? ShiftRotation = null);
public sealed record SstTechnicalFilter(string? Search = null, string? Kind = null, Guid? Employer = null, string? Status = null);
public sealed record SstTechnicalPublish(Guid Operation, int Version, string? Fingerprint, bool Confirmed);
public sealed record SstTechnicalRisk(Guid Id, string Code, int Version, string Group, string Hazard, string Category, string Exposure, string Control, string? Evaluation);
public sealed record SstTechnicalPresentation(string? CoverName, string? CoverHash, string? LogoHash);
public sealed record SstTechnicalGroupAppearance(string Color, IReadOnlyList<int> Lines);
public sealed record SstTechnicalSnapshot(string Title, string Kind, string Employer, string EmployerDocument, string Establishment, string Environment,
    string Professional, string Credential, string ProfessionalScope, string? Worker, string? Registration, string? Role, string? Sector,
    string? TemplateName, Guid? TemplateRevision, int? TemplateNumber, IReadOnlyList<SstTechnicalRisk> Risks, int? WorkerCount,
    string Heading, IReadOnlyList<string> Lines, DateOnly? ExposureFrom = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SstTechnicalPresentation? Presentation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SstPppFields? Ppp = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SstTechnicalGroupAppearance? GroupAppearance { get; init; }

    public IEnumerable<ReportLine> StyledLines()
    {
        var background = ReportColor.Parse(GroupAppearance?.Color);
        var groupLines = GroupAppearance?.Lines.ToHashSet();
        return Lines.Select((line, index) => new ReportLine(line, groupLines?.Contains(index) == true ? background : null));
    }
}
public sealed record SstTechnicalPreview(SstTechnicalSnapshot Snapshot, string Fingerprint, int Revision, int Version)
{
    [JsonIgnore] public ReportCover? Cover { get; init; }
}
public sealed record SstTechnicalEdition(int Number, Guid ArchiveId, string Publisher, DateTimeOffset At);
public sealed record SstTechnicalDetail(SstTechnicalReport Record, string Employer, string Establishment, string Code, string Status,
    bool MayEdit, bool MayPublish, IReadOnlyList<SstTechnicalEdition> Revisions);
public sealed record SstTechnicalRow(Guid Id, string Code, string Title, string Kind, string Employer, string Establishment, int Revision, string Status);
public sealed record SstTechnicalPage(IReadOnlyList<SstTechnicalRow> Rows, bool HasNext);

public sealed class SstTechnicalReports(TonniDb db, Access access, AccessService audit, SstArchive archive, DocumentTemplates templates,
    FileVerification verifier)
{
    public const string Title = "Laudos, LTCAT e PPP";
    public const string Ltcat = "LTCAT";
    public const string Insalubrity = "Laudo de insalubridade";
    public const string DefaultGroupColor = "#D9EBF5";
    public const string Hazard = "Laudo de periculosidade";
    public const string Ppp = "PPP";
    public const string PppGuidePath = "/laudos/ppp";
    private const string Draft = "Rascunho";
    private const string Revising = "Em revisão";
    private const string Published = "Publicado";
    private const string Archived = "Arquivado";
    private const int PageSize = 25;
    private const int MaximumRisks = 150;
    public static IReadOnlyList<string> Kinds { get; } = [Ltcat, Insalubrity, Hazard, Ppp];
    public static IReadOnlyList<string> Statuses { get; } = [Draft, Revising, Published, Archived];
    public static IReadOnlyList<string> PppClassifications { get; } = ["Não se aplica", "Beneficiário reabilitado", "Pessoa com deficiência habilitada"];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;
    public bool MayArchive => access.Unit.Administrator;
    private IQueryable<T> Local<T>(IQueryable<T> items) where T : IBranchRecord =>
        items.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstTechnicalReport> Reports => Local(db.SstTechnicalReports);
    private IQueryable<SstTechnicalRevision> Editions => Local(db.SstTechnicalRevisions);

    public void Require() => archive.Require();
    private bool CanEdit(SstTechnicalReport row) => row.Active && (MayArchive || row.CreatorId == Actor);
    internal static string Code(SstTechnicalReport record) => RecordCode.Format(record.SequenceNumber, "LT");
    private static string State(bool active, bool draft, int published) => !active ? Archived : !draft ? Published : published == 0 ? Draft : Revising;

    private sealed class Selection
    {
        public required SstTechnicalReport Document { get; init; }
        public required string Employer { get; init; }
        public required string Site { get; init; }
    }

    private IQueryable<Selection> Rows() => from document in Reports.AsNoTracking()
        join unit in Local(db.ClientUnits) on document.ClientUnitId equals unit.Id
        join employer in db.Clients.AsNoTracking() on unit.ClientId equals employer.Id
        join site in Local(db.SstEstablishments) on document.EstablishmentId equals site.Id
        select new Selection { Document = document, Employer = employer.Name, Site = site.Name };

    public async Task<SstTechnicalPage> ListAsync(SstTechnicalFilter filter, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        var rows = Rows();
        if (filter.Employer.HasValue) rows = rows.Where(row => row.Document.ClientUnitId == filter.Employer);
        if (!string.IsNullOrEmpty(filter.Kind))
        {
            if (!Kinds.Contains(filter.Kind)) throw new InvalidData("Selecione um tipo de laudo válido.");
            rows = rows.Where(row => row.Document.Kind == filter.Kind);
        }
        rows = filter.Status switch
        {
            null or "" => rows.Where(row => row.Document.Active),
            Draft => rows.Where(row => row.Document.Active && row.Document.Draft && row.Document.Published == 0),
            Revising => rows.Where(row => row.Document.Active && row.Document.Draft && row.Document.Published > 0),
            Published => rows.Where(row => row.Document.Active && !row.Document.Draft),
            Archived => rows.Where(row => !row.Document.Active),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        if (term.Length > 0) rows = RecordCode.Parse(term, "LT") is ushort number ? rows.Where(row => row.Document.SequenceNumber == number)
            : rows.Where(row => row.Document.Title.Contains(term) || row.Employer.Contains(term) || row.Site.Contains(term));
        var selected = await rows.OrderByDescending(row => row.Document.SequenceNumber).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize)
            .Take(PageSize + 1).Select(row => new { row.Document.Id, row.Document.SequenceNumber, row.Document.Title,
                row.Document.Kind, row.Employer, row.Site, row.Document.Published, row.Document.Active, row.Document.Draft }).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.laudo_listar", ct);
        return new(selected.Take(PageSize).Select(row => new SstTechnicalRow(row.Id, RecordCode.Format(row.SequenceNumber, "LT"), row.Title,
            row.Kind, row.Employer, row.Site, row.Published, State(row.Active, row.Draft, row.Published)))
            .ToArray(), selected.Length > PageSize);
    }

    public async Task<SstTechnicalDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var detail = await Rows().SingleOrDefaultAsync(row => row.Document.Id == id, ct) ?? throw new MissingRecord();
        var row = detail.Document;
        var editions = await Editions.AsNoTracking().Where(item => item.ReportId == id).OrderByDescending(item => item.Number)
            .Select(item => new SstTechnicalEdition(item.Number, item.ArchiveDocumentId, item.PublishedBy, item.Created)).ToArrayAsync(ct);
        await AuditAsync(id, "sst.laudo_consultar", ct);
        return new(row, detail.Employer, detail.Site, Code(row), State(row.Active, row.Draft, row.Published), CanEdit(row), MayArchive && row.Active && row.Draft, editions);
    }

    public async Task<IReadOnlyList<SstChoice>> GroupOptionsAsync(Guid? selected, CancellationToken ct)
    {
        Require();
        return await Local(db.SstGroups).AsNoTracking().Where(row => row.Active || row.Id == selected)
            .OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new SstChoice(row.Id, row.Name + " · " + row.Environment, row.EstablishmentId)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<DocumentOption>> TemplateOptionsAsync(Guid? selected, CancellationToken ct)
    {
        Require();
        return await SstReportPresentation.ReportOptionsAsync(db, Company, selected, ct);
    }

    public Task<Guid> SaveAsync(Guid? id, SstTechnicalInput input, CancellationToken ct) => SaveAsync(id, input, null, ct);

    public async Task<Guid> SaveAsync(Guid? id, SstTechnicalInput input, Upload? cover, CancellationToken ct)
    {
        Require();
        if (input.Operation == Guid.Empty) throw new InvalidData("Atualize o formulário antes de guardar o laudo.");
        await LockAsync(ct);
        var row = id.HasValue ? await FindAsync(id.Value, ct) : await Reports.SingleOrDefaultAsync(item =>
            item.CreatorId == Actor && item.OperationId == input.Operation, ct);
        if (!id.HasValue && row is not null) return row.Id;
        if (row is not null && !CanEdit(row)) throw new AccessDenied();
        if (row is not null && row.Version != input.Version) throw new ConcurrentEdit();
        var kind = CompanyService.Text(input.Kind, "Tipo de documento", 40);
        if (!Kinds.Contains(kind)) throw new InvalidData("Selecione um tipo de documento válido.");
        if (input.Employer is not Guid employer || input.Site is not Guid site || input.Professional is not Guid professional)
            throw new InvalidData("Selecione empregador, estabelecimento e responsável técnico.");
        if (row is not null && (row.Kind != kind || row.ClientUnitId != employer || row.EstablishmentId != site || row.WorkerId != input.Worker))
            throw new InvalidData("Preserve o tipo, o estabelecimento e o trabalhador do laudo ao revisar.");
        if (input.Day is not DateOnly day || day.Year < 1000 || day > SstTrainings.Today)
            throw new InvalidData("Informe uma data de referência válida até hoje.");
        if (input.ExposureFrom.HasValue != input.ExposureTo.HasValue || input.ExposureFrom is { Year: < 1000 }
            || input.ExposureTo is { Year: < 1000 } || input.ExposureFrom > input.ExposureTo
            || input.ExposureTo > day)
            throw new InvalidData("Informe as duas datas do período de exposição. O fim deve ser igual ou posterior ao início e até a data de referência.");
        if (kind == Ppp && (!input.ExposureFrom.HasValue || !input.ExposureTo.HasValue || !input.Group.HasValue || !input.Worker.HasValue))
            throw new InvalidData("Informe o trabalhador, o grupo de exposição e o período de referência do PPP.");
        if (kind != Ppp && input.Worker.HasValue) throw new InvalidData("Use trabalhador específico apenas no PPP.");
        if (kind != Ppp && input.Ppp is not null) throw new InvalidData("Informe a classificação BR/PDH e o revezamento apenas no PPP.");
        string? pppClassification = null;
        string? pppShiftRotation = null;
        if (input.Ppp is { } ppp)
        {
            pppClassification = CompanyService.Text(ppp.Classification, "Classificação BR/PDH", 45);
            if (!PppClassifications.Contains(pppClassification)) throw new InvalidData("Selecione uma classificação BR/PDH válida.");
            var shift = CompanyService.Text(ppp.ShiftRotation, "Regime de revezamento", 150, false);
            pppShiftRotation = shift.Length > 0 ? shift : null;
        }
        if (kind != Insalubrity && !string.IsNullOrEmpty(input.GroupColor))
            throw new InvalidData("A cor do GHE está disponível no laudo de insalubridade.");
        var groupColor = input.GroupColor is null ? row?.GroupColor : SstReportPresentation.NormalizeColor(input.GroupColor, "a cor do GHE");
        if (kind != Ltcat && (cover is not null || input.IncludeCompanyLogo == true || input.RemoveCover))
            throw new InvalidData("O logotipo e a capa personalizada estão disponíveis para o LTCAT.");
        if (cover is not null && input.RemoveCover)
            throw new InvalidData("Escolha substituir a capa ou removê-la.");
        await ScopeAsync(employer, site, input.Group, input.Worker, ct);
        await ProfessionalAsync(professional, employer, day, ct);
        if (input.Template.HasValue && !(await TemplateOptionsAsync(row?.TemplateRevisionId, ct)).Any(option => option.Id == input.Template))
            throw new InvalidData("Selecione uma revisão publicada de um modelo do tipo Relatório.");

        var title = CompanyService.Text(input.Title, "Título", 120);
        var representative = CompanyService.Text(input.Representative, "Responsável legal", 150, false);
        var method = CompanyService.Text(input.Method, "Metodologia, medições e referências", 3000, false);
        var conclusion = CompanyService.Text(input.Conclusion, "Conclusão técnica", 4000, false);
        var note = CompanyService.Text(input.Note, "Descrição da revisão", 1000, row?.Published > 0);
        var includeLogo = input.IncludeCompanyLogo ?? row?.IncludeCompanyLogo ?? false;
        if (includeLogo && (await SstReportPresentation.LogoAsync(db, Company, ct)) is null)
            throw new InvalidData("Cadastre um logotipo em Aparência da empresa ou desmarque a opção de inclusão.");
        var artwork = cover is null ? ((string Name, ReportImage Image)?)null : await SstReportPresentation.ReadCoverAsync(cover, verifier, ct);
        var add = row is null;
        row ??= new() { CompanyId = Company, BranchId = Branch, CreatorId = Actor, OperationId = input.Operation,
            Kind = kind, ClientUnitId = employer, EstablishmentId = site, WorkerId = input.Worker };
        row.Title = title;
        row.ProfessionalId = professional;
        row.TemplateRevisionId = input.Template;
        row.GroupId = input.Group;
        row.ReferenceDay = day;
        row.ExposureFrom = input.ExposureFrom;
        row.ExposureTo = input.ExposureTo;
        if (input.Ppp is not null)
        {
            row.PppClassification = pppClassification;
            row.PppShiftRotation = pppShiftRotation;
        }
        row.Representative = representative;
        row.Method = method;
        row.Conclusion = conclusion;
        row.GroupColor = groupColor;
        row.RevisionNote = note;
        row.IncludeWorkerCount = input.IncludeWorkerCount;
        row.IncludeCompanyLogo = includeLogo;
        if (artwork is { } file)
        {
            row.CoverName = file.Name;
            row.CoverJpeg = file.Image.Jpeg;
            row.CoverWidth = file.Image.Width;
            row.CoverHeight = file.Image.Height;
        }
        else if (input.RemoveCover)
        {
            row.CoverName = null;
            row.CoverJpeg = null;
            row.CoverWidth = row.CoverHeight = null;
        }
        row.Draft = true;
        if (add) db.SstTechnicalReports.Add(row);
        else row.Version++;
        await AuditAsync(row.Id, add ? "sst.laudo_cadastrar" : "sst.laudo_revisar", ct);
        return row.Id;
    }

    public async Task<SstTechnicalPreview> PreviewAsync(Guid id, CancellationToken ct)
    {
        var row = await FindAsync(id, ct);
        if (!row.Active || !row.Draft) throw new InvalidData("Abra um rascunho para conferir a próxima revisão.");
        var preview = await BuildAsync(row, ct);
        await AuditAsync(id, "sst.laudo_prever", ct);
        return preview;
    }

    public async Task<int> PublishAsync(Guid id, SstTechnicalPublish input, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        if (input.Operation == Guid.Empty || !input.Confirmed)
            throw new InvalidData("Confirme a conferência do responsável, do inventário e da conclusão.");
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        var prior = await Editions.AsNoTracking().Where(item => item.ReportId == id && item.OperationId == input.Operation)
            .Select(item => new { item.Number, item.Fingerprint }).SingleOrDefaultAsync(ct);
        if (prior is not null)
        {
            if (prior.Fingerprint != input.Fingerprint) throw new ConcurrentEdit("A operação já foi usada em outra revisão.");
            return prior.Number;
        }
        if (!row.Active || !row.Draft || row.Version != input.Version) throw new ConcurrentEdit();
        var current = await BuildAsync(row, ct);
        if (current.Fingerprint != input.Fingerprint)
            throw new ConcurrentEdit("As fontes ou o rascunho mudaram. Gere uma nova prévia antes de publicar.");
        if (row.Conclusion.Length == 0 || row.Method.Length == 0)
            throw new InvalidData("Preencha a metodologia e a conclusão técnica antes de publicar.");
        if (row.Published > 0 && string.IsNullOrWhiteSpace(row.RevisionNote))
            throw new InvalidData("Descreva o que mudou nesta revisão.");
        var destination = Guid.NewGuid();
        var edition = new SstTechnicalRevision
        {
            CompanyId = Company, BranchId = Branch, ReportId = row.Id, ArchiveDocumentId = destination, OperationId = input.Operation,
            Number = current.Revision, Fingerprint = current.Fingerprint, Created = DateTimeOffset.UtcNow, PublishedBy = access.User.Name,
            Snapshot = JsonSerializer.Serialize(current.Snapshot),
            PublishedWord = current.Cover is null && current.Snapshot.GroupAppearance is null ? null
                : WordReport.CreateStyled(current.Snapshot.Heading, current.Snapshot.StyledLines(), current.Cover)
        };
        var code = Code(row);
        var pdf = PdfReport.CreateStyled(current.Snapshot.Heading, current.Snapshot.StyledLines(), cover: current.Cover);
        await using var content = new MemoryStream(pdf, writable: false);
        row.Draft = false;
        row.Published = edition.Number;
        row.Version++;
        db.SstTechnicalRevisions.Add(edition);
        audit.Log(id, "sst.laudo_publicar");
        await archive.PublishGeneratedAsync(destination, new(edition.Id, row.ClientUnitId, row.EstablishmentId, row.WorkerId,
            $"{code} · Rev. {edition.Number} · {row.Title}", "Laudo", null, null), new($"{code}-rev-{edition.Number}.pdf", content, pdf.Length), ct);
        return edition.Number;
    }

    public async Task<SstPreventionFile> ExportAsync(Guid id, int? revision, bool word, CancellationToken ct)
    {
        var row = await FindAsync(id, ct);
        var code = Code(row);
        if (revision is int number)
        {
            var edition = Editions.AsNoTracking().Where(item => item.ReportId == id && item.Number == number);
            if (!word)
            {
                var archiveId = await edition.Select(item => (Guid?)item.ArchiveDocumentId).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
                var file = await archive.FileAsync(archiveId, 1, false, ct);
                await AuditAsync(id, "sst.laudo_baixar", ct);
                return new(file.Bytes, file.Name, file.MediaType);
            }
            var document = await edition.Select(item => new { item.Snapshot, item.PublishedWord }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
            var bytes = document.PublishedWord;
            if (bytes is null)
            {
                var saved = JsonSerializer.Deserialize<SstTechnicalSnapshot>(document.Snapshot) ?? throw new MissingRecord();
                bytes = WordReport.CreateStyled(saved.Heading, saved.StyledLines());
            }
            await AuditAsync(id, "sst.laudo_baixar", ct);
            return new(bytes, $"{code}-rev-{number}.docx", WordReport.MediaType);
        }
        var preview = await PreviewAsync(id, ct);
        var lines = preview.Snapshot.StyledLines().Prepend(new ReportLine("Prévia para conferência"));
        var cover = preview.Cover is null ? null : preview.Cover with { Preview = true };
        return word ? new(WordReport.CreateStyled(preview.Snapshot.Heading, lines, cover), $"{code}-previa.docx", WordReport.MediaType)
            : new(PdfReport.CreateStyled(preview.Snapshot.Heading, lines, cover: cover), $"{code}-previa.pdf");
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        await AuditAsync(id, active ? "sst.laudo_restaurar" : "sst.laudo_arquivar", ct);
    }

    private async Task ScopeAsync(Guid employer, Guid site, Guid? group, Guid? worker, CancellationToken ct)
    {
        if (!await DbScope.ActiveClientAsync(db, Company, Branch, employer, ct) || !await Local(db.SstEstablishments).AnyAsync(
            row => row.Id == site && row.ClientUnitId == employer && row.Active, ct))
            throw new InvalidData("Selecione um estabelecimento ativo do empregador da filial.");
        if (group.HasValue && !await Local(db.SstGroups).AnyAsync(row => row.Id == group && row.EstablishmentId == site && row.Active, ct))
            throw new InvalidData("Selecione um grupo ativo do estabelecimento informado.");
        if (worker.HasValue && (!await Local(db.SstGroupWorkers).AnyAsync(row => row.WorkerId == worker && row.GroupId == group
            && row.EstablishmentId == site, ct) || !await Local(db.Catalog).AnyAsync(row => row.Id == worker && row.Active, ct)))
            throw new InvalidData("Selecione um trabalhador ativo vinculado ao grupo de exposição.");
    }

    private async Task<SstProfessional> ProfessionalAsync(Guid id, Guid employer, DateOnly day, CancellationToken ct) =>
        await Local(db.SstProfessionals).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.Active
            && (row.ClientUnitId == null || row.ClientUnitId == employer) && (row.Category == "Engenharia" || row.Category == "Medicina")
            && row.Credential != "" && (row.ExpiresOn == null || row.ExpiresOn >= day), ct)
        ?? throw new InvalidData("Selecione um profissional ativo de Engenharia ou Medicina com inscrição válida para o empregador na data informada.");

    private async Task<SstTechnicalPreview> BuildAsync(SstTechnicalReport row, CancellationToken ct)
    {
        await ScopeAsync(row.ClientUnitId, row.EstablishmentId, row.GroupId, row.WorkerId, ct);
        var site = await Local(db.SstEstablishments).AsNoTracking().SingleAsync(item => item.Id == row.EstablishmentId, ct);
        var employer = await (from unit in Local(db.ClientUnits)
                              join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                              where unit.Id == row.ClientUnitId
                              select new { client.Name, client.TaxId }).SingleAsync(ct);
        var group = row.GroupId is Guid groupId ? await Local(db.SstGroups).AsNoTracking().SingleAsync(item => item.Id == groupId, ct) : null;
        var person = await ProfessionalAsync(row.ProfessionalId, row.ClientUnitId, row.ReferenceDay, ct);
        var worker = row.WorkerId is Guid workerId ? await (from link in Local(db.SstWorkers).AsNoTracking()
            join item in Local(db.Catalog).AsNoTracking() on link.Id equals item.Id
            join role in Local(db.SstRoles).AsNoTracking() on link.RoleId equals role.Id
            where link.Id == workerId select new { item.Name, item.Code, role.Sector, Role = role.Name }).SingleAsync(ct) : null;
        var inventory = await (from risk in Local(db.SstRisks).AsNoTracking()
            join item in Local(db.SstGroups).AsNoTracking() on risk.GroupId equals item.Id
            where risk.Active && item.Active && risk.EstablishmentId == site.Id && (row.GroupId == null || risk.GroupId == row.GroupId)
            orderby item.Name, risk.Number, risk.Id
            select new { risk.Id, risk.Number, risk.Version, risk.Hazard, risk.Category, risk.Exposure, risk.Control, risk.Probability,
                risk.Severity, risk.MatrixBand, Group = item.Name }).Take(MaximumRisks + 1).ToArrayAsync(ct);
        if (inventory.Length > MaximumRisks) throw new InvalidData("O recorte tem mais de 150 riscos. Selecione um grupo de exposição.");
        var risks = inventory.Select(item => new SstTechnicalRisk(item.Id, RecordCode.Format(item.Number, "RI"), item.Version, item.Group,
            item.Hazard, item.Category, item.Exposure, item.Control, SstPrevention.AssessedRiskLevel(item.Probability, item.Severity, item.MatrixBand))).ToArray();
        var workerCount = row.IncludeWorkerCount ? await (from link in Local(db.SstWorkers).AsNoTracking()
            join item in Local(db.Catalog).AsNoTracking() on link.Id equals item.Id
            where item.Active && link.EstablishmentId == site.Id && (row.GroupId == null || Local(db.SstGroupWorkers).Any(member =>
                member.GroupId == row.GroupId && member.WorkerId == link.Id))
            select link.Id).CountAsync(ct) : (int?)null;
        var template = row.TemplateRevisionId is Guid templateId ? await templates.PublishedAsync(templateId, ct) ?? throw new MissingRecord() : null;
        var code = Code(row);
        var number = row.Published + 1;
        var purpose = row.Kind == Ppp ? "Conferência interna de dados ambientais. PPP eletrônico disponível pelo Meu INSS."
            : "Documento de revisão interna. Assinatura técnica em etapa própria.";
        var location = site.Address.Length > 0 ? $"{site.Name} · {site.Address}" : site.Name;
        var lines = new List<string>
        {
            $"{access.Unit.Company} · {access.Unit.Branch}", $"{code} · Revisão {number} · {row.Kind}", purpose,
            $"Empregador: {employer.Name} · {employer.TaxId ?? "Documento não informado"}", $"Estabelecimento: {location}"
        };
        var groupLines = row.GroupColor is null ? null : new List<int> { lines.Count };
        lines.AddRange([
            $"Inventário de origem: {(group is null ? "Grupos ativos do estabelecimento" : $"{group.Name} · {group.Environment}")}",
            $"Data de referência: {row.ReferenceDay:dd/MM/yyyy}", $"Responsável técnico: {person.Name} · {person.Credential} · {person.Scope}"
        ]);
        if (row.Representative.Length > 0) lines.Add($"Responsável legal: {row.Representative}");
        if (worker is not null) lines.Add($"Trabalhador: {worker.Name} · Matrícula {worker.Code} · {worker.Sector} · {worker.Role}");
        var ppp = row.PppClassification is null ? null : new SstPppFields(row.PppClassification, row.PppShiftRotation);
        if (ppp is not null)
        {
            lines.Add($"Classificação BR/PDH informada: {ppp.Classification}");
            if (ppp.ShiftRotation is { } shift) lines.Add($"Regime de revezamento: {shift}");
        }
        if (row.ExposureFrom.HasValue || row.ExposureTo.HasValue)
            lines.Add($"Período de exposição: {row.ExposureFrom:dd/MM/yyyy} a {row.ExposureTo:dd/MM/yyyy}");
        if (workerCount.HasValue) lines.Add($"Trabalhadores ativos no recorte: {workerCount}");
        if (template is not null)
        {
            var rendered = DocumentTemplates.Render(new(template.Name, template.Heading, template.Body), new Dictionary<string, string>
            {
                ["segmento"] = "Medicina e SST", ["empresa"] = access.Unit.Company, ["filial"] = access.Unit.Branch, ["cliente"] = employer.Name,
                ["ordem"] = row.Title, ["protocolo"] = code, ["conclusao"] = row.Conclusion, ["etapa"] = row.Kind,
                ["emissao"] = row.ReferenceDay.ToString("dd/MM/yyyy")
            });
            lines.AddRange(["", $"Modelo {template.Name} · revisão {template.Number}", rendered.Heading, rendered.Body]);
        }
        lines.AddRange(["", "Metodologia, medições e referências", row.Method, "", "Avaliações do inventário"]);
        if (risks.Length == 0) lines.Add("Nenhuma avaliação ativa no recorte selecionado.");
        foreach (var risk in risks)
        {
            groupLines?.Add(lines.Count);
            lines.Add($"{risk.Code} · rev. {risk.Version} · {risk.Group} · {risk.Category} · {risk.Hazard}");
            lines.Add($"Exposição: {risk.Exposure} · Controle: {risk.Control} · Matriz: {risk.Evaluation ?? "Não avaliada"}");
        }
        lines.AddRange(["", "Conclusão técnica registrada", row.Conclusion]);
        if (row.RevisionNote.Length > 0) lines.AddRange(["", "Descrição da revisão", row.RevisionNote]);
        var logo = row.IncludeCompanyLogo ? await SstReportPresentation.LogoAsync(db, Company, ct)
            ?? throw new InvalidData("O logotipo da empresa foi retirado ou é inválido. Atualize a capa antes de gerar a prévia.") : null;
        var artwork = row.CoverJpeg is { } jpeg && row.CoverWidth is > 0 && row.CoverHeight is > 0
            ? new ReportImage(jpeg, row.CoverWidth.Value, row.CoverHeight.Value) : null;
        var presentation = logo is null && artwork is null ? null : new SstTechnicalPresentation(row.CoverName,
            artwork is null ? null : Convert.ToHexString(SHA256.HashData(artwork.Jpeg)),
            logo is null ? null : Convert.ToHexString(SHA256.HashData(logo.Jpeg)));
        var snapshot = new SstTechnicalSnapshot(row.Title, row.Kind, employer.Name, employer.TaxId ?? "", site.Name, group?.Environment ?? "",
            person.Name, person.Credential, person.Scope, worker?.Name, worker?.Code, worker?.Role, worker?.Sector, template?.Name,
            template?.Id, template?.Number, risks, workerCount, row.Title, lines, row.ExposureFrom, presentation, ppp)
        {
            GroupAppearance = row.GroupColor is { } color && groupLines is not null ? new(color, groupLines) : null
        };
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { row.Id, row.Version, snapshot })));
        return new(snapshot, hash, number, row.Version)
        {
            Cover = presentation is null ? null : new(Ltcat, "Laudo Técnico das Condições Ambientais do Trabalho", logo, artwork)
        };
    }

    private async Task<SstTechnicalReport> FindAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Reports.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
