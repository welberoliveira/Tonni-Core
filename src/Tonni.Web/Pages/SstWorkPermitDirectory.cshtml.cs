using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstWorkPermitDirectoryModel(SstWorkPermits service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "visao")] public string? View { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimento")] public Guid? Establishment { get; set; }
    [BindProperty(SupportsGet = true, Name = "origem")] public string? Origin { get; set; }
    [BindProperty] public SstPermitAction Move { get; set; } = new();
    public string Root => Request.PathBase + SstWorkPermits.Path;
    public string Catalog => Request.PathBase + SstWorkPermits.CatalogPath;
    public SstPermitDetail? Detail { get; private set; }
    public SstPermitRow[] Rows { get; private set; } = [];
    public SstPermitCount[] Totals { get; private set; } = [];
    public SstChoice[] Sites { get; private set; } = [];
    public bool HasNext { get; private set; }
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public int Total(string state) => Totals.SingleOrDefault(row => row.Status == state)?.Total ?? 0;
    public string CurrentView => View is "historico" or "indicadores" ? View : "central";
    public bool MayExport => service.MayExport;
    public bool Administrator => service.Administrator;
    public DateTimeOffset Now => service.Now;
    public string Address(Guid id) => $"{Root}/{id:D}";
    public string ListUrl => Root + FilterQuery(CurrentView, CurrentPage);
    public string DetailUrl(Guid id) => Address(id) + FilterQuery(CurrentView, CurrentPage, includeOrigin: true);
    public string? OriginUrl => LocalReturn(Origin, SstWorkPermits.Path, SstWorkPermits.CatalogPath, "/empregadores", "/inventario-riscos");
    public string NewUrl => Root + "/novo" + QueryString.Create(new Dictionary<string, string?>
        { ["estabelecimento"] = Establishment?.ToString("D"), ["voltar"] = ListUrl }.Where(pair => pair.Value is not null));
    public string EditUrl(Guid id) => Address(id) + "/editar" + QueryString.Create("voltar", DetailUrl(id));
    public string ViewUrl(string view) => Root + FilterQuery(view, null);
    public string PageUrl(int page) => Root + FilterQuery(CurrentView, page);
    public string ReportUrl => Root + FilterQuery(CurrentView, null, "Relatorio");
    private SstPermitFilter Filter => new(Search, Establishment, Status, CurrentView);
    public bool MayEdit(SstPermitDetail row) => service.MayEdit(row.Permit);
    public bool IsReviewer(SstPermitDetail row) => service.IsReviewer(row.Permit);
    public bool MayClose(SstPermitDetail row) => service.MayClose(row.Permit);
    public bool MayCancel(SstPermitDetail row) => service.MayCancel(row.Permit);
    private QueryString FilterQuery(string view, int? page, string? handler = null, bool includeOrigin = false) => QueryString.Create(new Dictionary<string, string?>
    {
        ["visao"] = view == "central" ? null : view, ["q"] = Search, ["situacao"] = Status, ["estabelecimento"] = Establishment?.ToString("D"),
        ["p"] = page > 1 ? page.ToString() : null, ["handler"] = handler, ["origem"] = includeOrigin ? OriginUrl : null
    }.Where(pair => !string.IsNullOrEmpty(pair.Value)));

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        try
        {
            if (id is Guid key) Detail = await service.DetailAsync(key, ct);
            else
            {
                Sites = await service.SiteChoicesAsync(ct, includeArchived: true);
                (Rows, HasNext, Totals) = await service.ListAsync(Filter, CurrentPage, ct);
            }
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostEtapaAsync([FromRoute] Guid id, string acao, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da ação.");
            await service.ActAsync(id, acao, Move, ct);
            TempData["RegistroSalvo"] = SstWorkPermits.ActionLabel(acao) + ".";
            return LocalRedirect(DetailUrl(id));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            Detail = await service.DetailAsync(id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    public async Task<IActionResult> OnGetDocumentoAsync([FromRoute] Guid id, Guid? revisao, CancellationToken ct)
    {
        var file = await service.DocumentAsync(id, revisao, ct);
        return File(file.Content, file.MediaType, file.Name);
    }

    public async Task<IActionResult> OnGetRelatorioAsync(CancellationToken ct)
    {
        var file = await service.CsvAsync(Filter, ct);
        return File(file.Content, file.MediaType, file.Name);
    }
}
