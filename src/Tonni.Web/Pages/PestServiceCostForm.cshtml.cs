using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestServiceCostFormModel(PestReports reports) : RecordForm
{
    public Guid? Selected { get; private set; }
    [BindProperty] public string? Service { get; set; }
    [BindProperty] public string? Minimum { get; set; }
    [BindProperty] public string? PerArea { get; set; }
    [BindProperty] public int Version { get; set; }
    public string Back => Request.PathBase + PestReports.ProductCostPath + "/servicos";
    public string FormAddress => Back + (Selected is Guid id ? $"/{id:D}/editar" : "/novo");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        reports.RequireProductCosts();
        Selected = id;
        if (id is Guid key)
        {
            var row = await reports.ServiceCostAsync(key, ct);
            if (!row.Active) return LocalRedirect(Back + "?arquivados=true");
            var culture = CultureInfo.GetCultureInfo("pt-BR");
            (Service, Minimum, PerArea, Version) = (row.Name, row.Minimum.ToString("0.00", culture), row.PerArea.ToString("0.0000", culture), row.Version);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        reports.RequireProductCosts();
        Selected = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da referência.");
            await reports.SaveServiceCostAsync(id, new(Service, CommercialNumber.Parse(Minimum, "Mínimo por visita"),
                CommercialNumber.Parse(PerArea, "Referência por m²"), Version), ct);
            return LocalRedirect(Back);
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }
}
