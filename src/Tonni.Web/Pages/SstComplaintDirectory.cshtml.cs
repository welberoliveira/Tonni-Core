using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[RequestFormLimits(MultipartBodyLengthLimit = 3L * 1024 * 1024)]
public sealed class SstComplaintDirectoryModel(SstComplaints service, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "categoria")] public string? Category { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimento")] public Guid? Site { get; set; }
    [BindProperty] public SstComplaintAction Move { get; set; } = new(Guid.Empty, 0, null, false);
    [BindProperty] public IFormFile? Evidencia { get; set; }
    public SstComplaintSummary[] Rows { get; private set; } = [];
    public SstComplaintCount[] Counts { get; private set; } = [];
    public SstComplaintOption[] Sites { get; private set; } = [];
    public SstComplaintDetail? Detail { get; private set; }
    public bool HasNext { get; private set; }
    public bool Admin => access.Unit.Administrator;
    public string Root => Request.PathBase + SstComplaints.Path;
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Address(Guid id) => $"{Root}/{id:D}";
    private QueryString Query(int page, string? handler = null) => QueryString.Create(new Dictionary<string, string?>
    {
        ["q"] = Search, ["categoria"] = Category, ["situacao"] = Status, ["estabelecimento"] = Site?.ToString("D"),
        ["p"] = page > 1 ? page.ToString() : null, ["handler"] = handler
    }.Where(pair => !string.IsNullOrEmpty(pair.Value)));
    public string Link(int page) => Root + Query(page);
    public string Link(Guid id, string? handler = null) => Address(id) + Query(CurrentPage, handler);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        try
        {
            if (id is Guid key) Detail = await service.DetailAsync(key, ct);
            else
            {
                Sites = await service.SitesAsync(ct);
                (Rows, HasNext, Counts) = await service.ListAsync(new(Search, Category, Status, Site), CurrentPage, ct);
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
            await using var stream = Evidencia?.OpenReadStream();
            var upload = Evidencia is { Length: > 0 } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            await service.ActAsync(id, acao, Move, upload, ct);
            TempData["RegistroSalvo"] = SstComplaints.ActionLabel(acao) + ".";
            return LocalRedirect(Link(id));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            Detail = await service.DetailAsync(id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    public async Task<IActionResult> OnGetEvidenciaAsync([FromRoute] Guid id, Guid arquivo, CancellationToken ct)
    {
        var file = await service.EvidenceAsync(id, arquivo, ct);
        return File(file.Content, file.MediaType, file.Name);
    }
}
