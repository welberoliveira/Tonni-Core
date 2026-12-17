using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstCipaFormModel(SstCipa service) : RecordForm
{
    [BindProperty] public SstCipaInput Input { get; set; } = new();
    [BindProperty] public IFormFile? Documento { get; set; }
    public Guid? Id { get; private set; }
    public bool Editing => Id.HasValue;
    public string Root => $"{Request.PathBase}/cipa";
    public string Back => Id is Guid id ? $"{Root}/{id:D}" : Root;
    public string FormAddress => Editing ? Back + "/editar" : Root + "/novo";
    public IReadOnlyList<SstCipaSite> Sites { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromQuery] Guid? estabelecimento, CancellationToken ct)
    {
        service.Require();
        Id = id;
        if (id is Guid current)
        {
            var detail = await service.DetailAsync(current, ct);
            if (!detail.Cycle.Active || detail.Cycle.Status != SstCipa.Draft) return LocalRedirect(Back);
            Input = detail.Input with { Operation = Guid.NewGuid() };
        }
        else Input = new() { Operation = Guid.NewGuid(), Establishment = estabelecimento, NoticeDay = service.Today, RegistrationStart = service.Today,
            RegistrationEnd = service.Today.AddDays(14), ElectionDay = service.Today.AddDays(15), Opens = new(8, 0), Closes = new(17, 0), Seats = 1, Alternates = 1 };
        Sites = await service.SitesAsync(false, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do ciclo.");
            await using var stream = Documento?.OpenReadStream();
            var upload = Documento is { Length: > 0 } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            var saved = await service.SaveAsync(id, Input, upload, ct);
            TempData["RegistroSalvo"] = "Ciclo da CIPA salvo.";
            return LocalRedirect($"{Root}/{saved:D}");
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            Sites = await service.SitesAsync(false, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
}
