using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstTrainingRequestPassesModel(SstTrainingRequestPortal portal, SstStructure structure) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Site { get; set; }
    public SstTrainingPassRow? Detail { get; private set; }
    public SstTrainingPassRow[] Rows { get; private set; } = [];
    public IReadOnlyList<SstChoice> Sites { get; private set; } = [];
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Link(string suffix = "", int? number = null, string? handler = null) =>
        QueryHelpers.AddQueryString(Request.PathBase + SstTrainingRequestPortal.Path + suffix, new Dictionary<string, string?>
        {
            ["pai"] = Site?.ToString("D"), ["p"] = (number ?? Index) > 1 ? (number ?? Index).ToString() : null, ["handler"] = handler
        });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid existing) Detail = await portal.DetailAsync(existing, ct);
        else
        {
            Rows = await portal.ListAsync(Site, Index, ct);
            Sites = await structure.OptionsAsync(SstStructure.Groups, ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostRevogarAsync([FromRoute] Guid id, int versao, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Atualize a ficha antes de revogar.");
            await portal.RevokeAsync(id, versao, ct);
            TempData["RegistroSalvo"] = "Código revogado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (InvalidData error)
        {
            Detail = await portal.DetailAsync(id, ct);
            return FormError(error.Message);
        }
    }
}
