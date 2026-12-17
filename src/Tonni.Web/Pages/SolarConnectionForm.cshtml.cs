using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarConnectionFormModel(SolarEngineering service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Project { get; set; }
        public string? Distributor { get; set; }
        public string? Protocol { get; set; }
        public DateOnly? Day { get; set; }
        public string? Notes { get; set; }
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    [BindProperty] public IFormFile? Attachment { get; set; }
    public Guid? Id { get; private set; }
    public string? Action { get; private set; }
    public SolarConnectionProject? Project { get; private set; }
    public SolarConnectionView? Existing { get; private set; }
    public SolarConnectionPreview? Preview { get; private set; }
    public IReadOnlyList<SolarEngineeringOption> Choices { get; private set; } = [];
    public bool ProtocolReadOnly => Action is "pendencia" or "aprovar";
    public bool RequiresReport => Action is "pendencia" or "reapresentar";
    public string Base => $"{Request.PathBase}/homologacao";
    public string ListReturn { get; private set; } = "";
    public string Cancel => Id is Guid id ? DetailUrl(id) : ListReturn;
    public string DetailUrl(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", ListReturn);
    public string FormAddress => QueryHelpers.AddQueryString(Id is Guid id
        ? $"{Base}/{id:D}/" + (Action is null ? "editar" : $"eventos/{Action}") : $"{Base}/novo",
        new Dictionary<string, string?> { ["projeto"] = Id is null ? Project?.Id.ToString("D") : null, ["voltar"] = ListReturn });
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");
    public string Title => Action switch
    {
        "protocolar" => "Revisar protocolo de conexão",
        "pendencia" => "Registrar retorno com pendência",
        "reapresentar" => "Reapresentar documentação",
        "aprovar" => "Registrar aprovação da distribuidora",
        _ => Id.HasValue ? "Editar homologação" : "Nova homologação"
    };

    private async Task LoadAsync(Guid? id, Guid? project, string? action, string? back, CancellationToken ct)
    {
        if (action is not (null or "protocolar" or "pendencia" or "reapresentar" or "aprovar")) throw new MissingRecord();
        Id = id;
        Action = action;
        if (id.HasValue) Existing = await service.ReadConnectionAsync(id.Value, ct);
        var selected = Existing?.Summary.Project ?? project;
        if (selected.HasValue) Project = await service.ConnectionProjectAsync(selected.Value, ct);
        else Choices = await service.ConnectionProjectsAsync(ct);
        ListReturn = LocalReturn(back, "/homologacao", "/projetos", "/operacao/homologacao") ?? (selected is Guid key ? $"{Base}?projeto={key:D}" : Base);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? projeto, [FromRoute] string? acao, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, projeto, acao, voltar, ct);
        if (Existing is { } record)
        {
            var row = record.Summary;
            if (!record.CanChange || (acao is null ? row.Status != SolarEngineering.ConnectionDraft : SolarEngineering.ConnectionActionStatus(row.Status, acao) is null))
                return LocalRedirect(DetailUrl(row.Id));
            Input = new() { Project = row.Project, Distributor = row.Distributor, Protocol = row.Protocol, Version = record.Version,
                Day = acao is null ? row.Day : acao == "protocolar" && row.Day.HasValue ? row.Day : DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(SolarEngineering.BrazilianOffset).Date),
                Notes = acao is null or "protocolar" ? record.Notes : null };
        }
        else if (Project is { } scope)
        {
            if (scope.Connection is Guid existing) return LocalRedirect(DetailUrl(existing));
            if (!scope.Available) return FormError("O projeto precisa ter instalação registrada e estar na etapa de homologação.");
            Input.Project = scope.Id;
            Input.Distributor = scope.Distributor;
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? projeto, [FromRoute] string? acao, string? voltar, CancellationToken ct) =>
        SubmitAsync(id, projeto, acao, voltar, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? projeto, [FromRoute] string? acao, string? voltar, CancellationToken ct) =>
        SubmitAsync(id, projeto, acao, voltar, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? project, string? action, string? back, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, project, action, back, ct);
        try
        {
            if (!ModelState.IsValid || Project is null || Input.Project != Project.Id) throw new InvalidData("Confira os dados e o projeto da homologação.");
            var input = new SolarConnectionInput(Input.Operation, Input.Project, Input.Distributor, Input.Protocol, Input.Day, Input.Notes, Input.Version);
            var file = await SolarUnitFormModel.ReadAttachmentAsync(Attachment, ct);
            if (preview) { Preview = await service.PreviewConnectionAsync(id, input, action, file, ct); return Page(); }
            if (action is not null && id.HasValue)
            {
                await service.MoveConnectionAsync(id.Value, input, action, file, ct);
                TempData["RegistroSalvo"] = SolarEngineering.ConnectionActionLabel(action) + ".";
                return LocalRedirect(DetailUrl(id.Value));
            }
            var saved = await service.SaveConnectionAsync(id, input, file, ct);
            TempData["RegistroSalvo"] = "Rascunho de homologação salvo.";
            return LocalRedirect(DetailUrl(saved));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
