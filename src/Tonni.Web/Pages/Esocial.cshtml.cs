using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;
public sealed class EsocialModel(EsocialQueue queue) : PageModel
{
    public Guid Order { get; private set; }
    public IReadOnlyList<EsocialJobView> Jobs { get; private set; } = [];
    public EsocialOrderReadiness Readiness { get; private set; } = default!;
    public async Task OnGetAsync(Guid id, CancellationToken ct)
    {
        Order = id;
        Readiness = await queue.ReadinessAsync(id, ct);
        Jobs = await queue.ForOrderAsync(id, ct);
    }

    public async Task<IActionResult> OnPostEnviarAsync(Guid id, IFormFile? lote, CancellationToken ct)
    {
        if (lote is null || lote.Length > 1_500_000) throw new InvalidData("Selecione o lote XML assinado de até 1,5 MB.");
        using var reader = new StreamReader(lote.OpenReadStream());
        await queue.QueueAsync(id, "esocial.envio", await reader.ReadToEndAsync(ct), ct);
        return RedirectToPage(new { id });
    }
    public async Task<IActionResult> OnPostConsultarAsync(Guid id, string? protocolo, CancellationToken ct)
    {
        await queue.QueueAsync(id, "esocial.consulta", protocolo?.Trim() ?? "", ct);
        return RedirectToPage(new { id });
    }
}
