using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SstWorkPermits
{
    public async Task ActAsync(Guid id, string action, SstPermitAction input, CancellationToken ct)
    {
        Require();
        RequireOperation(input.Operation);
        if (action is not (Submit or Approve or Return or Renew or Close or Cancel or Archive or Restore)) throw new MissingRecord();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (await DuplicateAsync(id, input.Operation, action, ct)) return;
        VerifyVersion(row.Version, input.Version);
        if (!input.Confirmed) throw new InvalidData("Confirme a ação antes de continuar.");
        if (!row.Active && action != Restore) throw new InvalidData("Restaure a permissão antes de continuar.");
        var note = CompanyService.Text(input.Note, "Observação", 1000, action is Return or Renew or Close or Cancel);
        var now = Now;
        byte[]? document = null;
        switch (action)
        {
            case Submit:
                if (!MayEdit(row)) throw new AccessDenied();
                await ValidateReviewAsync(row, now, ct);
                row.Status = Pending;
                break;
            case Approve:
                if (!IsReviewer(row)) throw new AccessDenied();
                RequireStatus(row, Pending);
                await ValidateReviewAsync(row, now, ct);
                var site = await FindSiteAsync(row.EstablishmentId, true, ct);
                if (row.Starts < now)
                {
                    row.Starts = now;
                    note = "O início da autorização foi ajustado ao momento da aprovação.";
                }
                document = Render(row, site, "Permissão de trabalho autorizada", now, note);
                row.Status = Approved;
                break;
            case Return:
                if (!IsReviewer(row)) throw new AccessDenied();
                RequireStatus(row, Pending);
                row.Status = Returned;
                break;
            case Renew:
                if (!IsReviewer(row)) throw new AccessDenied();
                RequireStatus(row, Approved);
                if (row.Starts > now) throw new InvalidData("A revalidação fica disponível após o início da vigência.");
                await ValidateReviewAsync(row, now, ct);
                var end = ToUtc(input.Expires, "nova validade");
                if (end <= row.Expires || end > row.ShiftEnds)
                    throw new InvalidData("A nova validade deve ser posterior à atual e terminar dentro do turno já autorizado.");
                row.Expires = end;
                document = Render(row, await FindSiteAsync(row.EstablishmentId, true, ct), "Permissão de trabalho revalidada", now, note);
                break;
            case Close:
                if (!MayClose(row)) throw new AccessDenied();
                document = Render(row, await FindSiteAsync(row.EstablishmentId, false, ct), "Termo de encerramento da permissão", now, note);
                row.Status = Closed;
                break;
            case Cancel:
                if (!MayCancel(row)) throw new AccessDenied();
                row.Status = Canceled;
                break;
            case Archive:
            case Restore:
                access.RequireAdmin();
                if (row.Status is not (Closed or Canceled) || row.Active == (action == Restore))
                    throw new InvalidData("Somente permissões encerradas ou canceladas podem ser arquivadas ou restauradas.");
                row.Active = action == Restore;
                break;
        }
        row.Version++;
        RecordEvent(row, input.Operation, action, note, document);
        await AuditAsync(id, "sst.pt_transicao", ct, ActionLabel(action));
    }

    public async Task<SstPreventionFile> DocumentAsync(Guid id, Guid? revision, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var row = await FindAsync(id, ct);
        if (revision is Guid key)
        {
            var evidence = await Events(id).AsNoTracking().Where(item => item.Id == key && item.Document != null)
                .Select(item => new { item.Document, item.Version }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
            await AuditAsync(id, "sst.pt_exportar", ct);
            return new(evidence.Document!, $"{Code(row)}-r{evidence.Version}.pdf", "application/pdf");
        }
        if (!row.Active || row.Status is Canceled or Closed) throw new InvalidData("Consulte os documentos preservados no histórico.");
        var site = await FindSiteAsync(row.EstablishmentId, false, ct);
        await AuditAsync(id, "sst.pt_previa", ct);
        return new(Render(row, site, "Prévia da permissão de trabalho", null, ""), $"{Code(row)}-previa.pdf", "application/pdf");
    }

    public async Task<SstPreventionFile> CsvAsync(SstPermitFilter filter, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var rows = await Filtered(filter).Where(row => string.IsNullOrEmpty(filter.Status) || row.Status == filter.Status)
            .OrderByDescending(row => row.Expires).ThenByDescending(row => row.Number).Take(5001).ToArrayAsync(ct);
        if (rows.Length > 5000) throw new InvalidData("Restrinja os filtros para exportar até 5.000 registros.");
        var data = new StringBuilder("Permissão;Atividade;Estabelecimento;Local;Responsável;Validade em Brasília;Situação\r\n");
        foreach (var row in rows)
            data.AppendJoin(';', new[] { RecordCode.Format(row.Number, "PT"), row.Activity, row.Site, row.Location,
                row.Responsible, DisplayTime(row.Expires), row.Status }.Select(CsvCell)).Append("\r\n");
        await AuditAsync(Branch, "sst.pt_relatorio", ct);
        return new(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(data.ToString())).ToArray(), "permissoes-de-trabalho.csv", "text/csv; charset=utf-8");
    }

    private async Task ValidateReviewAsync(SstWorkPermit row, DateTimeOffset now, CancellationToken ct)
    {
        if (row.Expires <= now) throw new InvalidData("Esta validade já terminou. Confira o horário da atividade.");
        await FindSiteAsync(row.EstablishmentId, true, ct);
        if (!await Activities.AnyAsync(item => item.Id == row.ActivityId && item.Active, ct))
            throw new InvalidData("A atividade crítica vinculada foi arquivada.");
        var staff = await StaffAsync(ct);
        if (!staff.Any(item => item.Id == row.ResponsibleId) || !staff.Any(item => item.Id == row.ReviewerId && item.Administrator))
            throw new InvalidData("Confira os vínculos e as permissões do responsável pela atividade e pela autorização.");
        var risk = await FindRiskAsync(row.RiskId, row.EstablishmentId, ct);
        if (risk?.Version != row.RiskVersion) throw new InvalidData("O risco do inventário mudou. Atualize a permissão antes de autorizar.");
    }

    private byte[] Render(SstWorkPermit row, PermitSite site, string title, DateTimeOffset? at, string note)
    {
        var lines = new List<string> { $"{access.Unit.Company} · {access.Unit.Branch}", $"{Code(row)} · {row.Activity}",
            $"Tipo: {row.ActivityKind}", $"Empregador e estabelecimento: {site.Employer} · {site.Name}", $"Local: {row.Location}",
            $"Responsável pela execução: {row.Responsible}", $"Responsável pela autorização: {row.Reviewer}",
            $"Equipe envolvida: {row.Team}", $"Início: {DisplayTime(row.Starts)} · Validade: {DisplayTime(row.Expires)} (Brasília)",
            $"Fim do turno informado: {DisplayTime(row.ShiftEnds)} (Brasília)", $"Análise de risco: {row.Analysis}" };
        if (row.Risk.Length > 0) lines.Add($"Risco do inventário: {row.Risk}");
        if (row.ReferenceProcedure.Length > 0) lines.Add($"Procedimento de referência: {row.ReferenceProcedure}");
        lines.Add($"Controles para a execução: {row.Controls}");
        lines.Add(at.HasValue ? $"Registro no Tonni: {access.User.Name} · {DisplayTime(at.Value)} (Brasília)" : "PRÉVIA PARA CONFERÊNCIA · SEM AUTORIZAÇÃO DE EXECUÇÃO");
        if (note.Length > 0) lines.Add($"Observação: {note}");
        return PdfReport.Create(title, lines);
    }

    private async Task<bool> DuplicateAsync(Guid id, Guid operation, string action, CancellationToken ct)
    {
        var prior = await Events(id).AsNoTracking().Where(row => row.OperationId == operation)
            .Select(row => new { row.ActorId, row.Action }).SingleOrDefaultAsync(ct);
        if (prior is null) return false;
        if (prior.ActorId != UserId || prior.Action != action) throw new ConcurrentEdit("O identificador de operação já foi usado.");
        return true;
    }
    private void RecordEvent(SstWorkPermit row, Guid operation, string action, string note = "", byte[]? document = null) =>
        db.SstWorkPermitEvents.Add(new() { CompanyId = Company, BranchId = Branch, PermitId = row.Id, OperationId = operation,
            ActorId = UserId, Actor = access.User.Name, Action = action, Note = note, Version = row.Version, At = Now, Document = document });
    private static void RequireStatus(SstWorkPermit row, string expected)
    {
        if (row.Status != expected) throw new InvalidData("A situação da permissão não permite esta ação.");
    }
    public static string ActionLabel(string action) => action switch
    {
        Submit => "Enviada para revisão",
        Approve => "Autorizada",
        Return => "Devolvida para ajuste",
        Renew => "Revalidada",
        Close => "Encerrada",
        Cancel => "Cancelada",
        Archive => "Arquivada",
        Restore => "Restaurada",
        _ => action
    };
    private static string CsvCell(string value)
    {
        var leading = value.TrimStart();
        var formatted = leading.Length > 0 && "=+-@".Contains(leading[0]) ? "'" + value : value;
        return "\"" + formatted.Replace("\"", "\"\"") + "\"";
    }
}
