using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateSitePmocPageModel(ClimateSitePmocs service, ClimateMaintenancePlans maintenance) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "local")] public Guid? Place { get; set; }
    public ClimateSitePmocPage? Directory { get; private set; }
    public ClimateSitePmocDetail? Detail { get; private set; }
    public ClimateSitePmocPreview? Preview { get; private set; }
    public IReadOnlyDictionary<Guid, ClimateMaintenanceSuggestion> Suggestions { get; private set; } = new Dictionary<Guid, ClimateMaintenanceSuggestion>();
    public bool Manage => service.Manage;
    public Guid Operation { get; } = Guid.NewGuid();

    private string Base => $"{Request.PathBase}{ClimateSitePmocs.Path}";
    public string Link(string suffix = "", int? page = null) => QueryHelpers.AddQueryString(Base + suffix, new Dictionary<string, string?>
    {
        ["q"] = Search, ["situacao"] = State, ["local"] = Place?.ToString("D"), ["p"] = page?.ToString()
    });

    public async Task OnGetAsync(Guid? id, bool previa, CancellationToken ct)
    {
        if (id is Guid key)
        {
            Detail = await service.ReadAsync(key, PageNumber ?? 1, ct);
            if (previa)
            {
                Preview = await service.PreviewAsync(key, ct);
                if (!Detail.Plan.Archived && Preview.Lines.Count > 0)
                    Suggestions = await maintenance.SuggestionsWithoutRoutinesAsync(Detail.Data.Equipment ?? [], ct);
            }
        }
        else Directory = await service.ListAsync(Search, State, Place, PageNumber ?? 1, ct);
    }

    public Task<IActionResult> OnPostEmitirAsync(Guid id, Guid operation, int version, string? digest, bool confirm, CancellationToken ct) =>
        ChangeAsync(id, true, "PMOC emitido. O PDF está no histórico.", async () =>
        {
            if (!confirm) throw new Tonni.Application.InvalidData("Confirme os dados da prévia antes de emitir.");
            await service.IssueAsync(id, new(operation, version, digest), ct);
        }, ct);

    public Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool archived, CancellationToken ct) =>
        ChangeAsync(id, false, archived ? "PMOC arquivado." : "PMOC restaurado.", () => service.SetArchivedAsync(id, version, archived, ct), ct);

    public Task<IActionResult> OnPostRevogarAsync(Guid id, Guid edition, int version, string? reason, CancellationToken ct) =>
        ChangeAsync(id, false, "Emissão revogada.", () => service.RevokeAsync(id, edition, new(version, reason), ct), ct);

    public async Task<IActionResult> OnGetPdfAsync(Guid id, Guid edition, CancellationToken ct)
    {
        var file = await service.DownloadAsync(id, edition, ct);
        return File(file.Content, "application/pdf", file.Name);
    }

    private async Task<IActionResult> ChangeAsync(Guid id, bool preview, string message, Func<Task> action, CancellationToken ct)
    {
        try
        {
            await action();
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await OnGetAsync(id, preview, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, preview, ct); return FormError(error.Message, 409); }
    }
}
