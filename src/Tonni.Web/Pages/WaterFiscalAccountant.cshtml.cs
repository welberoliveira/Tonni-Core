using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterFiscalAccountantModel(WaterFiscalAccountant accountant, FiscalDocuments fiscal) : RecordForm
{
    [BindProperty] public FiscalAccountantInput Input { get; set; } = new();
    public FiscalRow? Document { get; private set; }
    public FiscalAccountantPreview? Preview { get; private set; }
    public IReadOnlyList<FiscalAccountantHistory> History { get; private set; } = [];
    public string Root => $"{Request.PathBase}{WaterFiscalAccountant.Path}";
    public string Back => Document is null ? $"{Request.PathBase}/fiscal" : $"{Request.PathBase}/fiscal/{Document.Id:D}";
    public string Action(string handler) => QueryHelpers.AddQueryString(Root, "handler", handler);

    public async Task OnGetAsync([FromQuery(Name = "documento")] Guid? document, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o documento de origem.");
        await LoadAsync(document, ct);
        Input = Defaults(document);
    }

    public async Task<IActionResult> OnPostPreviaAsync(CancellationToken ct)
    {
        await LoadAsync(Input.Document, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do envio ao contador.");
            Preview = await accountant.PreviewAsync(Input, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }

    public async Task<IActionResult> OnPostConfirmarAsync(string? confirmation, Guid? document, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            await accountant.QueueAsync(confirmation, ct);
            TempData["RegistroSalvo"] = "Envio ao contador colocado na fila.";
            return LocalRedirect(document.HasValue ? QueryHelpers.AddQueryString(Root, "documento", document.Value.ToString("D")) : Root);
        }
        catch (Tonni.Application.InvalidData error) { return await ReviewAsync(document, error.Message, StatusCodes.Status400BadRequest, ct); }
        catch (ConcurrentEdit error) { return await ReviewAsync(document, error.Message, StatusCodes.Status409Conflict, ct); }
    }

    private FiscalAccountantInput Defaults(Guid? document) => new(Environment: Document?.Environment, Format: WaterFiscalAccountant.Pdf,
        From: new DateOnly(WaterPricing.Today.Year, WaterPricing.Today.Month, 1), To: WaterPricing.Today, Document: document);

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        History = await accountant.HistoryAsync(ct);
        if (id is Guid origin) Document = (await fiscal.GetAsync(origin, 1, ct)).Header;
    }

    private async Task<IActionResult> ReviewAsync(Guid? document, string error, int status, CancellationToken ct)
    {
        await LoadAsync(document, ct);
        Input = Defaults(document);
        return FormError(error, status);
    }
}
