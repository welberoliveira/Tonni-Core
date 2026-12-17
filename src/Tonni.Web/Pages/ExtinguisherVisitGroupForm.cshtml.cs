using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherVisitGroupFormModel(ExtinguisherSchedule schedule, TeamAdministration team) : RecordForm
{
    [BindProperty] public ExtinguisherVisitGroupInput Input { get; set; } = new(Guid.NewGuid(), "", ExtinguisherAgendaModelDate.Today, ExtinguisherAgendaModelDate.Today, Guid.Empty);
    public IReadOnlyList<TeamMember> Technicians { get; private set; } = [];
    public Guid? Id { get; private set; }
    private string Base => Request.PathBase + ExtinguisherSchedule.GroupPath;
    public string Action => Id is Guid id ? $"{Base}/{id:D}/editar" : $"{Base}/novo";
    public string Back => Id is Guid id ? $"{Base}/{id:D}" : Base;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        schedule.Require(manager: true);
        Id = id;
        if (id is Guid key)
        {
            var group = (await schedule.GetGroupAsync(key, ct)).Group;
            if (group.Archived) return RedirectToPage("/ExtinguisherVisitGroups", new { id });
            Input = new(Guid.Empty, group.Title, group.StartsOn, group.EndsOn, group.TechnicianId, group.Version);
        }
        Technicians = await team.AssigneesAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        schedule.Require(manager: true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira o título, o técnico e o período.");
            return Saved("/ExtinguisherVisitGroups", await schedule.SaveGroupAsync(id, Input, ct), "Agendamento salvo.");
        }
        catch (InvalidData error) { Technicians = await team.AssigneesAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Technicians = await team.AssigneesAsync(ct); return FormError(error.Message, 409); }
    }
}
