using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherRoutesModel(ExtinguisherRouting routing, Access access) : PageModel
{
    public ExtinguisherRouteDetail? Detail { get; private set; }
    public ExtinguisherRoutePage Routes { get; private set; } = new([], false);
    public bool MayManage => access.Unit.Administrator;
    public string? Error { get; private set; }

    [BindProperty(SupportsGet = true, Name = "data")] public DateOnly? Day { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "transportadora")] public Guid? Carrier { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;

    public async Task OnGetAsync(Guid? id, CancellationToken ct)
    {
        if (id.HasValue) Detail = await routing.DetailAsync(id.Value, ct);
        else
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da rota.");
            PageNumber = Math.Clamp(PageNumber, 1, 10000);
            Routes = await routing.ListAsync(Day, State, Search, PageNumber, ct, Carrier);
        }
    }

    public Task<IActionResult> OnPostDespacharAsync(Guid id, int version, CancellationToken ct) =>
        ChangeAsync(id, routing.DispatchAsync(id, version, ct), "Rota despachada.", ct);

    public Task<IActionResult> OnPostCancelarAsync(Guid id, int version, string? motivo, CancellationToken ct) =>
        ChangeAsync(id, routing.CancelAsync(id, version, motivo, ct), "Rota cancelada.", ct);

    public Task<IActionResult> OnPostConcluirAsync(Guid id, int version, CancellationToken ct) =>
        ChangeAsync(id, routing.CompleteAsync(id, version, ct), "Rota concluída.", ct);

    private async Task<IActionResult> ChangeAsync(Guid id, Task change, string notice, CancellationToken ct)
    {
        try
        {
            await change;
            TempData["RegistroSalvo"] = notice;
            return RedirectToPage("/ExtinguisherRoutes", new { id });
        }
        catch (InvalidData error) { Error = error.Message; Response.StatusCode = 400; }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = 409; }
        Detail = await routing.DetailAsync(id, ct);
        return Page();
    }
}
