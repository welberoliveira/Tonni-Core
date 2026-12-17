using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateSiteMaintenancePageModel(ClimateSiteMaintenance service, ClimateMaintenancePlans maintenance) : PageModel
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public string? Category { get; set; }
        public DateOnly? ValidUntil { get; set; }
        public string? Notes { get; set; }
        public bool IncludesCost { get; set; }
        public bool Signed { get; set; }
        public bool Confirmed { get; set; }
        public string? Digest { get; set; }

        public ClimateSiteMaintenanceInput ToInput() => new(Category, ValidUntil, IncludesCost, Notes, Signed);
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public ClimateSiteMaintenanceDirectory Directory { get; private set; } = null!;
    public ClimateSiteMaintenancePreview? Preview { get; private set; }
    public IReadOnlyDictionary<Guid, ClimateMaintenanceSuggestion> Suggestions { get; private set; } = new Dictionary<Guid, ClimateMaintenanceSuggestion>();
    public bool Reviewed { get; private set; }
    public string? Error { get; private set; }
    public bool Manage => service.Manage;
    public bool Finance => service.Finance;
    public string Address => $"{Request.PathBase}/locais/{Directory.Site.Id:D}{ClimateSiteMaintenance.Suffix}";
    public string Back => $"{Request.PathBase}/locais/{Directory.Site.Id:D}";

    public async Task OnGetAsync([FromRoute] Guid place, int? pagina, CancellationToken ct)
    {
        Directory = await service.ReadAsync(place, pagina ?? 1, ct);
        if (!Manage || !Directory.Site.Active) return;
        Input.Category = Directory.LastCategory;
        Input.ValidUntil = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddYears(1);
        await LoadPreviewAsync(place, ct);
    }

    private async Task LoadPreviewAsync(Guid place, CancellationToken ct)
    {
        Preview = await service.PreviewAsync(place, Input.ToInput(), ct);
        Suggestions = await maintenance.SuggestionsWithoutRoutinesAsync(Preview.Equipment.Select(item => item.Id).ToArray(), ct);
    }

    public async Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid place, CancellationToken ct)
    {
        Directory = await service.ReadAsync(place, 1, ct);
        return await ReviewAsync(place, ct);
    }

    public async Task<IActionResult> OnPostEmitirAsync([FromRoute] Guid place, CancellationToken ct)
    {
        Directory = await service.ReadAsync(place, 1, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados informados.");
            await service.IssueAsync(place, new(Input.Operation, Input.Digest, Input.ToInput(), Input.Confirmed), ct);
            TempData["RegistroSalvo"] = "Plano emitido. Abra o PDF no histórico.";
            return LocalRedirect(Address);
        }
        catch (InvalidData error) { return await ReviewAsync(place, ct, error.Message, 400); }
        catch (ConcurrentEdit error) { return await ReviewAsync(place, ct, error.Message, 409); }
    }

    public async Task<IActionResult> OnPostRevogarAsync([FromRoute] Guid place, Guid id, int? pagina, string? reason, CancellationToken ct)
    {
        Directory = await service.ReadAsync(place, pagina ?? 1, ct);
        try
        {
            await service.RevokeAsync(place, id, reason, ct);
            TempData["RegistroSalvo"] = "Emissão revogada. O arquivo original continua no histórico.";
            return LocalRedirect($"{Address}?pagina={Directory.Page}#emissao-{id:D}");
        }
        catch (InvalidData error) { Error = error.Message; Response.StatusCode = 400; }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = 409; }
        return Page();
    }

    public async Task<IActionResult> OnGetPdfAsync([FromRoute] Guid place, Guid id, CancellationToken ct)
    {
        var file = await service.DownloadAsync(place, id, ct);
        return File(file.Content, "application/pdf", file.Name);
    }

    private async Task<IActionResult> ReviewAsync(Guid place, CancellationToken ct, string? error = null, int status = 200)
    {
        if (!Manage) throw new AccessDenied();
        Input.Digest = null;
        Input.Confirmed = false;
        ModelState.Remove("Input.Digest");
        ModelState.Remove("Input.Confirmed");
        if (!ModelState.IsValid)
        {
            Error = error ?? "Confira os dados informados.";
            Response.StatusCode = 400;
            return Page();
        }
        try
        {
            await LoadPreviewAsync(place, ct);
            Input.Digest = Preview!.Digest;
            Reviewed = true;
            Error = error;
            Response.StatusCode = status != 200 ? status : Preview.Pending.Count == 0 ? 200 : 400;
        }
        catch (InvalidData invalid)
        {
            Error = invalid.Message;
            Response.StatusCode = 400;
        }
        return Page();
    }
}
