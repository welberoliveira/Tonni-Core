using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateWarrantyPolicyFormModel(ClimateAftercare service) : RecordForm
{
    [BindProperty] public ClimateWarrantyPolicyInput Input { get; set; } = new(Guid.NewGuid(), null, 90, null, false);
    public Guid? EditId { get; private set; }
    public string BasePath => $"{Request.PathBase}/garantias/regras";
    public string FormPath => BasePath + (EditId.HasValue ? $"/{EditId:D}/editar" : "/nova");

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require(true);
        EditId = id;
        if (id is Guid record)
        {
            var row = await service.PolicyAsync(record, ct);
            Input = new(row.Id, row.Kind, row.Days, row.Conditions, row.Enabled, row.Version);
        }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require(true);
        EditId = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da regra.");
            await service.SavePolicyAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Regra de garantia salva.";
            return LocalRedirect(BasePath);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
