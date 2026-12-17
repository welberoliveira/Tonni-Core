using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarConnectionsModel(SolarEngineering service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "projeto")] public Guid? ProjectId { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public SolarPage<SolarConnectionSummary> Records { get; private set; } = new([], false);
    public SolarConnectionView? Detail { get; private set; }
    public SolarConnectionProject? Project { get; private set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/homologacao";
    public string Back { get; private set; } = "";
    public string List(int? page = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["projeto"] = ProjectId?.ToString("D"), ["q"] = Search, ["situacao"] = Status, ["p"] = page?.ToString() });
    public string Open(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", List(Index));
    public string New => QueryHelpers.AddQueryString($"{Base}/novo", new Dictionary<string, string?>
    { ["projeto"] = ProjectId?.ToString("D"), ["voltar"] = List(Index) });
    public string Edit(Guid id, string? action = null) => QueryHelpers.AddQueryString(
        $"{Base}/{id:D}/" + (action is null ? "editar" : $"eventos/{action}"), "voltar", Back);
    public string Proof(Guid id, Guid? entry = null) => $"{Request.PathBase}/api/v1/homologacao/{id:D}/comprovante" + (entry is Guid revision ? $"/{revision:D}" : "");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct)
    {
        if (id.HasValue)
        {
            Detail = await service.ReadConnectionAsync(id.Value, ct);
            ProjectId = Detail.Summary.Project;
            Back = LocalReturn(voltar, "/homologacao", "/projetos", "/operacao/homologacao") ?? List();
            return Page();
        }
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros de homologação.");
            if (ProjectId.HasValue) Project = await service.ConnectionProjectAsync(ProjectId.Value, ct);
            Records = await service.ListConnectionsAsync(ProjectId, Search, Status, Index, ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }
}
