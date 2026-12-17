using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstFapPage(SstFapRecords service) : RecordForm
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    protected SstFapRecords Service { get; } = service;
    [BindProperty(Name = "pai", SupportsGet = true)] public Guid? Parent { get; set; }
    [BindProperty(Name = "ano", SupportsGet = true)] public int? YearFilter { get; set; }
    [BindProperty(Name = "voltar", SupportsGet = true)] public string? Return { get; set; }
    public bool MayManage => Service.MayManage;
    public SstFapScope Scope => Service.Scope;
    public string BasePath => Request.PathBase + SstFapRecords.Path;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public string? PanelReturn
    {
        get
        {
            var panel = Request.PathBase + SstCompanyDashboard.Path;
            return Return is { Length: <= 2048 } target && Url.IsLocalUrl(target)
                && (target == panel || target.StartsWith(panel + "?", StringComparison.Ordinal)) ? target : null;
        }
    }

    public string Link(string suffix = "", int? page = null, string? handler = null) =>
        QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
        {
            ["pai"] = Parent?.ToString("D"), ["ano"] = YearFilter?.ToString(CultureInfo.InvariantCulture),
            ["arquivados"] = Archived ? "true" : null, ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null,
            ["handler"] = handler, ["voltar"] = PanelReturn
        });

    public string EntryLink(Guid site, int year, string suffix = "", string? handler = null) =>
        Link($"/{site:D}/{year}{suffix}", handler: handler);

    public static string Format(decimal factor) => factor.ToString("0.0000", Portuguese);
    public static string Indications(SstFapEntry record) => (record.Blocked, record.SuspendedEffect) switch
    {
        (true, true) => "Bloqueio e efeito suspensivo",
        (true, false) => "Bloqueio",
        (false, true) => "Efeito suspensivo",
        _ => "Sem indicação"
    };
}

public sealed class SstFapDirectoryModel(SstFapRecords service) : SstFapPage(service)
{
    public IReadOnlyList<SstEmployerSiteOption> Sites { get; private set; } = [];
    public Tonni.Application.SstFapPage? Results { get; private set; }
    public SstFapDetail? Entry { get; private set; }
    public Guid Operation { get; } = Guid.NewGuid();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? site, [FromRoute] int? year, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Service.RequireRead();
        if (site.HasValue != year.HasValue) throw new MissingRecord();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de FAP.");
        if (site is Guid establishment && year is int validity) Entry = await Service.ReadAsync(establishment, validity, ct);
        else
        {
            Sites = await Service.SiteOptionsAsync(activeOnly: false, ct);
            Results = await Service.ListAsync(Parent, YearFilter, Archived, Index, ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid site, [FromRoute] int year, SstFapStatusInput input, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a versão do registro.");
            await Service.ChangeStatusAsync(site, year, input, ct);
            TempData["RegistroSalvo"] = input.Archived ? "Registro de FAP arquivado." : "Registro de FAP restaurado.";
            return LocalRedirect(EntryLink(site, year));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            if (input.Company == Scope.Company && input.Branch == Scope.Branch) Entry = await Service.ReadAsync(site, year, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
}
