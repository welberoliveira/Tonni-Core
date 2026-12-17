using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class WaterCounterPageModel : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Root => $"{Request.PathBase}/balcao";
    public string Link(string suffix = "", int? page = null, string? handler = null) => QueryHelpers.AddQueryString(Root + suffix,
        new Dictionary<string, string?> { ["q"] = Search, ["inicio"] = WorkshopReceivablePage.Iso(From), ["fim"] = WorkshopReceivablePage.Iso(To),
            ["situacao"] = State, ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler });
}

public sealed class WaterCounterDirectoryModel(WaterCounterSales sales) : WaterCounterPageModel
{
    public WaterCounterRow? Detail { get; private set; }
    public WaterCounterPage? Results { get; private set; }
    public bool MayCancel => sales.MayCancel;
    public string? Reason { get; private set; }

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da venda.");
        if (id.HasValue) Detail = await sales.GetAsync(id.Value, ct);
        else Results = await sales.ListAsync(new(Search, From, To, State, Index), ct);
    }

    public async Task<IActionResult> OnGetComprovanteAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var file = await sales.ReceiptAsync(id, ct);
        Response.Headers.CacheControl = "no-store";
        return File(file.Content, "application/pdf", file.Name);
    }

    public async Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, string? reason, CancellationToken ct)
    {
        Reason = reason;
        try
        {
            await sales.CancelAsync(id, version, reason, ct);
            TempData["RegistroSalvo"] = "Venda cancelada e estoque recomposto.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error)
        {
            Detail = await sales.GetAsync(id, ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
        catch (Tonni.Application.InvalidData error)
        {
            Detail = await sales.GetAsync(id, ct);
            return FormError(error.Message);
        }
    }
}
