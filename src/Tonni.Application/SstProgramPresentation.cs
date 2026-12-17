using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstProgramOptions
{
    public Guid? Template { get; init; }
    public Guid? Professional { get; init; }
    public string? LegalRepresentative { get; init; }
    public DateOnly? ReferenceDay { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateOnly? RiskAssessmentOn { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateOnly? ManagementCertificateUntil { get; init; }
    public bool IncludeWorkerCount { get; init; }
    public bool PsychosocialExternal { get; init; }
    public bool WarnUncoveredRisks { get; init; }
    public string? EnvironmentColor { get; init; }
    public string? ActionColor { get; init; }
    public bool IncludeCompanyLogo { get; init; }
    public bool RemoveCover { get; init; }
}

public sealed record SstProgramProfessional(Guid Id, string Label, Guid? Employer);
public sealed record SstProgramRiskWithoutAction(string Code, string Name);
public sealed record SstProgramDocument(string? Professional, string? Model, int? ModelRevision, string? Heading, string? Body,
    int? WorkerCount, IReadOnlyList<SstProgramRiskWithoutAction>? RisksWithoutAction);

public sealed partial class SstPrevention
{
    public const string DefaultProgramEnvironmentColor = "#D9EBF5";
    public const string DefaultProgramActionColor = "#FFE7CE";
    private const string ProgramTitle = "Programa de Gerenciamento de Riscos";

    public async Task<IReadOnlyList<DocumentOption>> ProgramTemplatesAsync(Guid? selected, CancellationToken ct)
    {
        Require(Programs);
        access.RequireAdmin();
        return await SstReportPresentation.ReportOptionsAsync(db, Company, selected, ct);
    }

    public async Task<IReadOnlyList<SstProgramProfessional>> ProgramProfessionalsAsync(Guid? selected, CancellationToken ct)
    {
        Require(Programs);
        access.RequireAdmin();
        return await (from person in Local(db.SstProfessionals).AsNoTracking()
                      join unit in Local(db.ClientUnits) on person.ClientUnitId equals (Guid?)unit.Id into units
                      from unit in units.DefaultIfEmpty()
                      join employer in db.Clients on unit.ClientId equals employer.Id into employers
                      from employer in employers.DefaultIfEmpty()
                      where person.Id == selected || person.Active && person.Credential != ""
                          && (person.Category == "Engenharia" || person.Category == "Medicina")
                      orderby person.Name, person.Id
                      select new SstProgramProfessional(person.Id,
                          person.Name + " · " + person.Credential + (employer == null ? "" : " · " + employer.Name), person.ClientUnitId)).ToArrayAsync(ct);
    }

    private async Task UpdateProgramPresentationAsync(SstRiskProgram row, Guid employer, SstPreventionInput input, Upload? cover, CancellationToken ct)
    {
        var options = input.Program;
        if (cover is not null && options?.RemoveCover == true)
            throw new InvalidData("Escolha substituir a capa ou removê-la.");
        var referenceDay = options is null ? row.ReferenceDay : options.ReferenceDay;
        var professional = options is null ? row.ProfessionalId : options.Professional;
        if (referenceDay is { Year: < 1000 } || referenceDay > input.Deadline)
            throw new InvalidData("Informe uma data-base válida e igual ou anterior à validade do PGR.");
        if (professional is Guid personId) await ProgramProfessionalAsync(personId, employer, referenceDay, ct);
        var artwork = cover is null ? ((string Name, ReportImage Image)?)null : await SstReportPresentation.ReadCoverAsync(cover, verifier, ct);
        if (options is not null)
        {
            var environment = SstReportPresentation.NormalizeColor(options.EnvironmentColor, "Cor do ambiente");
            var action = SstReportPresentation.NormalizeColor(options.ActionColor, "Cor do plano de ação");
            var legal = CompanyService.Text(options.LegalRepresentative, "Responsável legal", 150, false);
            if (options.Template is Guid templateId &&
                !(await SstReportPresentation.ReportOptionsAsync(db, Company, row.TemplateRevisionId, ct)).Any(item => item.Id == templateId))
                throw new InvalidData("Selecione uma revisão publicada de um modelo do tipo Relatório.");
            if (options.IncludeCompanyLogo && await SstReportPresentation.LogoAsync(db, Company, ct) is null)
                throw new InvalidData("Cadastre um logotipo em Aparência da empresa ou desmarque a opção de inclusão.");
            if (options.RiskAssessmentOn is { Year: < 1000 } || options.RiskAssessmentOn > SstTrainings.Today)
                throw new InvalidData("Informe uma data de avaliação de riscos válida até hoje.");
            if (options.ManagementCertificateUntil.HasValue && (!options.RiskAssessmentOn.HasValue
                || options.ManagementCertificateUntil < options.RiskAssessmentOn))
                throw new InvalidData("Informe uma certificação válida na data da avaliação de riscos.");
            row.RiskAssessmentOn = options.RiskAssessmentOn;
            row.ManagementCertificateUntil = options.ManagementCertificateUntil;
            row.TemplateRevisionId = options.Template;
            row.ProfessionalId = professional;
            row.LegalRepresentative = legal.Length == 0 ? null : legal;
            row.ReferenceDay = referenceDay;
            row.IncludeWorkerCount = options.IncludeWorkerCount;
            row.PsychosocialExternal = options.PsychosocialExternal;
            row.WarnUncoveredRisks = options.WarnUncoveredRisks;
            row.EnvironmentColor = environment;
            row.ActionColor = action;
            row.IncludeCompanyLogo = options.IncludeCompanyLogo;
        }
        if (artwork is { } image)
        {
            row.CoverName = image.Name;
            row.CoverJpeg = image.Image.Jpeg;
            row.CoverWidth = image.Image.Width;
            row.CoverHeight = image.Image.Height;
        }
        else if (options?.RemoveCover == true)
        {
            row.CoverName = null;
            row.CoverJpeg = null;
            row.CoverWidth = row.CoverHeight = null;
        }
    }

    private async Task<string> ProgramProfessionalAsync(Guid id, Guid employer, DateOnly? referenceDay, CancellationToken ct)
    {
        var day = referenceDay ?? SstTrainings.Today;
        return await Local(db.SstProfessionals).AsNoTracking().Where(item => item.Id == id && item.Active && item.Credential != ""
                && (item.Category == "Engenharia" || item.Category == "Medicina")
                && (item.ClientUnitId == null || item.ClientUnitId == employer)
                && (item.ExpiresOn == null || item.ExpiresOn >= day))
            .Select(item => item.Name + " · " + item.Credential).SingleOrDefaultAsync(ct)
            ?? throw new InvalidData("Selecione um responsável técnico ativo, com inscrição válida para o empregador na data-base.");
    }

    private static DateOnly? RiskReviewDue(SstProgramOptions? options)
    {
        if (options?.RiskAssessmentOn is not DateOnly assessment) return null;
        var extended = assessment.AddYears(3);
        return options.ManagementCertificateUntil >= extended ? extended : assessment.AddYears(2);
    }

    private async Task<(SstProgramDocument? Document, ReportCover? Cover)> PrepareProgramDocumentAsync(SstPreventionRow program, ProgramScope scope,
        IReadOnlyList<SstPreventionRow> risks, IReadOnlyList<SstPreventionRow> actions, CancellationToken ct)
    {
        var options = program.Form.Program ?? new();
        var logo = options.IncludeCompanyLogo
            ? await SstReportPresentation.LogoAsync(db, Company, ct) ?? throw new InvalidData("O logotipo foi retirado ou é inválido. Atualize a apresentação do PGR.")
            : null;
        ReportImage? artwork = null;
        if (program.CoverName is not null)
        {
            var data = await Local(db.SstRiskPrograms).AsNoTracking().Where(row => row.Id == program.Id)
                .Select(row => new { row.Version, row.CoverJpeg, row.CoverWidth, row.CoverHeight }).SingleAsync(ct);
            if (data.Version != program.Form.Version) throw new ConcurrentEdit("O PGR mudou. Abra uma nova prévia.");
            if (data.CoverJpeg is not { Length: > 0 } jpeg || data.CoverWidth is not > 0 || data.CoverHeight is not > 0)
                throw new InvalidData("Atualize a imagem da capa antes de emitir o PGR.");
            artwork = new(jpeg, data.CoverWidth.Value, data.CoverHeight.Value);
        }
        var cover = logo is null && artwork is null ? null : new ReportCover("PGR", ProgramTitle, logo, artwork);
        if (options == new SstProgramOptions()) return (null, cover);
        string? professional = null;
        if (options.Professional is Guid professionalId)
            professional = await ProgramProfessionalAsync(professionalId, scope.Employer, options.ReferenceDay, ct);
        var template = options.Template is Guid templateId
            ? await db.DocumentRevisions.AsNoTracking().SingleOrDefaultAsync(item => item.CompanyId == Company && item.Id == templateId, ct)
                ?? throw new MissingRecord()
            : null;
        var model = template is null ? null : DocumentTemplates.Render(new(template.Name, template.Heading, template.Body), new Dictionary<string, string>
        {
            ["segmento"] = product.Name, ["empresa"] = access.Unit.Company, ["filial"] = access.Unit.Branch, ["cliente"] = program.Employer,
            ["ordem"] = program.Code, ["protocolo"] = program.Code, ["conclusao"] = "", ["etapa"] = "PGR",
            ["emissao"] = options.ReferenceDay?.ToString("dd/MM/yyyy") ?? ""
        });
        int? workers = options.IncludeWorkerCount ? await ProgramWorkerCountAsync(scope, ct) : null;
        IReadOnlyList<SstProgramRiskWithoutAction>? uncovered = null;
        if (options.WarnUncoveredRisks)
        {
            var origins = actions.Where(item => !item.InspectionSource && !item.AccidentSource && !string.IsNullOrWhiteSpace(item.Form.Control))
                .Select(item => item.Form.Source).ToHashSet();
            uncovered = risks.Where(item => !origins.Contains(item.Id)).Select(item => new SstProgramRiskWithoutAction(item.Code, item.Title)).ToArray();
        }
        return (new(professional, template?.Name, template?.Number, model?.Heading, model?.Body, workers, uncovered), cover);
    }
}
