using System.Text.Json;
using System.Text.Json.Serialization;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record FieldChecklistInput(bool Identified, bool EvidenceChecked, bool ConclusionChecked, string? Note);
public sealed record FieldPhotoInput(string? Description, DateOnly? CapturedOn, string? Note);
public sealed record FieldSignatureInput(string? Signer, string? Relation, bool Acknowledged);
public sealed record FieldReportInput(string? Status, string? Note, FieldChecklistInput? Checklist = null,
    FieldPhotoInput? Photo = null, FieldSignatureInput? Signer = null)
{
    public const string InProgress = "Em execução";
    public const string InReview = "Aguardando revisão";
    public const string Completed = "Concluído";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    [JsonIgnore] public bool IsProgress => Status is InProgress or InReview;

    public static FieldReportInput? Read(string? evidence)
    {
        if (string.IsNullOrWhiteSpace(evidence)) return null;
        using var data = JsonDocument.Parse(evidence);
        return Read(data.RootElement);
    }

    internal static FieldReportInput? Read(JsonElement evidence) =>
        evidence.TryGetProperty("field", out var report) ? report.Deserialize<FieldReportInput>(Json) : null;
}

public sealed partial class WorkService
{
    private const string FieldSubmissionKey = "fieldSubmission";

    private static string FieldSubmissionHash(WorkAction action, FieldReportInput? field) =>
        AccessService.Hash(JsonSerializer.Serialize(new
        {
            action.Version,
            action.Stage,
            Values = (action.Values ?? []).OrderBy(item => item.Key, StringComparer.Ordinal),
            Files = (action.Files ?? []).OrderBy(item => item.Key, StringComparer.Ordinal),
            action.Evidence,
            action.Signature,
            action.PhotoLocation,
            action.PricingQuote,
            InstallationTasks = action.InstallationTasks ?? [],
            Field = field
        }, Json));

    private static void RequireMatchingFieldSubmission(string? evidence, WorkAction action, FieldReportInput? field)
    {
        if (string.IsNullOrWhiteSpace(evidence)) return;
        using var document = JsonDocument.Parse(evidence);
        if (document.RootElement.TryGetProperty(FieldSubmissionKey, out var hash) &&
            hash.GetString() != FieldSubmissionHash(action, field))
            throw new ConcurrentEdit("Identificador de operação já usado com outro conteúdo.");
    }

    private static FieldReportInput? ValidateFieldReport(WorkAction action, bool offline, bool climateExecution)
    {
        if (action.FieldReport is not { } report) return null;
        if ((!offline && (!climateExecution || report.Status != FieldReportInput.Completed)) ||
            report.Status is not (FieldReportInput.InProgress or FieldReportInput.InReview or FieldReportInput.Completed))
            throw new InvalidData("Informe um andamento válido pelo modo de campo.");
        var note = CompanyService.Text(report.Note, "Observação de andamento", 1000, false);
        if (report.IsProgress)
        {
            if (report.Checklist is not null || report.Photo is not null || report.Signer is not null || action.Values?.Count > 0
                || action.Files?.Count > 0 || !string.IsNullOrEmpty(action.Evidence) || !string.IsNullOrEmpty(action.Signature))
                throw new InvalidData("Envie as evidências ao concluir a etapa.");
            return new(report.Status, note);
        }
        var checklist = report.Checklist;
        if (checklist is not null)
            checklist = checklist with { Note = CompanyService.Text(checklist.Note, "Observações do checklist", 1000, false) };
        var photo = report.Photo;
        if (photo is not null)
        {
            if (string.IsNullOrEmpty(action.Evidence) || photo.CapturedOn is null
                || photo.CapturedOn.Value.Year < 1000 || photo.CapturedOn > WorkshopPayables.Today)
                throw new InvalidData("Anexe a foto e informe uma data de captura até hoje.");
            photo = photo with { Description = CompanyService.Text(photo.Description, "Descrição da evidência", 200),
                Note = CompanyService.Text(photo.Note, "Observações da evidência", 1000, false) };
        }
        var signer = report.Signer;
        if (signer is not null)
        {
            if (string.IsNullOrEmpty(action.Signature) || !signer.Acknowledged)
                throw new InvalidData("Colete a assinatura e confirme a ciência do responsável.");
            signer = signer with { Signer = CompanyService.Text(signer.Signer, "Nome do responsável", 150),
                Relation = CompanyService.Text(signer.Relation, "Vínculo com a visita", 150, false) };
        }
        return new(report.Status, note, checklist, photo, signer);
    }

    private async Task<WorkResult> RegisterFieldProgressAsync(WorkOrder order, Stage stage, Guid operation, FieldReportInput report, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (stage.Key == "ordens" && order.ClimateTimingPriority is not null && order.ClimateArrivedAt is null &&
            order.ClimateResolvedAt is null && report.Status == FieldReportInput.InProgress &&
            !await ClimateServiceVisits.IsLinkedAsync(db, order, historical: false, ct))
        {
            order.ClimateArrivedAt = now;
            security.Log(order.Id, "clima.ordem_chegada_campo");
        }
        order.Version++;
        db.WorkEvents.Add(new WorkEvent
        {
            CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id, ActorId = access.User.Id,
            OperationId = operation, ResultVersion = order.Version, ResultStep = order.Step, ResultCompleted = false,
            Held = true, Stage = stage.Key, Created = now, Values = "{}",
            Evidence = JsonSerializer.Serialize(new { field = report }, Json)
        });
        security.Log(order.Id, "ordem.andamento_campo", branch: order.BranchId);
        await SaveOperationAsync(ct);
        return new(order.Id, order.Version, order.Step, false, false, Held: true, FieldStatus: report.Status);
    }
}
