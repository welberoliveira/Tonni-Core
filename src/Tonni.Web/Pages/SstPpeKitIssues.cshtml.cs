using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstPpeKitIssuesModel(SstPpe service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "kit")] public Guid? Kit { get; set; }
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? Worker { get; set; }
    public SstPpeKitIssueDetail? Detail { get; private set; }
    public IReadOnlyList<SstPpeKitIssueSummary> Rows { get; private set; } = [];
    public bool MayReport => service.CanReport;
    public bool MayManageSignatures => service.Administrator && service.CanReport;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string KitsPath => $"{Request.PathBase}/epis/kits";
    public string TabletBack => $"{Request.PathBase}{SstPpe.TabletPath}/{Worker:D}";
    public string DeliveryLink(Guid delivery) => $"{Request.PathBase}/epis/{delivery:D}"
        + (Worker is Guid worker ? $"?tablet=true&trabalhador={worker:D}" : "");
    public static string Code(ushort number) => RecordCode.Format(number, SstPpe.KitIssuePrefix);
    public string Link(string suffix = "", int? page = null) => QueryHelpers.AddQueryString(KitsPath + "/entregas" + suffix,
        new Dictionary<string, string?> { ["kit"] = Kit?.ToString("D"),
            ["trabalhador"] = Worker?.ToString("D"),
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(System.Globalization.CultureInfo.InvariantCulture) : null });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os vínculos da entrega.");
        if (id is Guid key) Detail = await LoadAsync(key, ct);
        else Rows = await service.KitIssuesAsync(Kit, Index, ct);
    }

    public async Task<IActionResult> OnGetFichaAsync([FromRoute] Guid id, CancellationToken ct)
    {
        if (Worker.HasValue) await LoadAsync(id, ct);
        var file = await service.KitReceiptAsync(id, ct);
        return File(file.Content, file.MediaType, file.Name);
    }

    private async Task<SstPpeKitIssueDetail> LoadAsync(Guid id, CancellationToken ct)
    {
        var record = await service.KitIssueAsync(id, ct);
        if (Worker is Guid worker && record.Receipt.WorkerId != worker) throw new MissingRecord();
        return record;
    }
}
