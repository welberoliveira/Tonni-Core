using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstArchiveRulesModel(SstArchive archive, SstRelationships relationships) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "empregador")] public Guid? Employer { get; set; }
    [BindProperty(SupportsGet = true, Name = "vinculo")] public string? Scope { get; set; }
    [BindProperty(SupportsGet = true, Name = "copiar")] public Guid? CopyFrom { get; set; }
    [BindProperty] public SstArchiveRuleInput Input { get; set; } = new();
    public SstArchiveRuleView? Rule { get; private set; }
    public SstArchiveRulePage? Results { get; private set; }
    public IReadOnlyList<SstEmployerChoice> Employers { get; private set; } = [];
    public IReadOnlyList<SstArchiveRecipientOption> Recipients { get; private set; } = [];
    public IReadOnlyList<string> Categories => archive.RuleCategories;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string BasePath => $"{Request.PathBase}/arquivo-digital/regras";
    public string Address(string suffix = "", int? page = null) => QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
    {
        ["q"] = Search, ["empregador"] = Employer?.ToString("D"), ["vinculo"] = Scope, ["arquivados"] = Archived ? "true" : null,
        ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null
    });
    public string CopyLink(Guid rule) => QueryHelpers.AddQueryString(Address("/novo"), "copiar", rule.ToString("D"));
    public string FormAddress => Rule is { } rule ? Address($"/{rule.Record.Id:D}/editar") : Address("/novo");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!archive.CanManageRules) throw new AccessDenied();
        if (!ModelState.IsValid) return FormError("Confira os filtros da regra.");
        await LoadAsync(id, ct);
        if (Rule is { } rule) Input = rule.Input;
        else if (Request.Path.Value?.EndsWith("/novo", StringComparison.OrdinalIgnoreCase) == true)
        {
            if (CopyFrom is Guid source) Input = (await archive.RuleAsync(source, ct)).Input with { Employer = null, Version = 0 };
            else Input = Input with { Employer = Employers.Any(item => item.Id == Employer) ? Employer : null, Scope = Scope };
        }
        else Results = await archive.RulesAsync(Search, Employer, Scope, Archived, Index, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da regra.");
            var saved = await archive.SaveRuleAsync(id, Input with { Recipients = Input.Recipients ?? [] }, ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Regra atualizada." : "Regra cadastrada.";
            return LocalRedirect(Address($"/{saved:D}/editar"));
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação da regra.");
            await archive.SetRuleActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Regra restaurada." : "Regra arquivada.";
            return LocalRedirect(Address($"/{id:D}/editar"));
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); Input = Rule!.Input; return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); Input = Rule!.Input; return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        if (!archive.CanManageRules) throw new AccessDenied();
        if (id.HasValue) Rule = await archive.RuleAsync(id.Value, ct);
        Employers = await relationships.EmployersAsync(Rule is null, ct);
        if (id.HasValue || Request.Path.Value?.EndsWith("/novo", StringComparison.OrdinalIgnoreCase) == true)
            Recipients = await archive.RecipientOptionsAsync(ct);
    }
}
