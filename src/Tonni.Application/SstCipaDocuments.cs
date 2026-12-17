using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SstCipa
{
    public async Task<Guid> AddFileAsync(Guid id, Guid operation, string? kind, Upload file, CancellationToken ct)
    {
        Require();
        RequireOperation(operation);
        await LockAsync(ct);
        var cycle = await FindAsync(id, ct);
        if (!cycle.Active) throw new InvalidData("Restaure o ciclo antes de anexar documentos.");
        if (kind is null || !DocumentKinds.Contains(kind)) throw new InvalidData("Selecione um tipo de documento da CIPA.");
        return await StoreFileAsync(cycle, operation, kind, file, ct);
    }

    private async Task<Guid> StoreFileAsync(SstCipaCycle cycle, Guid operation, string kind, Upload upload, CancellationToken ct)
    {
        if (await Files(cycle.Id).Where(row => row.OperationId == operation).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid previous)
            return previous;
        var input = await SstPrevention.ReadEvidenceAsync(upload, verifier, false, ct);
        var file = new SstCipaFile { CompanyId = Company, BranchId = Branch, CycleId = cycle.Id, OperationId = operation, Kind = kind,
            Name = input.Name, Media = input.Media, Actor = access.User.Name, At = DateTimeOffset.UtcNow,
            ObjectKey = $"{Company:N}/{Branch:N}/sst-cipa/{Guid.NewGuid():N}" };
        await storage.PutAsync(file.ObjectKey, input.Bytes, input.Media, ct);
        try
        {
            db.SstCipaFiles.Add(file);
            HistoryEntry(cycle, Guid.NewGuid(), "Documento anexado", new { note = kind });
            await AuditAsync(file.Id, "sst.cipa_anexar", ct);
        }
        catch
        {
            try { await storage.DeleteAsync(file.ObjectKey, CancellationToken.None); } catch { }
            throw;
        }
        return file.Id;
    }

    public async Task<SstPreventionFile> FileAsync(Guid id, Guid fileId, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        await FindAsync(id, ct);
        var file = await Files(id).AsNoTracking().SingleOrDefaultAsync(row => row.Id == fileId, ct) ?? throw new MissingRecord();
        var bytes = await storage.GetAsync(file.ObjectKey, ct) ?? throw new MissingRecord();
        await AuditAsync(file.Id, "sst.cipa_baixar", ct);
        return new(bytes, file.Name, file.Media);
    }

    public async Task<SstPreventionFile> ExportAsync(Guid id, string kind, Guid? candidate, bool preview, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var view = await DetailAsync(id, ct);
        var cycle = view.Cycle;
        var code = Code(cycle);
        var header = new List<string> { $"{access.Unit.Company} · {access.Unit.Branch}", $"{code} · {cycle.Title}",
            $"{view.Site.Employer} · {view.Site.Name}", $"Comissão eleitoral: {cycle.Commission}", "" };
        string heading;
        switch (kind)
        {
            case "edital":
                heading = "Edital de convocação da CIPA";
                header.Add($"Data do edital: {Day(cycle.NoticeDay)}");
                header.Add($"Período de inscrições: {Day(cycle.RegistrationStart)} a {Day(cycle.RegistrationEnd)}");
                header.Add($"Eleição: {Day(cycle.ElectionDay)} · {Time(cycle.OpenMinute)} a {Time(cycle.CloseMinute)} (Brasília)");
                header.Add($"Vagas dos empregados: {cycle.Seats} titulares e {cycle.Alternates} suplentes");
                break;
            case "inscricao":
                var row = view.Candidates.SingleOrDefault(item => item.Id == candidate) ?? throw new MissingRecord();
                heading = "Comprovante de inscrição da CIPA";
                header.Add($"Candidatura: {RecordCode.Format(row.Number, "CA")} · {row.Worker} · matrícula {row.Registration}");
                header.Add($"Inscrição registrada em {Day(row.RegisteredOn)} · {(row.Withdrawn ? "Retirada" : "Registrada")}");
                break;
            case "candidaturas":
                if (cycle.Status is Draft or Registration) throw new InvalidData("Finalize as inscrições antes de emitir a relação de candidaturas.");
                heading = "Relação de candidaturas da CIPA";
                header.AddRange(view.Candidates.Where(row => !row.Withdrawn).Select(row => $"{RecordCode.Format(row.Number, "CA")} · {row.Worker}"));
                break;
            case "apuracao":
                heading = "Ata de eleição e apuração da CIPA";
                var result = view.Result;
                if (result is null && preview) result = await PreviewCountAsync(id, ct);
                if (result is null) throw new InvalidData("Publique o resultado para emitir a ata de apuração.");
                header.Add($"Votação encerrada em {Day(result.ElectionDay)} · dia {result.Round}");
                header.Add($"Eleitores: {result.Eligible} · Participantes: {result.Voted} · Brancos: {result.Blank} · Nulos: {result.Void}");
                header.Add($"Vagas: {cycle.Seats} titulares e {cycle.Alternates} suplentes");
                if (!string.IsNullOrWhiteSpace(result.TieNote)) header.Add($"Decisão da comissão: {result.TieNote}");
                header.AddRange(result.Rows.Select(row => $"{row.Name} · {row.Votes} voto(s) · {row.Result}"));
                break;
            case "posse":
                heading = "Ata de posse da CIPA";
                var mandate = view.Mandate ?? throw new InvalidData("Registre a composição e o mandato para emitir a ata de posse.");
                header.Add($"Duração: {Day(mandate.Starts)} a {Day(mandate.Ends)}");
                header.Add($"Presidente: {mandate.President} · Vice-presidente: {mandate.VicePresident}");
                header.Add("Titulares da organização: " + string.Join(", ", mandate.EmployerMembers));
                header.Add("Suplentes da organização: " + string.Join(", ", mandate.EmployerAlternates));
                header.AddRange(view.Result!.Rows.Where(row => row.Result is Elected or Alternate)
                    .Select(row => $"Representação dos empregados · {row.Result}: {row.Name}"));
                break;
            default: throw new MissingRecord();
        }
        if (kind is "apuracao" or "posse") header.AddRange(["", "Assinaturas dos representantes da organização e dos empregados", "________________________________________"]);
        if (preview || cycle.Status == Draft) header.Insert(0, "Prévia para conferência");
        await AuditAsync(id, "sst.cipa_exportar", ct, kind);
        return new(PdfReport.Create(heading, header), $"{code}-{kind}{(preview ? "-previa" : "")}.pdf");
    }

    private static string Day(DateOnly value) => value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static string Time(int minutes) => TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minutes)).ToString("HH:mm", CultureInfo.InvariantCulture);
}
