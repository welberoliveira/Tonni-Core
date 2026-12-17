using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstThirdPartyPortalModel(SstThirdPartyPortal portal) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? Worker { get; set; }
    [BindProperty(SupportsGet = true, Name = "aba")] public string? Tab { get; set; }
    public bool ShowDocuments => Worker.HasValue || Tab == "documentos";
    public SstPortalCompany Company { get; private set; } = null!;
    public SstPortalWorker? Person { get; private set; }
    public SstPortalWorkerPage? People { get; private set; }
    public SstArchivePage? Documents { get; private set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Root => $"{Request.PathBase}{SstThirdPartyAccess.Path}";

    public string Link(bool documents, int page = 1, Guid? worker = null) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["aba"] = documents ? "documentos" : null, ["trabalhador"] = worker?.ToString("D"), ["q"] = documents ? null : Search,
        ["p"] = page > 1 ? page.ToString(System.Globalization.CultureInfo.InvariantCulture) : null
    });

    public async Task OnGetAsync(CancellationToken ct)
    {
        Company = await portal.CompanyAsync(ct);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da área terceirizada.");
        if (ShowDocuments)
        {
            if (Worker is Guid id) Person = await portal.WorkerAsync(id, ct);
            Documents = await portal.DocumentsAsync(Worker, Index, ct);
        }
        else People = await portal.WorkersAsync(Search, Index, ct);
    }
}
