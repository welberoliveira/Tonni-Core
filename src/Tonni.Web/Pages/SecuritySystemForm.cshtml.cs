using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecuritySystemFormModel(SecurityOperations service, CompanyService company) : SecurityRecordForm
{
    [BindProperty] public SecuritySystemInput Input { get; set; } = new(Guid.Empty, "", "", null, null, null, null, null);
    [BindProperty(SupportsGet = true, Name = "unidade")] public Guid? SiteFilter { get; set; }
    public SystemRow? Detail { get; private set; }
    public SiteRow? OriginSite { get; private set; }
    public IReadOnlyList<SecurityOption> Sites { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { } row)
        {
            if (!row.System.Active) return RedirectToPage("/SecuritySystems", new { id, unidade = SiteFilter });
            var system = row.System;
            Input = new(system.SiteId, system.Name, system.Kind, system.Points, system.Technology, system.Connection, system.WarrantyUntil,
                system.MonitoringReference, system.Version);
        }
        else if (SiteFilter.HasValue) Input = Input with { SiteId = SiteFilter.Value };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (OriginSite is { } site && Input.SiteId != site.Site.Id)
            return FormError("Confira a unidade de origem do sistema.");
        return await PersistAsync(() => service.SaveSystemAsync(id, Input, ct, ClientOrigin?.LocalId), "/SecuritySystems", "Sistema salvo.",
            OriginSite is null ? null : saved => LocalRedirect(ContinueClient("equipamentos", OriginSite.Site.Id, saved)));
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        service.Require();
        await LoadClientOriginAsync(id, company, ct);
        if (id.HasValue) Detail = await service.SystemAsync(id.Value, ct);
        else if (ClientOrigin is { } client)
        {
            if (SiteFilter is not Guid site) throw new MissingRecord();
            var row = await service.SiteAsync(site, ct);
            if (!row.Site.Active || row.Site.ClientUnitId != client.LocalId) throw new MissingRecord();
            OriginSite = row;
        }
        else Sites = await service.SiteOptionsAsync(ct);
    }
}
