using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstProgramPreview(SstPreventionRow Program, IReadOnlyList<SstPreventionRow> Risks,
    IReadOnlyList<SstPreventionRow> Actions, string Fingerprint)
{
    public SstProgramDocument? Document { get; init; }
    public SstProgramScopeSnapshot? Scope { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateOnly? RiskReviewDueOn { get; init; }
    public IReadOnlyList<SstPgrReviewRow>? PendingReviews { get; init; }
    public bool CoversReview(SstPgrReviewRow item) => Program.Form.Program?.RiskAssessmentOn >= item.Day;
    public string Matrix => SstPrevention.ProgramMatrixLabel(Risks);
    [JsonIgnore] public ReportCover? Cover { get; init; }
}
internal sealed record SstValidatedEvidence(string Name, string Media, byte[] Bytes);

public sealed partial class SstPrevention
{
    internal static string ProgramMatrixLabel(IReadOnlyList<SstPreventionRow> risks)
    {
        var labels = risks.Select(row => row.Matrix?.Label ?? ProgramRiskMatrix).Distinct().ToArray();
        return labels.Length switch { 0 => ProgramRiskMatrix, 1 => labels[0], _ => "Matrizes identificadas por avaliação" };
    }

    public async Task<IReadOnlyList<SstPreventionRow>> MatrixAsync(SstRiskInventoryFilter filter, CancellationToken ct)
    {
        Require(Risks);
        var risks = await InventoryRows(filter).OrderBy(row => row.Number).ToArrayAsync(ct);
        await AuditAsync(filter.Group ?? Branch, "sst.inventario_matriz", Risks, ct);
        return risks;
    }

    public async Task<SstRiskInventoryChoices> RiskInventoryChoicesAsync(CancellationToken ct)
    {
        Require(Risks);
        var groups = await Groups().OrderBy(row => row.Employer).ThenBy(row => row.Establishment)
            .ThenBy(row => row.Group).ThenBy(row => row.Id).ToArrayAsync(ct);
        var sites = groups.DistinctBy(row => row.EstablishmentId)
            .Select(row => new SstProgramSiteOption(row.EstablishmentId, row.Establishment, row.ClientUnitId, row.Employer, row.EmployerGroup))
            .ToArray();
        var choices = groups.Select(row => new SstChoice(row.Id,
            $"{row.Employer} · {row.Establishment} · {RecordCode.Format(row.Number, "GH")} {row.Group}", row.EstablishmentId)).ToArray();
        return new(sites, choices);
    }

    private IQueryable<SstPreventionRow> InventoryRows(SstRiskInventoryFilter filter)
    {
        bool? archived = filter.Status switch
        {
            null or "" => filter.Archived,
            ActiveRiskStatus => false,
            ArchivedRiskStatus => true,
            AllRiskStatuses => null,
            _ => throw new InvalidData("Selecione uma situação válida para o inventário de riscos.")
        };
        var rows = FilteredRows(Risks, filter.Search, filter.Group, filter.Source, filter.Category, archived);
        if (filter.Establishment is Guid site) rows = rows.Where(row => row.EstablishmentId == site);
        var employerGroup = CompanyService.Text(filter.EmployerGroup, "Grupo do empregador", 100, false);
        if (employerGroup.Length > 0 || filter.Employer.HasValue)
        {
            var affiliations = Local(db.ClientUnits).AsNoTracking();
            if (filter.Employer is Guid employer) affiliations = affiliations.Where(row => row.Id == employer);
            if (employerGroup.Length > 0) affiliations = affiliations.Where(row => row.EmployerGroup == employerGroup);
            var sites = Local(db.SstEstablishments).AsNoTracking()
                .Where(row => affiliations.Any(unit => unit.Id == row.ClientUnitId));
            rows = rows.Where(row => sites.Any(location => location.Id == row.EstablishmentId));
        }

        if (filter.Priority is byte priority)
        {
            var selected = ResolveRiskPriority(priority);
            rows = rows.Where(row => row.Form.RiskPriority == selected);
        }

        var monitoring = CompanyService.Text(filter.Monitoring, "Monitoramento", 20, false);
        if (monitoring == NoMonitoring) rows = rows.Where(row => row.Form.Monitoring == null);
        else if (monitoring.Length > 0)
        {
            var interval = Choice(monitoring, MonitoringIntervals, "a periodicidade de monitoramento");
            rows = rows.Where(row => row.Form.Monitoring == interval);
        }

        var cbo = CompanyService.Text(filter.Cbo, "CBO", 12, false);
        if (cbo.Length == 0) return rows;
        var code = CompanyService.RegistrationTerm(cbo) ?? throw new InvalidData("Informe um CBO válido para a busca.");
        var groups = from link in Local(db.SstGroupRoles)
                     join role in Local(db.SstRoles) on new { link.EstablishmentId, Id = link.RoleId }
                         equals new { role.EstablishmentId, role.Id }
                     where role.Cbo.Replace("-", "").Replace(".", "").Replace("/", "").Replace(" ", "").Contains(code)
                     select link.GroupId;
        return rows.Where(row => row.GroupId.HasValue && groups.Contains(row.GroupId.Value));
    }

    public async Task<IReadOnlyList<SstPreventionRow>> OrderRisksAsync(Guid group, CancellationToken ct)
    {
        Require(Risks);
        return await Rows(Risks).Where(row => row.GroupId == group && row.Active && row.Form.Control != "")
            .OrderBy(row => row.Number).ToArrayAsync(ct);
    }

    internal static async Task UseOrderRiskAsync(TonniDb db, WorkOrder order, Dictionary<string, string?> input, CancellationToken ct)
    {
        var selected = input.GetValueOrDefault("risco_origem");
        var exposure = await SstStructure.ForOrderAsync(db, order, ct);
        if (exposure is null)
        {
            if (!string.IsNullOrEmpty(selected)) throw new InvalidData("Vincule um grupo de exposição à ordem para usar o inventário.");
            return;
        }
        if (!await DbScope.LockActiveBranchAsync(db, order.CompanyId, order.BranchId, ct)) throw new MissingRecord();
        var available = db.SstRisks.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.GroupId == exposure.GroupId && row.Active && row.Control != "");
        if (string.IsNullOrEmpty(selected))
        {
            if (await available.AnyAsync(ct)) throw new InvalidData("Selecione uma avaliação do inventário do grupo da ordem.");
            return;
        }
        if (!Guid.TryParse(selected, out var id) || id == Guid.Empty)
            throw new InvalidData("Selecione uma avaliação do inventário do grupo da ordem.");
        var risk = await available.SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw new InvalidData("A avaliação selecionada precisa estar ativa, ter um controle informado e pertencer ao grupo da ordem.");
        input["risco_origem"] = risk.Id.ToString("D");
        input["risco"] = $"{RecordCode.Format(risk.Number, "RI")} · {risk.Hazard}";
        input["controle"] = risk.Control;
    }

    public async Task<SstPreventionFile> ActionReportAsync(string? search, Guid? group, Guid? source, string? state, bool archived, CancellationToken ct)
    {
        Require(Actions);
        access.Require(Permission.Reports);
        if (!string.IsNullOrEmpty(state)) Choice(state, States, "a situação da ação");
        var rows = await FilteredRows(Actions, search, group, source, state, archived).ToArrayAsync(ct);
        var lines = new List<string> { $"{access.Unit.Company} · {access.Unit.Branch}", $"Ações no recorte: {rows.Length}", "" };
        lines.AddRange(rows.SelectMany(ActionLines));
        await AuditAsync(group ?? Branch, "sst.acao_exportar", Actions, ct);
        return new(PdfReport.Create("Plano de ação preventiva", lines), "plano-de-acao.pdf");
    }

    public async Task<IReadOnlyList<SstEvidenceRow>> EvidenceAsync(Guid actionId, CancellationToken ct)
    {
        Require(Actions);
        if (!await VisibleActions().AnyAsync(row => row.Id == actionId, ct)) throw new MissingRecord();
        return await Local(db.SstActionEvidence).AsNoTracking().Where(row => row.ActionId == actionId)
            .OrderBy(row => row.Created).ThenBy(row => row.Id).Select(row => new SstEvidenceRow(row.Id, row.Name, row.Author, row.Created)).ToArrayAsync(ct);
    }

    public async Task<Guid> AddEvidenceAsync(Guid actionId, Guid? operation, Upload upload, CancellationToken ct)
    {
        Require(Actions);
        await LockAsync(ct);
        var row = await FindAsync(VisibleActions(), actionId, ct);
        if (!row.Active) throw new InvalidData("Restaure a ação antes de anexar evidências.");
        var token = operation.HasValue && operation != Guid.Empty ? operation.Value : Guid.NewGuid();
        if (await ExistingAsync(Local(db.SstActionEvidence).Where(item => item.ActionId == actionId && item.OperationId == token)
            .Select(item => item.Id), ct) is Guid previous) return previous;
        var data = await ReadEvidenceAsync(upload, verifier, imageOnly: false, ct);
        var evidence = new SstActionEvidence { CompanyId = Company, BranchId = Branch, ActionId = actionId, OperationId = token,
            Name = data.Name, MediaType = data.Media, ObjectKey = $"{Company:N}/{Branch:N}/sst-acoes/{Guid.NewGuid():N}",
            Author = Author(), Created = DateTimeOffset.UtcNow };
        await storage.PutAsync(evidence.ObjectKey, data.Bytes, data.Media, ct);
        try
        {
            db.SstActionEvidence.Add(evidence);
            await AuditAsync(evidence.Id, "sst.acao_anexar", Actions, ct);
        }
        catch
        {
            try { await storage.DeleteAsync(evidence.ObjectKey, CancellationToken.None); }
            catch (Amazon.Runtime.AmazonServiceException) { /* Objects without a database link remain private. */ }
            throw;
        }
        return evidence.Id;
    }

    internal static async Task<SstValidatedEvidence> ReadEvidenceAsync(Upload upload, FileVerification verifier, bool imageOnly, CancellationToken ct)
    {
        if (upload.Length is < 1 or > WorkService.StageUploadLimit) throw new InvalidData("Anexe um arquivo de até 3 MB.");
        using var buffer = new MemoryStream((int)upload.Length);
        await upload.Content.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        var name = CompanyService.Text(Path.GetFileName(upload.Name.Replace('\\', '/')), "Nome do arquivo", 120);
        var media = FileVerification.MediaType(name, bytes);
        if (media is null || imageOnly && !media.StartsWith("image/", StringComparison.Ordinal)
            || bytes.Length != upload.Length || !await verifier.CleanAsync(bytes, ct))
            throw new InvalidData(imageOnly ? "Anexe uma imagem PNG, JPEG ou WebP válida." : "Anexe um arquivo PDF, PNG, JPEG, WebP, TXT ou CSV válido.");
        return new(name, media, bytes);
    }

    public async Task<SstPreventionFile> EvidenceFileAsync(Guid action, Guid id, CancellationToken ct)
    {
        Require(Actions);
        if (!await VisibleActions().AnyAsync(row => row.Id == action, ct)) throw new MissingRecord();
        var file = await Local(db.SstActionEvidence).AsNoTracking().SingleOrDefaultAsync(row => row.ActionId == action && row.Id == id, ct)
            ?? throw new MissingRecord();
        var bytes = await storage.GetAsync(file.ObjectKey, ct) ?? throw new MissingRecord();
        await AuditAsync(file.Id, "sst.acao_baixar", Actions, ct);
        return new(bytes, file.Name, file.MediaType);
    }

    public async Task<SstProgramPreview> PreviewAsync(Guid id, CancellationToken ct)
    {
        Require(Programs);
        access.Require(Permission.Reports);
        var preview = await ProgramSourceAsync(id, ct);
        await AuditAsync(id, "sst.pgr_prever", Programs, ct);
        return preview;
    }

    public static SstPreventionFile PreviewPdf(SstProgramPreview preview) =>
        new(PdfReport.CreateStyled(ProgramTitle, ProgramLines(preview, null), PreviewCover(preview)), $"{preview.Program.Code}-previa.pdf");

    public static SstPreventionFile PreviewWord(SstProgramPreview preview) =>
        new(WordReport.CreateStyled(ProgramTitle, ProgramLines(preview, null), PreviewCover(preview)), $"{preview.Program.Code}-previa.docx", WordReport.MediaType);

    private static ReportCover? PreviewCover(SstProgramPreview source) => source.Cover is { } cover ? cover with { Preview = true } : null;

    private async Task<SstProgramPreview> ProgramSourceAsync(Guid id, CancellationToken ct)
    {
        var program = await Rows(Programs).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (!program.Active) throw new InvalidData("Restaure o PGR para preparar uma nova revisão.");
        var scope = await ResolveProgramScopeAsync(program.EstablishmentId, program.GroupId, program.Form.ExternalEnvironment, ct);
        var groups = await ProgramGroups(scope).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.SequenceNumber, row.Name, row.Environment, row.AdditionalEnvironments }).ToArrayAsync(ct);
        var groupIds = groups.Select(group => group.Id).ToArray();
        var risks = await Rows(Risks).Where(row => row.Active && row.EstablishmentId == scope.SiteId
                && row.GroupId.HasValue && groupIds.Contains(row.GroupId.Value)).OrderBy(row => row.Number).ToArrayAsync(ct);
        if (risks.Length == 0) throw new InvalidData("O inventário precisa de pelo menos um risco ativo no recorte.");
        var groupActions = program.Form.IncludeActions || program.Form.Program?.WarnUncoveredRisks == true
            ? await Rows(Actions, reportScope: true).Where(row => row.Active && row.EstablishmentId == scope.SiteId
                    && (row.GroupId.HasValue ? groupIds.Contains(row.GroupId.Value) : scope.EntireSite))
                .OrderBy(row => row.Form.Deadline).ThenBy(row => row.Number).ToArrayAsync(ct)
            : [];
        var actions = program.Form.IncludeActions ? groupActions : [];
        var snapshot = new SstProgramScopeSnapshot(scope.EntireSite ? "Estabelecimento completo" : scope.External is null ? "Grupo de exposição" : "Ambiente externo",
            scope.External, groups.Select(group => new SstProgramGroupSnapshot(group.Id, RecordCode.Format(group.SequenceNumber, "GH"), group.Name,
                group.AdditionalEnvironments is null ? group.Environment : group.Environment + " · " + group.AdditionalEnvironments.Replace("\n", " · "))).ToArray());
        var (document, cover) = await PrepareProgramDocumentAsync(program, scope, risks, groupActions, ct);
        var source = program with { Issued = false,
            Form = program.Form.Program == new SstProgramOptions() ? program.Form with { Program = null } : program.Form };
        var hashData = JsonSerializer.SerializeToUtf8Bytes(new { program = source, risks, actions, scope = snapshot, matrix = ProgramMatrixLabel(risks), document,
            logo = ImageHash(cover?.Logo), artwork = ImageHash(cover?.Artwork) });
        var pending = MayReviewOccurrences
            ? (await ReadReviewOccurrencesAsync(null, id, null, null, ct)).Where(row => row.Pending).ToArray()
            : [];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(hashData);
        if (pending.Length > 0) hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(pending));
        return new(program, risks, actions, Convert.ToHexString(hash.GetHashAndReset()))
        {
            Scope = snapshot, Document = document, Cover = cover, RiskReviewDueOn = RiskReviewDue(program.Form.Program),
            PendingReviews = pending.Length > 0 ? pending : null
        };
    }

    private static string? ImageHash(ReportImage? image) => image is null ? null : Convert.ToHexString(SHA256.HashData(image.Jpeg));

    public async Task<IReadOnlyList<SstRevisionRow>> RevisionsAsync(Guid id, CancellationToken ct)
    {
        Require(Programs);
        access.Require(Permission.Reports);
        if (!await Local(db.SstRiskPrograms).AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
        return await Revisions(id).OrderByDescending(row => row.Number)
            .Select(row => new SstRevisionRow(row.Id, row.Number, row.Author, row.Created, row.WordContent != null, row.RiskReviewDueOn)).ToArrayAsync(ct);
    }

    public async Task<Guid> IssueAsync(Guid id, Guid operation, string? fingerprint, CancellationToken ct, bool confirmReviews = false)
    {
        Require(Programs);
        access.RequireAdmin();
        access.Require(Permission.Reports);
        if (operation == Guid.Empty) throw new InvalidData("Identifique a operação de emissão.");
        await LockAsync(ct);
        var history = Revisions(id);
        var previous = await history.Where(row => row.OperationId == operation).Select(row => new { row.Id, row.SourceHash }).SingleOrDefaultAsync(ct);
        if (previous is not null)
        {
            if (previous.SourceHash != fingerprint) throw new ConcurrentEdit("A operação já foi usada para outra prévia.");
            return previous.Id;
        }
        var source = await ProgramSourceAsync(id, ct);
        if (source.Fingerprint != fingerprint) throw new ConcurrentEdit("O conteúdo do PGR ou suas ocorrências mudaram. Gere outra prévia antes de emitir.");
        var reviewed = source.PendingReviews?.Where(source.CoversReview).ToArray() ?? [];
        if (reviewed.Length > 0 && !confirmReviews)
            throw new InvalidData("Confirme na prévia que a avaliação trata as ocorrências indicadas para conclusão.");
        if (await ExistingAsync(history.Where(row => row.SourceHash == fingerprint && row.WordContent != null).Select(row => row.Id), ct) is Guid repeated)
            return repeated;
        var number = (await history.Select(row => (int?)row.Number).MaxAsync(ct) ?? 0) + 1;
        var now = DateTimeOffset.UtcNow;
        var author = Author();
        var lines = ProgramLines(source, new(Guid.Empty, number, author, now));
        var revision = new SstProgramRevision { CompanyId = Company, BranchId = Branch, ProgramId = id, OperationId = operation,
            Number = number, SourceVersion = source.Program.Form.Version, SourceHash = source.Fingerprint,
            Author = author, Created = now, RiskAssessmentOn = source.Program.Form.Program?.RiskAssessmentOn,
            RiskReviewDueOn = source.RiskReviewDueOn, Content = PdfReport.CreateStyled(ProgramTitle, lines, source.Cover),
            WordContent = WordReport.CreateStyled(ProgramTitle, lines, source.Cover) };
        db.SstProgramRevisions.Add(revision);
        await CloseReviewOccurrencesAsync(revision, reviewed, ct);
        await AuditAsync(revision.Id, "sst.pgr_emitir", Programs, ct);
        return revision.Id;
    }

    public Task<SstPreventionFile> IssuedPdfAsync(Guid id, Guid revisionId, CancellationToken ct) => IssuedFileAsync(id, revisionId, false, ct);

    public async Task<SstPreventionFile> IssuedFileAsync(Guid id, Guid revisionId, bool word, CancellationToken ct)
    {
        Require(Programs);
        access.Require(Permission.Reports);
        var revision = await Revisions(id).Where(row => row.Id == revisionId)
            .Select(row => new { row.Number, Content = word ? row.WordContent : row.Content }).SingleOrDefaultAsync(ct);
        if (revision?.Content is not { } bytes) throw new MissingRecord();
        var number = await Local(db.SstRiskPrograms).Where(row => row.Id == id).Select(row => row.Number).SingleAsync(ct);
        await AuditAsync(revisionId, "sst.pgr_exportar", Programs, ct);
        var name = $"{RecordCode.Format(number, "PR")}-revisao-{revision.Number}";
        return word ? new(bytes, name + ".docx", WordReport.MediaType) : new(bytes, name + ".pdf");
    }

    private IQueryable<SstProgramRevision> Revisions(Guid program) => Local(db.SstProgramRevisions).AsNoTracking().Where(row => row.ProgramId == program);

    private string Author() => access.User.Name[..Math.Min(access.User.Name.Length, 150)];

    private static IReadOnlyList<ReportLine> ProgramLines(SstProgramPreview source, SstRevisionRow? revision)
    {
        var program = source.Program;
        var options = program.Form.Program ?? new();
        var document = source.Document;
        List<ReportLine> lines =
        [
            new(revision is null ? $"{program.Code} · Prévia para revisão" : $"{program.Code} · Revisão {revision.Number} · {revision.Created:dd/MM/yyyy} · {revision.Author}"),
            new($"Empregador: {program.Employer}"), new($"Estabelecimento: {program.Establishment}"),
            new($"Recorte: {source.Scope?.Label ?? program.Group}", ReportColor.Parse(options.EnvironmentColor)),
            new($"Responsáveis: {program.Form.Responsible}"), new($"Validade: {program.Form.Deadline:dd/MM/yyyy}")
        ];
        if (source.Scope?.ExternalEnvironment is { } external)
        {
            lines.Add(new($"Ambiente externo: {external.Code} · {external.Name} · {external.Kind}"));
            if (external.Address.Length > 0) lines.Add(new($"Endereço do ambiente externo: {external.Address}"));
        }
        if (source.Scope is { } scope)
            lines.AddRange(scope.Groups.Select(group => new ReportLine($"GHE: {group.Code} · {group.Name} · {group.Environment}")));
        if (document?.Professional is { } professional) lines.Add(new($"Responsável técnico: {professional}"));
        if (options.LegalRepresentative is { } legal) lines.Add(new($"Responsável legal: {legal}"));
        if (options.ReferenceDay is DateOnly day) lines.Add(new($"Data-base: {day:dd/MM/yyyy}"));
        if (options.RiskAssessmentOn is DateOnly assessment) lines.Add(new($"Avaliação de riscos: {assessment:dd/MM/yyyy}"));
        if (options.ManagementCertificateUntil is DateOnly certificate)
            lines.Add(new($"Certificação de gestão de SST válida até: {certificate:dd/MM/yyyy}"));
        if (source.RiskReviewDueOn is DateOnly due) lines.Add(new($"Revisão periódica da avaliação de riscos (NR-1): {due:dd/MM/yyyy}"));
        var revaluated = source.PendingReviews?.Where(source.CoversReview).ToArray() ?? [];
        if (revaluated.Length > 0)
        {
            lines.Add(new(revision is null ? "Ocorrências a tratar nesta revisão (NR-1)" : "Ocorrências tratadas nesta revisão (NR-1)"));
            lines.AddRange(revaluated.Select(row => new ReportLine($"{row.Day:dd/MM/yyyy} · {row.Reason}")));
        }
        if (document?.WorkerCount is int workers) lines.Add(new($"Trabalhadores ativos no recorte: {workers}"));
        if (options.PsychosocialExternal) lines.Add(new("Avaliação psicossocial externa declarada no PGR."));
        if (document?.Model is { } model)
            lines.AddRange([new(""), new($"Modelo de relatório: {model} · revisão {document.ModelRevision}"), new(document.Heading ?? ""), new(document.Body ?? "")]);
        lines.AddRange([new(program.Form.Notes ?? ""), new(""), new("Inventário de riscos", ReportColor.Parse(options.EnvironmentColor)),
            new($"Matriz de risco: {source.Matrix}"),
            new(source.Matrix == ProgramRiskMatrix
                ? "Escala da matriz: probabilidade × gravidade, com valores de 1 a 3 em cada eixo."
                : "Escala da matriz: probabilidade e gravidade com valores de 1 a 3. A classificação usa a revisão da avaliação.")]);
        foreach (var risk in source.Risks)
        {
            lines.Add(new($"{risk.Code} · {risk.Title} · {risk.Form.Category} · {risk.Evaluation ?? "Pendente de avaliação"}"));
            if (program.GroupId is null) lines.Add(new($"GHE de origem: {risk.Group}"));
            if (source.Matrix != ProgramRiskMatrix) lines.Add(new($"Matriz da avaliação: {risk.Matrix?.Label ?? ProgramRiskMatrix}"));
            lines.Add(new($"Probabilidade: {LevelLabel(risk.Form.Probability)} · Gravidade: {LevelLabel(risk.Form.Severity)}"));
            if (!string.IsNullOrEmpty(risk.Form.Exposure)) lines.Add(new($"Exposição: {risk.Form.Exposure}"));
            if (!string.IsNullOrEmpty(risk.Form.Control)) lines.Add(new($"Controle: {risk.Form.Control}"));
            if (risk.Form.RiskPriority.HasValue) lines.Add(new($"Prioridade da avaliação: {RiskPriorityLabel(risk.Form.RiskPriority)}"));
        }
        if (document?.RisksWithoutAction is { } uncovered)
        {
            lines.AddRange([new(""), new($"Riscos sem medida no plano de ação: {uncovered.Count}")]);
            lines.AddRange(uncovered.Select(risk => new ReportLine($"{risk.Code} · {risk.Name}")));
        }
        if (program.Form.IncludeActions)
        {
            lines.AddRange([new(""), new("Plano de ação", ReportColor.Parse(options.ActionColor))]);
            lines.AddRange(source.Actions.Count == 0 ? [new("Nenhuma ação ativa no recorte.")] : source.Actions.SelectMany(ActionLines).Select(line => new ReportLine(line)));
        }
        return lines;
    }

    private static IEnumerable<string> ActionLines(SstPreventionRow action)
    {
        yield return $"{action.Code} · {action.Title} · {action.Form.State}";
        var source = action.AccidentSource ? "Acidente · " + action.SourceName : action.InspectionSource ? "Inspeção · " + action.SourceName : action.SourceName;
        var scope = string.IsNullOrEmpty(action.Group) ? action.Establishment : $"{action.Establishment} · {action.Group}";
        yield return $"Origem: {source} · {scope}";
        yield return $"Responsável: {action.ResponsibleName} · Prazo: {action.Form.Deadline:dd/MM/yyyy} · Prioridade: {action.Form.Category}";
        if (!string.IsNullOrEmpty(action.Form.Control)) yield return $"Ação corretiva: {action.Form.Control}";
    }
}
