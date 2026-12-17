using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarTechnicalFormModel(SolarEngineering service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Project { get; set; }
        public Guid? BasedOn { get; set; }
        public string? Title { get; set; }
        public string? Kind { get; set; }
        public string? Responsible { get; set; }
        public string? ExternalRevision { get; set; }
        public string? Notes { get; set; }
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    [BindProperty] public IFormFile? Attachment { get; set; }
    public Guid? Id { get; private set; }
    public SolarTechnicalProject? Project { get; private set; }
    public SolarTechnicalDetail? Existing { get; private set; }
    public SolarTechnicalDetail? Source { get; private set; }
    public SolarTechnicalPreview? Preview { get; private set; }
    public IReadOnlyList<SolarEngineeringOption> Choices { get; private set; } = [];
    public string Base => $"{Request.PathBase}/documentos";
    public string Back { get; private set; } = "";
    public string FormAddress => QueryHelpers.AddQueryString(Id.HasValue ? $"{Base}/{Id:D}/editar" : $"{Base}/novo", new Dictionary<string, string?>
    { ["projeto"] = Id is null ? Project?.Id.ToString("D") : null, ["revisao"] = Source?.Summary.Document.Id.ToString("D"), ["voltar"] = Back });
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");

    private async Task<bool> LoadAsync(Guid? id, Guid? project, Guid? revision, string? back, CancellationToken ct)
    {
        Id = id;
        if (id.HasValue) Existing = await service.ReadTechnicalDocumentAsync(id.Value, ct);
        else if (revision.HasValue) Source = await service.ReadTechnicalDocumentAsync(revision.Value, ct);
        var selected = Existing?.Summary.Project ?? Source?.Summary.Project ?? project;
        if (selected.HasValue) Project = await service.TechnicalProjectAsync(selected.Value, ct);
        else Choices = await service.TechnicalProjectChoicesAsync(ct);
        var safeBack = ReturnLink(back);
        Back = safeBack ?? (id.HasValue ? $"{Base}/{id:D}" : revision.HasValue ? $"{Base}/{revision:D}"
            : Project is { } scope ? QueryHelpers.AddQueryString(Base, "projeto", scope.Id.ToString("D")) : Base);
        return Existing?.CanEdit ?? Source?.CanRevise ?? Project?.CanWrite ?? true;
    }

    private string? ReturnLink(string? address) => LocalReturn(address, "/documentos", "/projetos", "/operacao/homologacao", "/operacao/entrega");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? projeto, Guid? revisao, string? voltar, string? tipo, CancellationToken ct)
    {
        if (!await LoadAsync(id, projeto, revisao, voltar, ct))
            return Source?.ActiveDraft is Guid draft ? LocalRedirect($"{Base}/{draft:D}") : LocalRedirect(Back);
        if ((Existing ?? Source) is { } record)
        {
            var summary = record.Summary;
            Input = new() { Operation = Existing is null ? Guid.NewGuid() : summary.Document.Id, Project = summary.Project,
                BasedOn = Source?.Summary.Document.Id ?? Existing?.BasedOn, Title = summary.Document.Title, Kind = summary.Document.Kind,
                Responsible = summary.Responsible, ExternalRevision = summary.Document.ExternalRevision, Notes = record.Notes,
                Version = Existing?.Version ?? 0 };
        }
        else if (Project is { } scope)
        {
            Input.Project = scope.Id;
            Input.Responsible = scope.Responsible;
            if (SolarEngineering.TechnicalKinds.Contains(tipo)) Input.Kind = tipo;
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? projeto, Guid? revisao, string? voltar, CancellationToken ct) =>
        SubmitAsync(id, projeto, revisao, voltar, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? projeto, Guid? revisao, string? voltar, CancellationToken ct) =>
        SubmitAsync(id, projeto, revisao, voltar, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? projeto, Guid? revisao, string? voltar, bool preview, CancellationToken ct)
    {
        var writable = await LoadAsync(id, projeto, revisao, voltar, ct);
        try
        {
            if (preview && !writable) throw new ConcurrentEdit("Consulte a versão atual antes de revisar o documento.");
            if (!ModelState.IsValid || Project is null || Project.Id != Input.Project || Input.BasedOn != (Source?.Summary.Document.Id ?? Existing?.BasedOn))
                throw new InvalidData("Confira os dados do documento e seu projeto de origem.");
            var input = new SolarTechnicalInput(Input.Operation, Input.Project, Input.BasedOn, Input.Title, Input.Kind, Input.Responsible,
                Input.ExternalRevision, Input.Notes, Input.Version);
            var file = await SolarUnitFormModel.ReadAttachmentAsync(Attachment, ct);
            if (preview) { Preview = await service.PreviewTechnicalDocumentAsync(id, input, file, ct); return Page(); }
            var saved = await service.SaveTechnicalDocumentAsync(id, input, file, ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Rascunho atualizado." : "Rascunho de documento criado.";
            var detail = $"{Base}/{saved:D}";
            var parts = Back.Split('?', 2);
            var destination = parts[0] != detail ? Back : parts.Length == 2 ? ReturnLink(QueryHelpers.ParseQuery(parts[1])["voltar"]) : null;
            return LocalRedirect(QueryHelpers.AddQueryString(detail, "voltar", destination ?? $"{Base}?projeto={Project.Id:D}"));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
