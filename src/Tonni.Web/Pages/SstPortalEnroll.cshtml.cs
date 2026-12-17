using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPortalEnrollModel(SstPortal service) : SstPortalPage(service)
{
    [BindProperty(SupportsGet = true)] public Guid? Curso { get; set; }
    [BindProperty] public Guid Trabalhador { get; set; }
    [BindProperty] public Guid Operacao { get; set; }
    [BindProperty] public int Dias { get; set; } = 30;
    public SstPortalOption[] Courses { get; private set; } = [];
    public SstPortalOption[] Workers { get; private set; } = [];
    public SstPortalIssued? Issued { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Operacao = Guid.NewGuid();
        await LoadAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || !Curso.HasValue) throw new InvalidData("Selecione o curso e o trabalhador.");
            Issued = await Portal.EnrollAsync(new(Curso.Value, Trabalhador, Dias, Operacao), ct);
            return Page();
        }
        catch (InvalidData error)
        {
            await LoadAsync(ct);
            return FormError(error.Message);
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Courses = await Portal.PublishedAsync(ct);
        if (Curso is Guid id && Courses.Any(item => item.Id == id)) Workers = await Portal.WorkersAsync(id, ct);
    }
}
