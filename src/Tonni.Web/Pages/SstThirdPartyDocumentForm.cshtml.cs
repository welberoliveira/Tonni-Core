using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstThirdPartyDocumentFormModel(SstThirdPartyPortal portal) : RecordForm
{
    [BindProperty] public SstPortalDocumentInput Input { get; set; } = new(Guid.Empty, null, null, null, null, null);
    [BindProperty] public IFormFile? Attachment { get; set; }
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? Worker { get; set; }
    public SstArchiveDetail? Document { get; private set; }
    public SstPortalWorker? Person { get; private set; }
    public SstPortalCompany Company { get; private set; } = null!;
    public IReadOnlyList<string> Categories => portal.Categories;
    public string Root => $"{Request.PathBase}{SstThirdPartyAccess.Path}";
    public string FormAddress => Document is { } detail ? $"{Root}/documentos/{detail.Record.Id:D}/editar"
        : $"{Root}/documentos/novo" + (Worker.HasValue ? $"?trabalhador={Worker:D}" : "");
    public string Back => Document is { } detail ? $"{Root}/documentos/{detail.Record.Id:D}"
        : Root + "?aba=documentos" + (Worker.HasValue ? $"&trabalhador={Worker:D}" : "");

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        var row = Document?.Record;
        Input = new(Guid.NewGuid(), row is not null ? row.WorkerId : Worker, row?.Title, row?.Category, row?.StartsOn, row?.EndsOn, row?.Version ?? 0);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (!ModelState.IsValid) return FormError("Confira os campos do documento.");
        try
        {
            await using var stream = Attachment?.OpenReadStream();
            var upload = Attachment is { } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            var worker = Document is { } detail ? detail.Record.WorkerId : Worker;
            var saved = await portal.SaveDocumentAsync(id, Input with { Worker = worker }, upload, ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Revisão registrada." : "Documento cadastrado.";
            return LocalRedirect($"{Root}/documentos/{saved:D}");
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Company = await portal.CompanyAsync(ct);
        if (!ModelState.IsValid && Request.Method == "GET") throw new Tonni.Application.InvalidData("Confira o vínculo do documento.");
        if (id is Guid key)
        {
            Document = await portal.DocumentAsync(key, ct);
            if (!Document.CanEdit) throw new AccessDenied();
        }
        if ((Document is { } detail ? detail.Record.WorkerId : Worker) is Guid person) Person = await portal.WorkerAsync(person, ct);
    }
}
