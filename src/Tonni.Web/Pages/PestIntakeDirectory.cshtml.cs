using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestIntakeDirectoryModel(PestIntake intake, ProductSession session) : RecordForm
{
    public PestIntakePage<PestIntakeFormRow>? Forms { get; private set; }
    public PestIntakeFormDetail? Detail { get; private set; }
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Root => Request.PathBase + PestIntake.Path;
    public string FormPath(Guid id) => QueryHelpers.AddQueryString($"{Root}/{id:D}", Filters(CurrentPage));
    public string NewPath => QueryHelpers.AddQueryString(Root + "/novo", Filters(CurrentPage));
    public string EditPath(Guid id) => QueryHelpers.AddQueryString($"{Root}/{id:D}/editar", Filters(CurrentPage));
    public string List(int page) => QueryHelpers.AddQueryString(Root, Filters(page));
    public string PublicAddress(string key) => $"{session.PublicOrigin}{Request.PathBase}{PestIntake.PublicPath}/{key}";

    private Dictionary<string, string?> Filters(int page) => new()
    {
        ["q"] = Search, ["arquivados"] = Archived ? "true" : null,
        ["p"] = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null
    };

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros dos formulários.");
        if (id.HasValue) Detail = await intake.FormAsync(id.Value, ct);
        else Forms = await intake.FormsAsync(Search, Archived, CurrentPage, ct);
    }

    public async Task<IActionResult> OnPostLinkAsync([FromRoute] Guid id, int version, string? action, CancellationToken ct)
    {
        if (!ModelState.IsValid || action is not ("arquivar" or "restaurar" or "renovar"))
            throw new InvalidData("Confira a revisão e a ação do link.");
        await intake.SetLinkAsync(id, version, action != "arquivar", action == "renovar", ct);
        TempData["RegistroSalvo"] = action == "arquivar" ? "Formulário arquivado." : "Novo link de captação disponível.";
        return LocalRedirect(FormPath(id));
    }
}
