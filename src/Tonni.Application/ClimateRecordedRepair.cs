using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateRepairPartInput(string? Name, decimal? Quantity, string? Unit, string? StockCode);
public sealed record ClimateRepairInput(Guid Place, string? Cause, ClimateRepairPartInput[]? Parts);
public sealed record ClimateRepairPart(string Name, decimal Quantity, string Unit, string? StockCode)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => $"{Name} · {Quantity.ToString("0.###", CultureInfo.GetCultureInfo("pt-BR"))} {Unit}"
        + (StockCode is { } code ? $" · {code}" : "");
}
public sealed record ClimateRecordedRepair(string Cause, ClimateRepairPart[] Parts)
{
    public const int PartLimit = 20;
    public const string Corrective = "Corretiva";
    internal const string HistoricalReport = "__conserto_historico";

    internal static ClimateRecordedRepair? Read(string? json) => json is null ? null : JsonSerializer.Deserialize<ClimateRecordedRepair>(json);
    internal string StockUsage => string.Join('\n', Parts.Where(part => part.StockCode is not null)
        .Select(part => $"{part.StockCode}: {part.Quantity.ToString(CultureInfo.InvariantCulture)}"));
}

public sealed partial class WorkService
{
    internal async Task FinishRecordedClimateVisitAsync(Guid id, CancellationToken ct)
    {
        var order = await Visible().SingleAsync(row => row.Id == id, ct);
        var record = await ClimateVisitRegistration.ForOrderAsync(db, order, ct) ?? throw new MissingRecord();
        var repair = record.Repair;
        var rules = ReadRules(await SettingsAsync(order.WorkflowVersion, ct));
        if (rules.Values.Any(rule => rule.Approval || rule.Required is { Length: > 0 } || rule.Transition is not null || rule.Custom is not null
            || rule.Fields is { Length: > 0 } || rule.Reviews?.Any(review => review.Active) == true)) return;

        var layout = WorkflowStages.Layout(product, rules);
        var executionIndex = Array.FindIndex(layout, stage => stage.Key == "ordens");
        var reportIndex = Array.FindIndex(layout, stage => stage.Key == "historico");
        var execution = layout[executionIndex];
        if (order.ClimateRequireAttendancePhoto || order.ClimateRequireCustomerSignature)
        {
            var required = ClimateEvidenceStage(execution, order, await ClimateRecordedEvidenceAsync(order, ct));
            if (required.PhotoRequired || required.SignatureRequired) return;
        }
        var report = layout[reportIndex];
        RequireStage(execution);
        RequireStage(report);
        execution = execution with { Fields = execution.Fields.Select(field => field.Key == "temperatura" ? field with { Required = false } : field).ToArray() };
        var confirmed = ValidateFields(execution, new Dictionary<string, string?>
        {
            ["servico"] = record.Service, ["temperatura"] = record.Temperature, [ClimateInventory.UsageField] = repair?.StockUsage
        });
        var conclusion = record.Note.Length > 0 ? record.Note : record.Service;
        var reported = ValidateFields(report, new Dictionary<string, string?> { ["conclusao"] = conclusion });
        reported[ClimateRecordedRepair.HistoricalReport] = "true";

        order.Created = record.Performed;
        order.Step = executionIndex;
        await ApplyStageAsync(order, layout, execution, null, record.Id, order.AssignedId ?? access.User.Id, confirmed, null, ct,
            new HistoricalClimateStage(record.Performed, CloseOrder: false));
        await SaveOperationAsync(ct);
        order.Step = reportIndex;
        await ApplyStageAsync(order, layout, report, null, Guid.NewGuid(), access.User.Id, reported, null, ct,
            new HistoricalClimateStage(record.Performed, CloseOrder: true));
        security.Log(order.Id, repair is null ? "clima.visita_realizada_concluir" : "clima.conserto_concluir");
        await SaveOperationAsync(ct);
    }

    private sealed record HistoricalClimateStage(DateTimeOffset Performed, bool CloseOrder);
}
