using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstPpeKitsModel(SstPpe service) : RecordForm
{
    public SstPpeKitDetail? Detail { get; private set; }
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? Worker { get; set; }
    public SstPpeTabletWorker? TabletWorker { get; private set; }
    public IReadOnlyList<SstPpeKit> Rows { get; private set; } = [];
    public bool Administrator => service.Administrator;
    public string BasePath => $"{Request.PathBase}/epis/kits";
    public string TabletBack => $"{Request.PathBase}{SstPpe.TabletPath}/{Worker:D}";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public static string Code(ushort number) => RecordCode.Format(number, SstPpe.KitPrefix);
    public string Link(string suffix = "", int? page = null) => QueryHelpers.AddQueryString(BasePath + suffix,
        new Dictionary<string, string?> { ["q"] = Search, ["arquivados"] = Archived ? "true" : null,
            ["trabalhador"] = Worker?.ToString("D"),
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de kits.");
        if (Worker is Guid worker) TabletWorker = await service.TabletWorkerAsync(worker, ct);
        if (id is Guid key) Detail = await service.KitAsync(key, ct);
        else Rows = await service.KitsAsync(Search, Archived, Index, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        await service.SetKitActiveAsync(id, version, active, ct);
        TempData["RegistroSalvo"] = active ? "Kit restaurado." : "Kit arquivado.";
        return LocalRedirect(Link($"/{id:D}"));
    }
}
