using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstExposureFormModel(SstExposureRecords service) : RecordForm
{
    [BindProperty] public SstExposureInput Input { get; set; } = new(Guid.Empty, Guid.Empty, Guid.Empty);
    [BindProperty(Name = "voltar", SupportsGet = true)] public string? Return { get; set; }
    public SstExposureDetail? Detail { get; private set; }
    public IReadOnlyList<SstEmployerSiteOption> Sites { get; private set; } = [];
    public bool MayManage => service.MayManage;
    public bool Clinical => service.MaySeeSeverity;
    public bool ShowingDetail { get; private set; }
    public bool ScopeChanged => Input.Company != service.Company || Input.Branch != service.Branch;
    public string BasePath => Request.PathBase + SstExposureRecords.Path;

    public string PanelLink
    {
        get
        {
            var panel = Request.PathBase + SstCompanyDashboard.Path;
            if (Return is { Length: <= 2048 } target && Url.IsLocalUrl(target)
                && (target == panel || target.StartsWith(panel + "?", StringComparison.Ordinal))) return target + "#taxas-acidentes";
            return Detail is { Current: var row }
                ? QueryHelpers.AddQueryString(panel, new Dictionary<string, string?>
                {
                    ["pai"] = row.Establishment.ToString("D"), ["periodo"] = "datas",
                    ["de"] = SstAgendaPage.Iso(row.From), ["ate"] = SstAgendaPage.Iso(row.Through)
                }) + "#taxas-acidentes"
                : panel + "#taxas-acidentes";
        }
    }

    public string RecordLink(Guid id, bool edit = false) =>
        QueryHelpers.AddQueryString(BasePath + $"/{id:D}" + (edit ? "/editar" : ""),
            new Dictionary<string, string?> { ["voltar"] = Return });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? pai, DateOnly? de, DateOnly? ate, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        ShowingDetail = id.HasValue && !Request.Path.Value!.EndsWith("/editar", StringComparison.OrdinalIgnoreCase);
        service.Require(manage: !ShowingDetail);
        if (!ModelState.IsValid) return FormError("Confira o estabelecimento e o período.");
        await LoadAsync(id, ct);
        var current = Detail?.Current;
        Input = current is null
            ? new(Guid.NewGuid(), service.Company, service.Branch, pai, de, ate ?? SstEsocialProfiles.Today)
            : new(Guid.NewGuid(), service.Company, service.Branch, current.Establishment, current.From, current.Through,
                current.Hours.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")), current.Reference,
                current.LostDays, current.DebitedDays, current.Version, current.Archived);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        service.Require(manage: true);
        if (id.HasValue && !Request.Path.Value!.EndsWith("/editar", StringComparison.OrdinalIgnoreCase)) return NotFound();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da apuração.");
            var saved = await service.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Apuração salva.";
            return LocalRedirect(RecordLink(saved.Id));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            if (!ScopeChanged) await LoadAsync(id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        if (id is Guid record) Detail = await service.ReadAsync(record, ct);
        else Sites = await service.SitesAsync(ct);
    }
}
