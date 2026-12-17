using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopCounterFormModel(WorkshopCounter counter, WorkshopReceivables receivables, WorkshopServiceCatalog catalog) : WorkshopCounterPageModel
{
    [BindProperty] public WorkshopCounterInput Input { get; set; } = new(Guid.NewGuid(), null, null, null, null, [new(null, null, "1", null)]);
    public WorkshopCounterDetail? Detail { get; private set; }
    public WorkshopCounterPreview? Preview { get; private set; }
    public IReadOnlyList<ReceivableClient> Clients { get; private set; } = [];
    public IReadOnlyList<WorkshopCounterMaterial> Materials { get; private set; } = [];
    public IReadOnlyList<WorkshopCatalogServiceRow> Services { get; private set; } = [];
    public IReadOnlyList<string> Methods { get; private set; } = [];
    public string Back(Guid? id = null) => Link(id is Guid key ? $"/{key:D}" : "");
    public string FormAction(string? handler = null) => Link(Detail is { } edited ? $"/{edited.Sale.Id:D}/editar" : "/novo", handler: handler);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        counter.Require(true);
        if (id.HasValue)
        {
            Detail = await counter.DetailAsync(id.Value, ct);
            if (Detail.Sale.Status != WorkshopCounter.Draft) return LocalRedirect(Back(id));
            var values = Detail.Values;
            Input = new(Guid.Empty, Detail.ClientId, values.Reference, values.Method, Invariant(values.Discount),
                values.Items.Select(row => new WorkshopCounterItemInput(row.Material, row.MaterialId is null ? row.Description : null,
                    Invariant(row.Quantity), Invariant(row.UnitPrice), row.Catalog?.Id)).ToArray(), Detail.Sale.Version);
        }
        await LoadAsync(ct);
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => ProcessAsync(id, false, ct);
    public Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid? id, CancellationToken ct) => ProcessAsync(id, true, ct);

    private async Task<IActionResult> ProcessAsync(Guid? id, bool preview, CancellationToken ct)
    {
        counter.Require(true);
        if (id.HasValue) Detail = await counter.DetailAsync(id.Value, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da venda.");
            if (preview)
            {
                Preview = await counter.PreviewAsync(id, Input, ct);
                await LoadAsync(ct);
                return Page();
            }
            var saved = await counter.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Rascunho da venda salvo.";
            return LocalRedirect(Back(saved));
        }
        catch (InvalidData error) { await LoadAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Clients = await receivables.ClientsAsync(ct);
        Materials = await counter.MaterialOptionsAsync(ct);
        Services = await catalog.ChoicesAsync(ct);
        Methods = await counter.MethodOptionsAsync(ct);
    }

    private static string Invariant(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
