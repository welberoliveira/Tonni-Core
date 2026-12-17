using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarProjectFormModel(SolarEngineering service, WorkService work, Access access, TeamAdministration team) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Acceptance { get; set; }
        public string? Title { get; set; }
        public Guid Responsible { get; set; }
        public DateOnly? Start { get; set; }
        public DateOnly? Due { get; set; }
        public string? Tasks { get; set; }
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public Guid? Acceptance { get; private set; }
    public SolarProjectView? Existing { get; private set; }
    public SolarProjectScope? Scope { get; private set; }
    public SolarProjectPlan? Preview { get; private set; }
    public IReadOnlyList<SolarEngineeringOption> Choices { get; private set; } = [];
    public IReadOnlyList<SolarEngineeringOption> Team { get; private set; } = [];
    public string Base => $"{Request.PathBase}/projetos";
    public string Back => Id.HasValue ? $"{Base}/{Id:D}" : Acceptance.HasValue ? $"{Request.PathBase}/aceite/{Acceptance:D}" : Base;
    public string FormAddress => Id.HasValue ? $"{Base}/{Id:D}/editar" : QueryHelpers.AddQueryString($"{Base}/novo",
        new Dictionary<string, string?> { ["aceite"] = Acceptance?.ToString("D") });
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");

    private async Task LoadAsync(Guid? id, Guid? acceptance, CancellationToken ct)
    {
        Id = id;
        if (id.HasValue) Existing = await service.ReadProjectAsync(id.Value, ct);
        Acceptance = Existing?.Acceptance ?? acceptance;
        if (!Acceptance.HasValue) { Choices = await service.ProjectChoicesAsync(ct); return; }
        Scope = Existing?.Plan.Scope ?? await service.ProjectScopeAsync(Acceptance.Value, ct);
        Team = service.Manage
            ? (await team.AssigneesAsync(ct)).Select(row => new SolarEngineeringOption(row.Account, row.Name)).ToArray()
            : [new(access.User.Id, access.User.Name)];
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? aceite, CancellationToken ct)
    {
        try { await LoadAsync(id, aceite, ct); }
        catch (InvalidData error) { return FormError(error.Message); }
        if (Existing is { } saved)
        {
            if (!saved.CanEdit) return LocalRedirect(Back);
            Input = new() { Operation = saved.Id, Acceptance = saved.Acceptance, Title = saved.Plan.Title, Responsible = saved.Plan.ResponsibleId,
                Start = saved.Plan.Start, Due = saved.Plan.Due, Tasks = string.Join('\n', saved.Plan.Tasks), Version = saved.Version };
        }
        else if (Scope is { } source)
        {
            var order = await work.GetAsync(source.Order, false, ct);
            if (order.SolarSource?.Project is { } project) return LocalRedirect($"{Base}/{project.Id:D}");
            var planned = DateOnly.FromDateTime(order.Order.Due.ToOffset(TimeSpan.FromHours(-3)).Date);
            Input.Acceptance = Acceptance!.Value;
            Input.Title = order.Order.Title;
            Input.Responsible = order.Order.AssignedId ?? access.User.Id;
            Input.Start = source.AcceptedOn;
            Input.Due = planned >= source.AcceptedOn ? planned : source.AcceptedOn;
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? aceite, CancellationToken ct) => SubmitAsync(id, aceite, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? aceite, CancellationToken ct) => SubmitAsync(id, aceite, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? aceite, bool preview, CancellationToken ct)
    {
        try
        {
            await LoadAsync(id, aceite, ct);
            if (!ModelState.IsValid || Scope is null || Input.Acceptance != Acceptance)
                throw new InvalidData("Confira o aceite de origem e o plano do projeto.");
            var input = new SolarProjectInput(Input.Operation, Input.Acceptance, Input.Title, Input.Responsible, Input.Start, Input.Due, Input.Tasks, Input.Version);
            if (preview)
            {
                Preview = await service.PreviewProjectAsync(id, input, ct);
                return Page();
            }
            return Saved("/SolarProjects", await service.SaveProjectAsync(id, input, ct), id.HasValue ? "Projeto atualizado." : "Aceite convertido em projeto fotovoltaico.");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
