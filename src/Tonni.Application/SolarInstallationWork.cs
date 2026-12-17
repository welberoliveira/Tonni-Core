using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class WorkService
{
    private const string InstallationPlan = "__instalacao_tarefas";
    private const string InstallationChecks = "__instalacao_confirmadas";
    private IQueryable<SolarInstallationTask> SolarInstallationRows(WorkOrder order) => db.SolarInstallationTasks
        .Where(task => task.CompanyId == order.CompanyId && task.BranchId == order.BranchId && task.OrderId == order.Id);

    private async Task<IReadOnlyList<SolarTaskPlan>?> SolarInstallationPlanAsync(WorkOrder order, Stage[] layout, CancellationToken ct)
    {
        if (product.Slug != "energia-solar" || !layout.Any(stage => stage.Key == SolarEngineering.Installation)
            || !await HasRegisteredSolarProjectAsync(order, ct)) return null;
        return (await ReadSolarTasksAsync(order, ct)).Select(SolarEngineering.ToTaskPlan).ToArray();
    }

    private Task<bool> HasRegisteredSolarProjectAsync(WorkOrder order, CancellationToken ct) =>
        SolarProjectRows(order).AnyAsync(project => project.RegisteredEventId != null, ct);

    private Task<List<SolarInstallationTask>> ReadSolarTasksAsync(WorkOrder order, CancellationToken ct) => SolarInstallationRows(order)
        .Where(task => task.Cancelled == null).OrderBy(task => task.Starts).ThenBy(task => task.Number).ToListAsync(ct);

    private async Task PrepareSolarInstallationAsync(WorkOrder order, Dictionary<string, string> values, Guid[]? selection,
        FieldReportInput? field, CancellationToken ct)
    {
        if (!await HasRegisteredSolarProjectAsync(order, ct))
        {
            if (selection is { Length: > 0 }) throw new InvalidData("A ordem não possui tarefas de instalação programadas.");
            return;
        }
        var tasks = await ReadSolarTasksAsync(order, ct);
        if (tasks.Count == 0) throw new InvalidData("Agende ao menos uma tarefa para registrar a instalação do projeto.");
        var pending = tasks.Where(task => task.Completed == null).Select(task => task.Id).Order().ToArray();
        selection ??= [];
        if (selection.Length > SolarEngineering.MaxInstallationTasks || !pending.SequenceEqual(selection.Order()))
            throw new InvalidData("Conclua as tarefas agendadas ou confirme cada tarefa pendente no modo de campo.");
        if (pending.Length > 0 && field?.Checklist is not { Identified: true, EvidenceChecked: true, ConclusionChecked: true })
            throw new InvalidData("Confirme a identificação, as evidências e a conclusão no checklist de campo.");
        values[InstallationChecks] = JsonSerializer.Serialize(selection.Order());
        values[InstallationPlan] = JsonSerializer.Serialize(tasks.Select(SolarEngineering.ToTaskPlan));
    }

    private static void CheckSolarInstallationReplay(Dictionary<string, string> values, Guid[]? selection)
    {
        var saved = values.TryGetValue(InstallationChecks, out var raw) ? JsonSerializer.Deserialize<Guid[]>(raw)! : [];
        if ((selection?.Length ?? 0) > SolarEngineering.MaxInstallationTasks || !saved.SequenceEqual((selection ?? []).Order()))
            throw new ConcurrentEdit("Identificador de operação já usado com outra seleção de tarefas.");
    }

    private async Task RecordSolarInstallationAsync(WorkOrder order, WorkEvent entry, Dictionary<string, string> values, CancellationToken ct)
    {
        if (!values.TryGetValue(InstallationPlan, out var plan)) return;
        var tasks = await ReadSolarTasksAsync(order, ct);
        if (JsonSerializer.Serialize(tasks.Select(SolarEngineering.ToTaskPlan)) != plan)
            throw new ConcurrentEdit("A agenda de instalação mudou. Revise as tarefas antes de concluir.");
        var note = FieldReportInput.Read(entry.Evidence)?.Checklist?.Note;
        foreach (var task in tasks)
        {
            if (task.Completed is null)
            {
                task.Completed = entry.Created;
                task.CompletedBy = entry.ActorId;
                if (task.Checklist.Length == 0) task.Checklist = string.IsNullOrWhiteSpace(note) ? "Checklist técnico confirmado no modo de campo." : note;
                if (task.Report.Length == 0)
                {
                    var report = values.GetValueOrDefault("servico", "Conclusão registrada no modo de campo.");
                    task.Report = report[..Math.Min(report.Length, 1500)];
                }
            }
            task.CompletionEventId = entry.Id;
            task.Version++;
        }
    }
}
