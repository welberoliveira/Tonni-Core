using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPpeSignedModel(SstPpeSignatures signatures, SstStructure structure) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? Worker { get; set; }
    public IReadOnlyList<SstPpeSigningProtocol> Rows { get; private set; } = [];
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string BasePath => $"{Request.PathBase}/epis/assinaturas";
    public string Link(int page) => QueryHelpers.AddQueryString(BasePath, new Dictionary<string, string?>
    { ["trabalhador"] = Worker?.ToString("D"), ["p"] = page > 1 ? page.ToString(System.Globalization.CultureInfo.InvariantCulture) : null });

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o filtro de trabalhador.");
        Rows = await signatures.SignedAsync(Worker, Index, ct);
        Workers = await structure.WorkerChoicesAsync(null, ct, activeOnly: false);
    }

    public async Task<IActionResult> OnGetProtocoloAsync(Guid assinatura, CancellationToken ct)
    {
        var file = await signatures.ReceiptAsync(assinatura, ct);
        return File(file.Content, file.MediaType, file.Name);
    }
}
