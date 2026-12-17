using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[RequestFormLimits(MultipartBodyLengthLimit = 3L * 1024 * 1024)]
public sealed class SstComplaintFormModel(SstComplaints service) : RecordForm
{
    [BindProperty] public SstComplaintInput Input { get; set; } = new(Guid.Empty, 0, null, null, null, false);
    [BindProperty] public IFormFile? Evidencia { get; set; }
    public Guid? Id { get; private set; }
    public bool Editing => Id.HasValue;
    public SstComplaintOption[] Sites { get; private set; } = [];
    public string Root => Request.PathBase + SstComplaints.Path;
    public string Back => Id is Guid id ? $"{Root}/{id:D}" : Root;
    public string FormAddress => Editing ? Back + "/editar" : Root + "/novo";
    public string? OriginalStatement { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Id = id;
        Sites = await service.SitesAsync(ct);
        if (id is Guid key)
        {
            var row = await service.DetailAsync(key, ct);
            if (row.Summary.Status != SstComplaints.Received) return LocalRedirect(Back);
            OriginalStatement = row.Statement;
            Input = new(Guid.NewGuid(), row.Version, row.Summary.Category, null, row.Summary.Site, false);
        }
        else Input = Input with { Operation = Guid.NewGuid() };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do registro.");
            await using var stream = Evidencia?.OpenReadStream();
            var upload = Evidencia is { Length: > 0 } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            var saved = await service.SaveAsync(id, Input, upload, ct);
            TempData["RegistroSalvo"] = "Registro reservado salvo.";
            return LocalRedirect($"{Root}/{saved:D}");
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            Sites = await service.SitesAsync(ct);
            if (id is Guid key) OriginalStatement = (await service.DetailAsync(key, ct)).Statement;
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
}
