using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class IntegrationFormModel(CompanyIntegrations integrations, Access access) : IntegrationPage(integrations)
{
    [BindProperty] public IntegrationInput Input { get; set; } = new(Guid.Empty, null, null, null);
    public IntegrationDetail? Detail { get; private set; }
    public IntegrationPreview? Preview { get; private set; }
    public IReadOnlyList<IntegrationConnector> Catalog => Integrations.Catalog;
    public string Address(string? handler = null) => Link(Detail is null ? "/novo" : $"/{Detail.Item.Record.Id:D}/editar", handler: handler);
    public string Back => Link(Detail is null ? "" : $"/{Detail.Item.Record.Id:D}");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? conector, CancellationToken ct)
    {
        LoadUnits();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a unidade informada.");
        Branch ??= access.BranchId;
        if (id.HasValue)
        {
            Detail = await Integrations.DetailAsync(id.Value, Branch, ct);
            var record = Detail.Item.Record;
            if (!record.Active) return LocalRedirect(Back);
            Input = new(Guid.NewGuid(), record.Connector, record.Environment, record.Reference, record.Version);
        }
        else
        {
            var directory = await Integrations.ListAsync(Branch, ct);
            if (directory.Rows.FirstOrDefault(row => row.Connector.Key == conector) is { } existing)
                return LocalRedirect(Link($"/{existing.Record.Id:D}"));
            Input = new(Guid.NewGuid(), conector, IntegrationCatalog.Demo, null);
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => ProcessAsync(id, false, ct);
    public Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid? id, CancellationToken ct) => ProcessAsync(id, true, ct);

    private async Task<IActionResult> ProcessAsync(Guid? id, bool preview, CancellationToken ct)
    {
        LoadUnits();
        if (id.HasValue) Detail = await Integrations.DetailAsync(id.Value, Branch, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da configuração.");
            if (preview)
            {
                Preview = await Integrations.PreviewAsync(id, Branch, Input, ct);
                return Page();
            }
            var saved = await Integrations.SaveAsync(id, Branch, Input, ct);
            TempData["RegistroSalvo"] = "Configuração salva.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }
}
