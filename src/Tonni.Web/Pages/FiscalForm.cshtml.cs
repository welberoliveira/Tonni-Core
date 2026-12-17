using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class FiscalFormModel(FiscalDocuments fiscal, Access access) : FiscalPageModel
{
    [BindProperty(SupportsGet = true, Name = "origem")] public string? Origin { get; set; }
    [BindProperty(SupportsGet = true, Name = "buscaOrigem")] public string? SourceSearch { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? DocumentType { get; set; }
    [BindProperty] public FiscalInput Input { get; set; } = new(Guid.Empty, null, null, null);
    public FiscalDetail? Detail { get; private set; }
    public IReadOnlyList<FiscalSource> Sources { get; private set; } = [];
    public FiscalPreview? Preview { get; private set; }
    public bool IsWorkshop => fiscal.IsWorkshop;
    public bool IsClimate => fiscal.IsClimate;
    public string CurrentBranch => access.Unit.Branch;
    public string Back => Detail is { } row ? Link($"/{row.Header.Id:D}") : Origin is { } source && Sources.Any(item => item.Key == source)
        ? SourceLink(source) ?? Link() : Link();

    public string Form(string? handler = null) => QueryHelpers.AddQueryString(Link(Detail is { } row ? $"/{row.Header.Id:D}/editar" : "/novo", handler: handler),
        new Dictionary<string, string?> { ["origem"] = Origin, ["buscaOrigem"] = SourceSearch });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        fiscal.RequireIssue();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem informada.");
        if (id.HasValue)
        {
            Detail = await fiscal.GetAsync(id.Value, 1, ct);
            if (Detail.Header.Archived) return LocalRedirect(Back);
            Input = new(Guid.NewGuid(), Detail.Header.Kind, Detail.Snapshot.Item.Source, Detail.Header.Environment, Detail.Header.Version,
                ServiceCode: Detail.Snapshot.ClimateService?.Code, ServiceDescription: Detail.Snapshot.ClimateService?.Description);
        }
        else
        {
            Sources = await fiscal.SourcesAsync(SourceSearch, Origin, ct);
            var source = Sources.SingleOrDefault(item => item.Key == Origin);
            var kind = IsClimate ? FiscalDocuments.Services : IsWorkshop && DocumentType is FiscalDocuments.Goods or FiscalDocuments.Services ? DocumentType
                : source?.DocumentKind ?? (source?.Kind == FiscalDocuments.SupplySource ? FiscalDocuments.Services : FiscalDocuments.Goods);
            var defaultCode = IsClimate ? (await fiscal.ClimateConfigurationAsync(ct)).Input.ServiceCode : null;
            Input = new(Guid.NewGuid(), kind, source?.Key, FiscalDocuments.Sandbox, ServiceCode: defaultCode);
        }
        return Page();
    }

    public Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid? id, CancellationToken ct) => ApplyAsync(id, true, ct);
    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => ApplyAsync(id, false, ct);

    private async Task<IActionResult> ApplyAsync(Guid? id, bool preview, CancellationToken ct)
    {
        fiscal.RequireIssue();
        if (id.HasValue) Detail = await fiscal.GetAsync(id.Value, 1, ct);
        else Sources = await fiscal.SourcesAsync(SourceSearch, Input.Source, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da preparação fiscal.");
            if (preview)
            {
                Preview = await fiscal.PreviewAsync(id, Input, ct);
                Input = Input with { Fingerprint = Preview.Fingerprint };
                ModelState.Remove("Input.Fingerprint");
                return Page();
            }
            var saved = await fiscal.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Rascunho fiscal salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }
}
