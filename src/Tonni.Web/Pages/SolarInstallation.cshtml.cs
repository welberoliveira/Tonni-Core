using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarInstallationModel(SolarEngineering service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "projeto")] public Guid? ProjectId { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? Through { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public SolarPage<SolarTaskView> Agenda { get; private set; } = new([], false);
    public SolarTaskView? Detail { get; private set; }
    public SolarInstallationProject? Project { get; private set; }
    public bool CanSchedule { get; private set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/instalacao";
    public string Back { get; private set; } = "";
    public string List(int? page = null, DateOnly? first = null, DateOnly? last = null) => QueryHelpers.AddQueryString(Base,
        new Dictionary<string, string?> { ["projeto"] = ProjectId?.ToString("D"), ["inicio"] = Format(first ?? From),
            ["fim"] = Format(last ?? Through), ["situacao"] = Status, ["p"] = page?.ToString() });
    public string Open(Guid task) => QueryHelpers.AddQueryString($"{Base}/{task:D}", "voltar", List(Index));
    public string Edit(Guid task) => QueryHelpers.AddQueryString($"{Base}/{task:D}/editar", "voltar",
        QueryHelpers.AddQueryString($"{Base}/{task:D}", "voltar", Back));
    public string New(string? task = null) => QueryHelpers.AddQueryString($"{Base}/novo", new Dictionary<string, string?>
        { ["projeto"] = ProjectId?.ToString("D"), ["dia"] = Format(From), ["tarefa"] = task, ["voltar"] = List(Index) });
    private static string? Format(DateOnly? day) => day?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct)
    {
        if (id.HasValue) { await LoadDetailAsync(id.Value, voltar, ct); return Page(); }
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da agenda de instalação.");
            (From, Through) = SolarEngineering.InstallationWeek(From, Through);
            if (ProjectId.HasValue) (Project, CanSchedule) = await service.InstallationProjectAsync(ProjectId.Value, ct);
            else CanSchedule = true;
            Agenda = await service.ListInstallationAsync(ProjectId, From, Through, Status, Index, ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadDetailAsync(Guid id, string? back, CancellationToken ct)
    {
        Detail = await service.ReadInstallationTaskAsync(id, ct);
        var day = DateOnly.FromDateTime(Detail.Plan.Starts.ToOffset(SolarEngineering.BrazilianOffset).Date);
        ProjectId = Detail.Project;
        Back = SafeBack(back) ?? List(first: day, last: day);
    }

    private string? SafeBack(string? address) => LocalReturn(address, "/instalacao", "/projetos", "/operacao/instalacao");

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, string? acao, string? motivo, string? voltar, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || acao is not ("concluir" or "cancelar")) throw new InvalidData("Selecione uma ação para a tarefa.");
            await service.ChangeInstallationTaskAsync(id, version, acao == "concluir", motivo, ct);
            TempData["RegistroSalvo"] = acao == "concluir" ? "Tarefa concluída." : "Tarefa cancelada.";
            var registered = $"{Base}/{id:D}";
            return LocalRedirect(SafeBack(voltar) is { } back ? QueryHelpers.AddQueryString(registered, "voltar", back) : registered);
        }
        catch (InvalidData error) { await LoadDetailAsync(id, voltar, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadDetailAsync(id, voltar, ct); return FormError(error.Message, 409); }
    }
}
