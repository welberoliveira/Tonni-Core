using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstInssPage(SstInssBenefits service) : RecordForm
{
    protected SstInssBenefits Service { get; } = service;
    [BindProperty(Name = "trabalhador", SupportsGet = true)] public Guid? Worker { get; set; }
    [BindProperty(Name = "pai", SupportsGet = true)] public Guid? Establishment { get; set; }
    [BindProperty(Name = "empregador", SupportsGet = true)] public Guid? Employer { get; set; }
    [BindProperty(Name = "grupo", SupportsGet = true)] public string? EmployerGroup { get; set; }
    [BindProperty(Name = "especie", SupportsGet = true)] public string? Kind { get; set; }
    [BindProperty(Name = "de", SupportsGet = true)] public DateOnly? From { get; set; }
    [BindProperty(Name = "ate", SupportsGet = true)] public DateOnly? To { get; set; }
    [BindProperty(Name = "voltar", SupportsGet = true)] public string? Return { get; set; }
    public SstInssScope Scope => Service.Scope;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string BasePath => Request.PathBase + SstInssBenefits.Path;
    public string? WorkerLink => Worker is Guid id ? $"{Request.PathBase}/trabalhadores/{id:D}" : null;
    protected SstInssFilter Filter => new(EmployerGroup, Employer, Establishment, Worker, Kind, From, To, Archived, Search);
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
            ["grupo"] = EmployerGroup, ["empregador"] = Employer?.ToString("D"), ["pai"] = Establishment?.ToString("D"),
            ["trabalhador"] = Worker?.ToString("D"), ["especie"] = Kind, ["de"] = SstAgendaPage.Iso(From), ["ate"] = SstAgendaPage.Iso(To),
            ["q"] = Search, ["arquivados"] = Archived ? "true" : null,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null,
            ["handler"] = handler, ["voltar"] = PanelReturn
        });
}

public sealed class SstInssDirectoryModel(SstInssBenefits service) : SstInssPage(service)
{
    public SstInssDirectoryPage? Results { get; private set; }
    public SstInssBenefitDetail? Detail { get; private set; }
    public SstEmployerScopeFields ScopeFields { get; private set; } = new(null, null, null, []);
    public Guid Operation { get; } = Guid.NewGuid();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos benefícios.");
        if (id is Guid benefit) Detail = await Service.ReadAsync(benefit, ct);
        else
        {
            ScopeFields = new(EmployerGroup, Employer, Establishment, await Service.SitesAsync(ct));
            Results = await Service.ListAsync(Filter, Index, ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, SstInssStatusInput input, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Service.Require();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a versão do benefício.");
            await Service.ChangeStatusAsync(id, input, ct);
            TempData["RegistroSalvo"] = input.Archived ? "Benefício arquivado." : "Benefício restaurado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            if (input.Company == Scope.Company && input.Branch == Scope.Branch) Detail = await Service.ReadAsync(id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
}
