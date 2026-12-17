using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopInboundInvoiceFormModel(WorkshopInboundInvoices service) : RecordForm
{
    [BindProperty] public IFormFile? Arquivo { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public Guid? PurchaseId { get; set; }
    [BindProperty] public string? Note { get; set; }
    [BindProperty(SupportsGet = true, Name = "compra")] public string? PurchaseSearch { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "ambiente")] public string? Environment { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    public WorkshopInboundInvoiceDetail? Detail { get; private set; }
    public IReadOnlyList<WorkshopInboundPurchase> Purchases { get; private set; } = [];
    public string Back => Link(Detail is { } current ? $"/{current.Note.Id:D}" : "");
    public string Action => Link(Detail is { } current ? $"/{current.Note.Id:D}/editar" : "/nova");
    public string SearchAction => Request.PathBase + WorkshopInboundInvoices.Path + $"/{Detail?.Note.Id:D}/editar";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { } detail)
        {
            if (detail.Note.Archived) return LocalRedirect(Back);
            Version = detail.Note.Version;
            PurchaseId = detail.Note.PurchaseId;
            Note = detail.Note.Note;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail?.Note.Archived == true) return LocalRedirect(Back);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da importação.");
            if (id.HasValue)
            {
                await service.ReviewAsync(id.Value, new(Version, PurchaseId, Note), ct);
                TempData["RegistroSalvo"] = "Conferência salva.";
                return LocalRedirect(Back);
            }

            if (Request.Form.Files.Count != 1) throw new InvalidData("Envie um XML por importação.");
            var saved = await service.ImportAsync(await FiscalApi.ReadNfeAsync(Arquivo, ct), ct);
            TempData["RegistroSalvo"] = "XML disponível na carteira.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        service.Require();
        if (id is not Guid current) return;
        Detail = await service.GetAsync(current, ct);
        if (!Detail.Note.Archived) Purchases = await service.PurchaseChoicesAsync(Detail.Note, PurchaseSearch, ct);
    }

    private string Link(string suffix)
    {
        var path = WorkshopInboundInvoiceDirectoryModel.Address(Request, suffix, Search, Status, Environment, From, To, PageNumber);
        return suffix.EndsWith("/editar", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(PurchaseSearch)
            ? QueryHelpers.AddQueryString(path, "compra", PurchaseSearch) : path;
    }
}
