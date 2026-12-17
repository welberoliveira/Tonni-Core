using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopCertificateFormModel(WorkshopCertificateLinks links) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "documento")] public Guid Document { get; set; }
    [BindProperty] public DateOnly ExpiresOn { get; set; }
    [BindProperty] public string? Observation { get; set; }
    [BindProperty] public int Version { get; set; }
    public WorkshopCertificateRow? Current { get; private set; }
    public IReadOnlyList<WorkshopCertificateSource> Choices { get; private set; } = [];
    public string Root => $"{Request.PathBase}{WorkshopCertificateLinks.Path}";
    public string Back => Current is null ? Root : $"{Root}/{Current.Id:D}";
    public string FormAddress => Current is null ? $"{Root}/novo" : $"{Back}/editar";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira a emissão selecionada.");
        if (id is null && Document != Guid.Empty && await links.ForDocumentAsync(Document, ct) is Guid existing)
            return LocalRedirect($"{Root}/{existing:D}");
        await LoadAsync(id, ct);
        if (Current is { } row)
        {
            Document = row.Source.Id;
            Observation = row.Observation;
            Version = row.Version;
        }
        ExpiresOn = Current is { } current && current.ExpiresOn >= WorkshopCertificateLinks.Today
            ? current.ExpiresOn : WorkshopCertificateLinks.Today.AddDays(30);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do formulário.");
            var link = await links.SaveAsync(id, new(Document, ExpiresOn, Observation, Version), ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Acesso atualizado." : "Acesso criado.";
            return LocalRedirect($"{Root}/{link:D}");
        }
        catch (InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        if (id is Guid link) Current = await links.ReadAsync(link, ct);
        else Choices = await links.ChoicesAsync(Document, ct);
    }
}
