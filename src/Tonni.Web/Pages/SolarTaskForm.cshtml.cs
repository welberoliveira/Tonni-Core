using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarTaskFormModel(SolarEngineering service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Project { get; set; }
        public string? Title { get; set; }
        public string? Team { get; set; }
        public DateOnly Day { get; set; }
        public TimeOnly Time { get; set; } = new(8, 0);
        public int Minutes { get; set; } = 60;
        public string? Checklist { get; set; }
        public string? Report { get; set; }
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    [BindProperty] public List<IFormFile> Photos { get; set; } = [];
    public Guid? Id { get; private set; }
    public SolarTaskView? Existing { get; private set; }
    public SolarInstallationProject? Project { get; private set; }
    public IReadOnlyList<SolarEngineeringOption> Choices { get; private set; } = [];
    public string Base => $"{Request.PathBase}/instalacao";
    public string Back { get; private set; } = "";
    public string FormAddress => QueryHelpers.AddQueryString(Id.HasValue ? $"{Base}/{Id:D}/editar" : $"{Base}/novo", new Dictionary<string, string?>
        { ["projeto"] = Id is null ? Project?.Id.ToString("D") : null, ["voltar"] = Back });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? projeto, DateOnly? dia, string? tarefa, string? voltar,
        CancellationToken ct)
    {
        if (!await LoadAsync(id, projeto, voltar, ct)) return LocalRedirect(Back);
        if (Existing is { } record)
        {
            var local = record.Plan.Starts.ToOffset(SolarEngineering.BrazilianOffset);
            Input = new() { Operation = record.Plan.Id, Project = record.Project, Version = record.Version, Title = record.Plan.Title,
                Team = record.Plan.Team, Day = DateOnly.FromDateTime(local.Date), Time = TimeOnly.FromTimeSpan(local.TimeOfDay),
                Minutes = (int)(record.Plan.Ends - record.Plan.Starts).TotalMinutes, Checklist = record.Checklist, Report = record.Report };
        }
        else if (Project is { } context)
        {
            var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(SolarEngineering.BrazilianOffset).Date);
            Input.Project = context.Id;
            Input.Day = dia is { } day && day >= context.Start ? day : today >= context.Start ? today : context.Start;
            if (tarefa is not null && context.PlannedTasks.Contains(tarefa)) Input.Title = tarefa;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? projeto, string? voltar, CancellationToken ct)
    {
        if (!await LoadAsync(id, projeto, voltar, ct)) return LocalRedirect(Back);
        try
        {
            if (!ModelState.IsValid || Project is null || Input.Project != Project.Id) throw new InvalidData("Confira os dados da tarefa e do projeto.");
            var input = new SolarTaskInput(Input.Operation, Input.Project, Input.Title, Input.Team, Input.Day, Input.Time, Input.Minutes,
                Input.Checklist, Input.Report, Input.Version);
            var task = await service.SaveInstallationTaskAsync(id, input, await SolarInstallationApi.ReadPhotosAsync(Photos, ct), ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Tarefa atualizada." : "Tarefa de instalação agendada.";
            return LocalRedirect(QueryHelpers.AddQueryString($"{Base}/{task:D}", "voltar", Back == $"{Base}/{task:D}" ? Base : Back));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task<bool> LoadAsync(Guid? id, Guid? project, string? back, CancellationToken ct)
    {
        Id = id;
        Back = LocalReturn(back, "/instalacao", "/projetos", "/operacao/instalacao") ?? (id.HasValue ? $"{Base}/{id:D}" : Base);
        if (id.HasValue) Existing = await service.ReadInstallationTaskAsync(id.Value, ct);
        var selected = Existing?.Project ?? project;
        if (selected is null)
        {
            Choices = await service.InstallationProjectsAsync(ct);
            return true;
        }
        var (context, canSchedule) = await service.InstallationProjectAsync(selected.Value, ct);
        Project = context;
        return Existing?.CanEdit ?? canSchedule;
    }
}
