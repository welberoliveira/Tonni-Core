using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class WorkshopQuotePageModel : WorkshopCommercialPageModel
{
    protected override string CommercialPath => "/orcamentos";
}

public sealed class WorkshopQuoteDirectoryModel(WorkshopQuotes quotes) : WorkshopQuotePageModel
{
    public WorkshopQuoteDetail? Detail { get; private set; }
    public WorkshopCommercialPage<WorkshopQuoteListRow>? List { get; private set; }
    public bool MayManage => quotes.MayManage;
    public string NewQuote => QueryHelpers.AddQueryString(Link("/novo"), "daLista", "true");

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros de orçamento.");
        if (id.HasValue) Detail = await quotes.DetailAsync(id.Value, ct);
        else List = await quotes.DirectoryAsync(Filter, ct);
    }

    public async Task<IActionResult> OnGetPdfAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var file = await quotes.DocumentAsync(id, ct);
        return File(file.Content, "application/pdf", file.Name);
    }

    public Task<IActionResult> OnPostApresentarAsync([FromRoute] Guid id, int version, CancellationToken ct) =>
        ApplyAsync(id, () => quotes.PresentAsync(id, version, ct), "Apresentação do orçamento registrada.", ct);

    public Task<IActionResult> OnPostDecisaoAsync([FromRoute] Guid id, int version, bool? approved, string? respondent, string? method, string? note,
        CancellationToken ct) => ApplyAsync(id, () => quotes.DecideAsync(id,
        new(version, approved ?? throw new InvalidData("Selecione aprovação ou reprovação."), respondent, method, note), ct),
        approved == true ? "Aceite registrado. A etapa de orçamento pode ser confirmada na ordem." : "Reprovação registrada.", ct);

    private async Task<IActionResult> ApplyAsync(Guid id, Func<Task> action, string message, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a versão e os campos do orçamento.");
            await action();
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (InvalidData error) { Detail = await quotes.DetailAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await quotes.DetailAsync(id, ct); return FormError(error.Message, 409); }
    }
}
