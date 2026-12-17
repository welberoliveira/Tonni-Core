using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateOwnAccountDirectoryModel(ClimateOwnAccounts service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "aba")] public string? Tab { get; set; }
    public ClimateOwnAccountPage? Directory { get; private set; }
    public ClimateOwnAccountRow? Detail { get; private set; }
    public string DirectoryPath => Request.PathBase + ClimateOwnAccounts.Path;
    public string Link(string suffix = "", string? tab = null, int? page = null) => QueryHelpers.AddQueryString(DirectoryPath + suffix,
        new Dictionary<string, string?> { ["aba"] = tab ?? Tab, ["q"] = Search, ["p"] = (page ?? PageNumber)?.ToString() });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid key) Detail = await service.GetAsync(key, ct);
        else Directory = await service.ListAsync(Tab, Search, PageNumber ?? 1, ct);
    }

    public async Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a versão da solicitação.");
            await service.CancelAsync(id, version, ct);
            TempData["RegistroSalvo"] = "Solicitação cancelada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { return await FailAsync(id, error.Message, 409, ct); }
        catch (InvalidData error) { return await FailAsync(id, error.Message, 400, ct); }
    }

    private async Task<IActionResult> FailAsync(Guid id, string message, int status, CancellationToken ct)
    {
        Detail = await service.GetAsync(id, ct);
        return FormError(message, status);
    }
}
