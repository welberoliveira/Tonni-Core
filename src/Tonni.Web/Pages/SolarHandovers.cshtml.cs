using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarHandoversModel(SolarEngineering service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "projeto")] public Guid? Project { get; set; }
    public SolarPage<SolarHandoverView> Results { get; private set; } = new([], false);
    public SolarHandoverView? Detail { get; private set; }
    public bool MayManage => service.Manage;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public Guid Operation { get; } = Guid.NewGuid();
    public string Root => Request.PathBase + SolarEngineering.DeliveryPath;
    public string NewLink => Project is Guid id ? $"{Root}/novo?projeto={id:D}" : Root + "/novo";
    public string List(int page) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
        { ["projeto"] = Project?.ToString("D"), ["q"] = Search, ["arquivados"] = Archived ? "true" : null, ["p"] = page.ToString() });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue) Detail = await service.ReadHandoverAsync(id.Value, ct);
        else Results = await service.ListHandoversAsync(Project, Search, Archived, Index, ct);
    }

    public async Task<IActionResult> OnPostConfirmarAsync([FromRoute] Guid id, int version, Guid operation, CancellationToken ct)
    {
        try
        {
            var result = await service.ConfirmHandoverAsync(id, version, operation, ct);
            TempData["RegistroSalvo"] = result.Registered ? "Entrega registrada." : result.Pending
                ? "Entrega encaminhada para aprovação." : "A regra de transição manteve a etapa em aberto.";
            return LocalRedirect($"{Root}/{id:D}");
        }
        catch (InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            await service.SetHandoverActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Ficha restaurada." : "Ficha arquivada.";
            return LocalRedirect($"{Root}/{id:D}");
        }
        catch (InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnGetComprovanteAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var file = await service.HandoverProofAsync(id, ct);
        return File(file.Content, file.Media, file.Name);
    }

    public async Task<IActionResult> OnGetPreviaAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var file = await service.PreviewHandoverAsync(id, ct);
        return File(file.Content, file.Media, file.Name);
    }
}
