using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarTechnicalDocumentsModel(SolarEngineering service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "projeto")] public Guid? ProjectId { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public SolarPage<SolarTechnicalSummary> Documents { get; private set; } = new([], false);
    public SolarTechnicalDetail? Detail { get; private set; }
    public SolarTechnicalProject? Project { get; private set; }
    public bool CanCreate => Project?.CanWrite ?? true;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/documentos";
    public string Back { get; private set; } = "";
    public string List(int? page = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["projeto"] = ProjectId?.ToString("D"), ["q"] = Search, ["tipo"] = Kind, ["situacao"] = Status, ["p"] = page?.ToString() });
    public string Open(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", Detail is null ? List(Index) : Back);
    public string Edit(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}/editar", "voltar", Open(id));
    public string New(Guid? revision = null) => QueryHelpers.AddQueryString($"{Base}/novo", new Dictionary<string, string?>
    { ["projeto"] = ProjectId?.ToString("D"), ["revisao"] = revision?.ToString("D"), ["voltar"] = revision.HasValue ? Open(revision.Value) : List(Index) });
    public string FileUrl(Guid id) => $"{Request.PathBase}/api/v1/documentos-tecnicos/{id:D}/arquivo";
    public string MandateReceiptUrl(Guid id) => $"{Request.PathBase}/api/v1/documentos-tecnicos/{id:D}/procuracao/comprovante";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct)
    {
        if (id.HasValue) { await LoadDetailAsync(id.Value, voltar, ct); return Page(); }
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros dos documentos técnicos.");
            if (ProjectId.HasValue) Project = await service.TechnicalProjectAsync(ProjectId.Value, ct);
            Documents = await service.ListTechnicalDocumentsAsync(ProjectId, Search, Kind, Status, Index, ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadDetailAsync(Guid id, string? back, CancellationToken ct)
    {
        Detail = await service.ReadTechnicalDocumentAsync(id, ct);
        ProjectId = Detail.Summary.Project;
        Back = LocalReturn(back, "/documentos", "/projetos", "/operacao/homologacao", "/operacao/entrega") ?? List();
    }

    public async Task<IActionResult> OnPostAssinarAsync([FromRoute] Guid id, SolarMandateConfirmation input, string? voltar, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da assinatura.");
            await service.SignMandateAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Assinatura da procuração registrada.";
            return LocalRedirect(DetailAddress(id, voltar));
        }
        catch (InvalidData error) { await LoadDetailAsync(id, voltar, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadDetailAsync(id, voltar, ct); return FormError(error.Message, 409); }
    }

    private string DetailAddress(Guid id, string? back) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar",
        LocalReturn(back, "/documentos", "/projetos", "/operacao/homologacao", "/operacao/entrega") ?? Base);

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, string? acao, string? voltar, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação e a revisão do documento.");
            await service.ChangeTechnicalDocumentAsync(id, version, acao, ct);
            TempData["RegistroSalvo"] = acao switch { "publicar" => "Revisão publicada.", "arquivar" => "Rascunho arquivado.", _ => "Rascunho restaurado." };
            return LocalRedirect(DetailAddress(id, voltar));
        }
        catch (InvalidData error) { await LoadDetailAsync(id, voltar, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadDetailAsync(id, voltar, ct); return FormError(error.Message, 409); }
    }
}
