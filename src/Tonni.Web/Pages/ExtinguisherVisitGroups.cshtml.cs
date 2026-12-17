using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherVisitGroupsModel(ExtinguisherSchedule schedule, Access access, TeamAdministration team) : PageModel
{
    public ExtinguisherVisitGroupPage Groups { get; private set; } = new([], false);
    public ExtinguisherVisitGroupDetail? Detail { get; private set; }
    public ExtinguisherVisitChoices Choices { get; private set; } = new([], false);
    public IReadOnlyList<TeamMember> Technicians { get; private set; } = [];
    public bool MayManage => access.Unit.Administrator;
    public DateOnly From { get; private set; }
    public DateOnly To { get; private set; }
    public int PageNumber { get; private set; }
    public string? Error { get; private set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "tecnico")] public Guid? Technician { get; set; }
    [BindProperty(SupportsGet = true, Name = "arquivados")] public bool Archived { get; set; }

    public async Task OnGetAsync([FromRoute] Guid? id, DateOnly? inicio, DateOnly? fim, int? p, CancellationToken ct)
    {
        schedule.Require();
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros dos agendamentos.");
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        if (id is Guid key)
        {
            await LoadDetailAsync(key, ct);
            return;
        }
        From = inicio ?? ExtinguisherAgendaModelDate.Today;
        To = fim ?? ExtinguisherAgendaModelDate.End(From);
        if (MayManage) Technicians = await team.AssigneesAsync(ct);
        Groups = await schedule.ListGroupsAsync(From, To, Search, Technician, Archived, PageNumber, ct);
    }

    public Task<IActionResult> OnPostAdicionarAsync([FromRoute] Guid id, int version, Guid[]? visitas, CancellationToken ct) =>
        UpdateAsync(id, () => schedule.AddGroupVisitsAsync(id, version, visitas, ct), "Visitas adicionadas ao grupo.", ct);

    public Task<IActionResult> OnPostRemoverAsync([FromRoute] Guid id, Guid visita, int version, CancellationToken ct) =>
        UpdateAsync(id, () => schedule.RemoveGroupVisitAsync(id, visita, version, ct), "Visita retirada do grupo.", ct);

    public Task<IActionResult> OnPostArquivarAsync([FromRoute] Guid id, int version, bool arquivar, CancellationToken ct) =>
        UpdateAsync(id, () => schedule.ArchiveGroupAsync(id, version, arquivar, ct), arquivar ? "Grupo arquivado." : "Grupo restaurado.", ct);

    private async Task<IActionResult> UpdateAsync(Guid id, Func<Task> update, string message, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do grupo.");
            await update();
            TempData["RegistroSalvo"] = message;
            return RedirectToPage(new { id });
        }
        catch (InvalidData error) { return await RetryAsync(id, error, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error, 409, ct); }
    }

    private async Task<IActionResult> RetryAsync(Guid id, Exception error, int status, CancellationToken ct)
    {
        PageNumber = 1;
        await LoadDetailAsync(id, ct);
        Error = error.Message;
        Response.StatusCode = status;
        return Page();
    }

    private async Task LoadDetailAsync(Guid id, CancellationToken ct)
    {
        Detail = await schedule.GetGroupAsync(id, ct);
        if (MayManage && !Detail.Group.Archived) Choices = await schedule.GroupChoicesAsync(id, PageNumber, ct);
    }
}
