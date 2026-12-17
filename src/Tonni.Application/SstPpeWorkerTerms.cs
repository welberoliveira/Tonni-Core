using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstWorkerTermStatus(Guid Worker, string Code, DateTimeOffset? SignedAt);

public sealed partial class SstPpeSignatures
{
    private const string TermPrefix = "TE";
    private sealed record WorkerTerm(string Name, string Registration, Guid Establishment, string Site, string Role, string Employer, string? TaxId);

    public async Task<IReadOnlyDictionary<Guid, SstWorkerTermStatus>> WorkerTermStatusesAsync(Guid[] workers, CancellationToken ct)
    {
        Require();
        if (workers.Length > SstStructure.WorkerDirectoryPageSizes.Max()) throw new InvalidData("Reduza o número de trabalhadores.");
        if (workers.Length == 0) return new Dictionary<Guid, SstWorkerTermStatus>();
        var today = SstPpe.Today;
        var rows = LocalInvites().AsNoTracking().Where(row => row.TermNumber != null && workers.Contains(row.WorkerId)
            && (row.SignedAt != null || row.RevokedAt == null && row.ExpiresOn >= today));
        return await rows.Select(row => new SstWorkerTermStatus(row.WorkerId, row.Code, row.SignedAt)).ToDictionaryAsync(row => row.Worker, ct);
    }

    public async Task<SstPreventionFile> PreviewWorkerTermAsync(Guid worker, CancellationToken ct)
    {
        Require();
        var profile = await WorkerTermAsync(worker, ct);
        var latest = await SourceInvites(SstPpeSigningKind.WorkerTerm, worker).AsNoTracking()
            .OrderByDescending(row => row.TermNumber)
            .Select(row => new { row.Code, row.DocumentPdf, row.DocumentHash }).FirstOrDefaultAsync(ct);
        if (latest is not null && !FixedMatch(latest.DocumentHash, Digest(latest.DocumentPdf))) throw new MissingRecord();
        audit.Log(worker, "sst.epi_termo_previa");
        await db.SaveChangesAsync(ct);
        return latest is null ? new(TermPdf(profile, null), "previa-termo-epi.pdf")
            : new(latest.DocumentPdf, $"Termo-EPI-{latest.Code}.pdf");
    }

    private async Task<ushort> NextTermNumberAsync(CancellationToken ct)
    {
        var next = (await LocalInvites().Select(row => (int?)row.TermNumber).MaxAsync(ct) ?? 0) + 1;
        if (next > ushort.MaxValue) throw new InvalidData("A sequência de termos de EPI da filial atingiu o limite.");
        return (ushort)next;
    }

    private async Task<WorkerTerm> WorkerTermAsync(Guid id, CancellationToken ct)
    {
        var company = access.CompanyId;
        var branch = access.BranchId;
        var worker = await (from person in db.SstWorkers.AsNoTracking()
                            join item in db.Catalog.AsNoTracking() on person.Id equals item.Id
                            join site in db.SstEstablishments.AsNoTracking() on person.EstablishmentId equals site.Id
                            join role in db.SstRoles.AsNoTracking() on person.RoleId equals role.Id
                            join unit in db.ClientUnits.AsNoTracking() on site.ClientUnitId equals unit.Id
                            join employer in db.Clients.AsNoTracking() on unit.ClientId equals employer.Id
                            where person.Id == id && person.CompanyId == company && person.BranchId == branch
                            select new WorkerTerm(item.Name, item.Code, site.Id, site.Name, role.Name, employer.Name, employer.TaxId))
            .SingleOrDefaultAsync(ct);
        return worker ?? throw new MissingRecord();
    }

    private static byte[] TermPdf(WorkerTerm worker, string? code) => PdfReport.Create("Termo de responsabilidade por EPI",
    [
        code is null ? "Prévia para conferência" : $"Termo {code}",
        $"Empregador: {worker.Employer}",
        $"Inscrição do empregador: {worker.TaxId ?? "Não informada"}",
        $"Estabelecimento: {worker.Site}",
        $"Trabalhador: {worker.Name}",
        $"Matrícula: {worker.Registration}",
        $"Função: {worker.Role}",
        "",
        "Compromissos do trabalhador",
        "- Usar os EPIs para a finalidade a que se destinam, conforme as orientações recebidas.",
        "- Cuidar da guarda e da conservação dos equipamentos.",
        "- Comunicar ao responsável quando um equipamento precisar de substituição.",
        "- Devolver os equipamentos conforme as orientações do empregador.",
        "",
        "Os equipamentos fornecidos e suas datas são registrados nas fichas de entrega."
    ]);
}
