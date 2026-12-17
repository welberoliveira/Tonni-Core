using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class PestDocumentPageModel(PestDocuments documents) : RecordForm
{
    protected PestDocuments Documents { get; } = documents;
    [BindProperty(Name = "ordem", SupportsGet = true)] public Guid? Order { get; set; }
    [BindProperty(Name = "tipo", SupportsGet = true)] public string? Kind { get; set; }
    [BindProperty(Name = "origem", SupportsGet = true)] public string? Origin { get; set; }
    [BindProperty(Name = "situacao", SupportsGet = true)] public string? State { get; set; }
    [BindProperty(Name = "inicio", SupportsGet = true)] public DateOnly? From { get; set; }
    [BindProperty(Name = "fim", SupportsGet = true)] public DateOnly? To { get; set; }
    public int PageIndex => Math.Clamp(PageNumber ?? 1, 1, 3000);
    public string Root => $"{Request.PathBase}/laudos";
    public string ApiRoot => $"{Request.PathBase}/api/v1/laudos";
    public bool MayWrite => Documents.MayWrite;
    public bool MayArchive => Documents.MayArchive;
    public bool MayViewContracts => Documents.MayViewContracts;

    public string Link(string suffix = "", int? page = null, string? handler = null, string? mode = null, bool returnToOrder = false) =>
        QueryHelpers.AddQueryString(Root + suffix, new Dictionary<string, string?>
        {
            ["ordem"] = Order?.ToString("D"), ["q"] = Search, ["tipo"] = Kind, ["origem"] = mode ?? Origin, ["situacao"] = State,
            ["inicio"] = PestVisitPageModel.Iso(From), ["fim"] = PestVisitPageModel.Iso(To),
            ["p"] = (page ?? PageIndex) > 1 ? (page ?? PageIndex).ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
            ["handler"] = handler, ["voltar"] = returnToOrder ? "ordem" : null
        });
}

public sealed class PestDocumentLibraryModel(PestDocuments documents) : PestDocumentPageModel(documents)
{
    public PestDocumentLibrary? Library { get; private set; }
    public PestDocumentDetail? Detail { get; private set; }
    public PestDocumentSource? Source { get; private set; }
    public bool CanEdit => Detail is { OrderArchived: false, Record.Archived: false, Record.RegisteredAt: null } && MayWrite;
    public bool CanPreview => Detail is { Files.Count: > 0 } || CanEdit && Detail?.Record.Mode == PestDocuments.Generated;

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da central de documentos.");
        if (id.HasValue) Detail = await Documents.DetailAsync(id.Value, ct);
        else
        {
            if (Order is Guid order) Source = await Documents.SourceAsync(order, ct);
            Library = await Documents.ListAsync(new(Search, Kind, State, Origin, Order, From, To), PageIndex, ct);
        }
    }

    public Task<IActionResult> OnPostRegistrarAsync([FromRoute] Guid id, int version, CancellationToken ct) =>
        ChangeAsync(id, () => Documents.RegisterAsync(id, version, ct), "Documento registrado. O arquivo ficará disponível no histórico.", ct);

    public Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct) =>
        ChangeAsync(id, () => Documents.SetActiveAsync(id, new(Active: active, Version: version), ct),
            active ? "Documento restaurado." : "Documento arquivado.", ct);

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> action, string message, CancellationToken ct)
    {
        try
        {
            await action();
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { Detail = await Documents.DetailAsync(id, ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { Detail = await Documents.DetailAsync(id, ct); return FormError(error.Message); }
    }
}
