using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstCriticalActivityDirectoryModel(SstWorkPermits service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    public bool Administrator => service.Administrator;
    public string Root => Request.PathBase + SstWorkPermits.CatalogPath;
    public string PermitRoot => Request.PathBase + SstWorkPermits.Path;
    public SstCriticalActivity? Detail { get; private set; }
    public SstCriticalActivity[] Rows { get; private set; } = [];
    public bool HasNext { get; private set; }
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);
    private QueryString Filters(int page) => QueryString.Create(new Dictionary<string, string?>
        { ["p"] = page > 1 ? page.ToString() : null, ["q"] = Search, ["tipo"] = Kind, ["arquivados"] = Archived ? "true" : null }
        .Where(pair => !string.IsNullOrEmpty(pair.Value)));
    public string LinkPage(int page) => Root + Filters(page);
    public string DetailAddress(Guid id) => Address(id) + Filters(CurrentPage);
    public string FormUrl(Guid? id) => (id is Guid key ? Address(key) + "/editar" : Root + "/novo")
        + QueryString.Create("voltar", id is Guid current ? DetailAddress(current) : LinkPage(CurrentPage));
    public string Address(Guid id) => $"{Root}/{id:D}";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        try
        {
            if (id is Guid key) Detail = await service.ActivityAsync(key, ct);
            else (Rows, HasNext) = await service.ActivityListAsync(Search, Kind, Archived, CurrentPage, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            await service.SetActivityAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Atividade restaurada." : "Atividade arquivada.";
            return LocalRedirect(DetailAddress(id));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            Detail = await service.ActivityAsync(id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
}
