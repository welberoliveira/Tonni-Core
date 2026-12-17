using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateWarrantiesModel(ClimateAftercare service, ClimatePortal portal) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? PageNumber { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public static IReadOnlyList<string> States { get; } = ["Rascunho", "A iniciar", "Vigente", "Vencida", "Arquivada"];
    public IReadOnlyList<ClimateWarrantyView> Rows { get; private set; } = [];
    public ClimateWarrantyView? Detail { get; private set; }
    public bool MayShare { get; private set; }
    public bool Manage => service.Manage;
    public string? Error { get; private set; }

    public string Link(string suffix = "", int? page = null) => QueryHelpers.AddQueryString($"{Request.PathBase}/garantias{suffix}",
        new Dictionary<string, string?> { ["q"] = Search, ["situacao"] = State,
            ["p"] = (page ?? Index) is > 1 and var index ? index.ToString(CultureInfo.InvariantCulture) : null });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? formato, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da garantia.");
        if (id.HasValue && formato == "pdf")
        {
            var file = await service.PdfAsync(id.Value, ct);
            return File(file.Content, "application/pdf");
        }
        if (id.HasValue) await LoadDetailAsync(id.Value, ct);
        else Rows = await service.WarrantiesAsync(Search, State, Index, ct);
        return Page();
    }

    public Task<IActionResult> OnPostEmitirAsync([FromRoute] Guid id, int version, CancellationToken ct) =>
        ChangeAsync(id, () => service.IssueAsync(id, version, ct), "Termo de garantia emitido.", ct);

    public Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool arquivar, string? motivo, CancellationToken ct) =>
        ChangeAsync(id, () => service.ArchiveAsync(id, version, arquivar, motivo, ct), arquivar ? "Garantia arquivada." : "Garantia restaurada.", ct);

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> change, string message, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados enviados.");
            await change();
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return await FailureAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await FailureAsync(id, error.Message, 409, ct); }
    }

    private async Task<IActionResult> FailureAsync(Guid id, string message, int status, CancellationToken ct)
    {
        await LoadDetailAsync(id, ct);
        Error = message;
        Response.StatusCode = status;
        return Page();
    }

    private async Task LoadDetailAsync(Guid id, CancellationToken ct)
    {
        Detail = await service.WarrantyAsync(id, ct);
        MayShare = Detail.Issued.HasValue && !Detail.Archived.HasValue && !Detail.OrderArchived && await portal.CanShareWarrantyAsync(id, ct);
    }
}
