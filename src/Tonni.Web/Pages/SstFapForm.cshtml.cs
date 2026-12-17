using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstFapFormModel(SstFapRecords service) : SstFapPage(service)
{
    [BindProperty] public SstFapInput Input { get; set; } = new(Guid.Empty, Guid.Empty, Guid.Empty);
    public IReadOnlyList<SstEmployerSiteOption> Sites { get; private set; } = [];
    public SstFapEntry? Current { get; private set; }
    public bool Editing { get; private set; }
    public bool ContextChanged { get; private set; }
    public string CancelLink => Current is { } row ? EntryLink(row.Establishment, row.Year) : PanelReturn ?? Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? site, [FromRoute] int? year, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Editing = site.HasValue;
        await LoadAsync(site, year, ct);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o estabelecimento e a vigência.");
        if (Current is { Archived: true }) return LocalRedirect(CancelLink);
        var scope = Scope;
        Input = Current is { } record
            ? new(Guid.NewGuid(), scope.Company, scope.Branch, record.Establishment, record.Year, Format(record.Factor), record.ConsultedOn,
                record.Reference, record.Blocked, record.SuspendedEffect, record.Version)
            : new(Guid.NewGuid(), scope.Company, scope.Branch, Parent, YearFilter ?? SstEsocialProfiles.Today.Year,
                ConsultedOn: SstEsocialProfiles.Today);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? site, [FromRoute] int? year, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Editing = site.HasValue;
        Service.RequireRead();
        if (!MayManage) throw new AccessDenied();
        ContextChanged = Input.Company != Scope.Company || Input.Branch != Scope.Branch;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do FAP.");
            var saved = await Service.SaveAsync(site, year, Input, ct);
            TempData["RegistroSalvo"] = "FAP salvo.";
            return LocalRedirect(EntryLink(saved.Establishment, saved.Year));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            if (!ContextChanged) await LoadAsync(site, year, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadAsync(Guid? site, int? year, CancellationToken ct)
    {
        Service.RequireRead();
        if (!MayManage) throw new AccessDenied();
        if (site is Guid establishment && year is int validity) Current = (await Service.ReadAsync(establishment, validity, ct)).Current;
        else Sites = await Service.SiteOptionsAsync(activeOnly: true, ct);
    }
}
