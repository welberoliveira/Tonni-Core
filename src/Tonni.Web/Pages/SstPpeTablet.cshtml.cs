using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPpeTabletModel(SstPpe service) : SstPpePage(service)
{
    public SstPpeTabletSearch? Candidates { get; private set; }
    public SstPpeTabletRecord? Detail { get; private set; }
    public string TabletRoot => Request.PathBase + SstPpe.TabletPath;
    public string RecordLink(int page) => $"{TabletRoot}/{Detail!.Worker.Id:D}?p={page}";
    public string DeliveryLink(string suffix, bool close = false) =>
        $"{BasePath}{suffix}?tablet=true&trabalhador={Detail!.Worker.Id:D}{(close ? "#baixa" : "")}";

    public async Task OnGetAsync([FromRoute] Guid? trabalhador, CancellationToken ct)
    {
        Ppe.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o trabalhador e a página da ficha.");
        if (trabalhador is Guid id) Detail = await Ppe.TabletRecordAsync(id, Index, ct);
    }

    public async Task<IActionResult> OnPostBuscarAsync(string? identificacao, CancellationToken ct)
    {
        try
        {
            Candidates = await Ppe.FindTabletWorkersAsync(identificacao, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }
}
