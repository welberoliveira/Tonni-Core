using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class WorkService
{
    private sealed record RecordedClimateEvidence(bool Photo, bool Signature);

    private async Task SnapshotClimateServiceAsync(WorkOrder order, string priority, bool historical, CancellationToken ct)
    {
        var policy = await db.ClimateCompanyProfiles.AsNoTracking().Where(row => row.CompanyId == order.CompanyId)
            .Select(row => new { row.Version, row.RequireAttendancePhoto, row.RequireCustomerSignature, row.DeadlineRules })
            .SingleOrDefaultAsync(ct);
        order.ClimateEvidenceVersion = policy?.Version ?? 0;
        order.ClimateRequireAttendancePhoto = policy?.RequireAttendancePhoto ?? false;
        order.ClimateRequireCustomerSignature = policy?.RequireCustomerSignature ?? false;
        if (historical) return;
        order.ClimateDeadlineRules = policy?.DeadlineRules;
        ClimateServiceDeadlines.SetPriority(order, priority);
    }

    private async Task<RecordedClimateEvidence?> ClimateRecordedEvidenceAsync(WorkOrder order, CancellationToken ct)
    {
        var files = db.ClimateVisitEvidence.AsNoTracking().Where(file =>
            file.CompanyId == order.CompanyId && file.BranchId == order.BranchId);
        return await db.ClimateRecordedVisits.AsNoTracking().Where(visit =>
            visit.CompanyId == order.CompanyId && visit.BranchId == order.BranchId && visit.OrderId == order.Id)
            .Select(visit => new RecordedClimateEvidence(
                files.Any(file => file.VisitId == visit.Id && !file.Signature && !file.Sheet && file.MediaType.StartsWith("image/")),
                files.Any(file => file.VisitId == visit.Id && file.Signature)))
            .SingleOrDefaultAsync(ct);
    }

    private static Stage ClimateEvidenceStage(Stage stage, WorkOrder order, RecordedClimateEvidence? recorded)
    {
        var requireSigner = order.ClimateRequireCustomerSignature && recorded?.Signature != true;
        return stage with
        {
            PhotoRequired = (stage.PhotoRequired || order.ClimateRequireAttendancePhoto) && recorded?.Photo != true,
            SignatureRequired = stage.SignatureRequired || requireSigner,
            SignatureSignerRequired = requireSigner
        };
    }

    private static void RequireClimateEvidence(Stage stage, WorkAction action, FieldReportInput? report)
    {
        if (stage.PhotoRequired && string.IsNullOrEmpty(action.Evidence))
            throw new InvalidData("Anexe ao menos uma foto do atendimento para concluir a execução.");
        if (stage.SignatureRequired && string.IsNullOrEmpty(action.Signature))
            throw new InvalidData("Colete a assinatura do cliente para concluir a execução.");
        if (stage.SignatureSignerRequired && report?.Signer is null)
            throw new InvalidData("Identifique quem assinou e confirme a ciência do responsável.");

        if (!string.IsNullOrEmpty(action.Evidence))
        {
            if (!ValidImage(action.Evidence, 3_000_000) ||
                ReportImage.Normalize(Convert.FromBase64String(action.Evidence[(action.Evidence.IndexOf(',') + 1)..]), 640) is null)
                throw new InvalidData("Selecione uma foto JPEG ou PNG válida.");
        }
        if (stage.SignatureSignerRequired || report?.Signer is not null)
        {
            var drawing = ClimateVisitRegistration.DrawnSignature(action.Signature);
            if (drawing is null || !ReportImage.ContainsDrawnSignature(drawing.Content))
                throw new InvalidData("Desenhe uma assinatura visível na área de assinatura.");
        }
    }
}
