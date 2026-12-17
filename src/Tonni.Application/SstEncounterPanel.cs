using System.Data;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstEncounterSelection(Guid Id, int Version);
public sealed record SstEncounterBatch(IReadOnlyList<SstEncounterSelection>? Items, string? Status);
public sealed record SstEncounterCharge(Guid Operation, int Version, decimal? Amount, DateOnly? Due, string? Method);
public sealed record SstEncounterBilling(Guid Id, string Code, decimal Amount, decimal Received, string Method, DateOnly Due, bool Canceled);
public sealed record SstEncounterEsocialEntry(Guid Id, string Code, string Environment, string Status, bool CurrentAso);
public sealed record SstEncounterEsocial(Guid? Aso, IReadOnlyList<SstEncounterEsocialEntry> Events);

public sealed partial class SstEncounters
{
    public bool MayReadBilling => access.Unit.Can(Permission.Finance);
    public bool MayCreateBilling => MayReadBilling && access.Unit.Administrator;
    public static IReadOnlyList<string> BatchStatuses { get; } = [Outpatient, InQueue, Active];

    public async Task<string> CreateCpfFilterAsync(string? cpf, CancellationToken ct)
    {
        Require();
        if (string.IsNullOrWhiteSpace(cpf) || cpf.Length > 20) throw new InvalidData("Informe um CPF completo e válido.");
        var hash = await structure.LookupCpfHashAsync(cpf, create: false, ct);
        var filter = CpfProtector().Protect(hash ?? "sem-indice", TimeSpan.FromMinutes(20));
        await AuditAsync(Branch, "sst.prontuario_buscar_cpf", ct);
        return filter;
    }

    private string ReadCpfFilter(string filter)
    {
        if (filter.Length > 512) throw ExpiredCpfFilter();
        try { return CpfProtector().Unprotect(filter); }
        catch (CryptographicException) { throw ExpiredCpfFilter(); }
    }

    private ITimeLimitedDataProtector CpfProtector() => protection?.CreateProtector("Tonni.SST.Atendimento.BuscaCpf.v1",
        Company.ToString("D"), Branch.ToString("D"), Actor.ToString("D")).ToTimeLimitedDataProtector()
        ?? throw new ExternalUnavailable("A proteção da busca por CPF está indisponível.");

    private static InvalidData ExpiredCpfFilter() => new("A busca por CPF expirou. Informe o CPF novamente.");

    public async Task<int> ChangeBatchAsync(SstEncounterBatch input, CancellationToken ct)
    {
        Require();
        if (input.Status is not { } status || !BatchStatuses.Contains(status) || input.Items is not { Count: >= 1 and <= PageSize } items
            || items.Any(item => item is null || item.Id == Guid.Empty || item.Version < 1)
            || items.Select(item => item.Id).Distinct().Count() != items.Count)
            throw new InvalidData("Selecione até 25 atendimentos distintos e uma situação disponível para o lote.");
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockClinicalWriteAsync(db, access, ct);
        var ids = items.Select(item => item.Id).ToArray();
        var rows = await Visible.Where(row => ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
        if (rows.Count != ids.Length) throw new MissingRecord();
        foreach (var item in items)
        {
            var row = rows[item.Id];
            if (row.Version != item.Version) throw new ConcurrentEdit();
            if (row.Status == status || !NextStatuses(row.Status).Contains(status))
                throw new InvalidData("Há atendimentos selecionados que não podem passar para essa situação.");
        }
        foreach (var row in rows.Values) SetStatus(row, status);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return rows.Count;
    }

    private void SetStatus(SstEncounter row, string status)
    {
        row.Status = status;
        row.Version++;
        audit.Log(row.Id, "sst.prontuario_situacao", detail: status);
    }

    internal static string NormalizeLabels(string labels)
    {
        var text = CompanyService.Text(labels, "Etiquetas", 250, false);
        var values = text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (values.Length > 6 || values.Any(value => value.Length > 40 || value.Any(char.IsControl)))
            throw new InvalidData("Informe até seis etiquetas de até 40 caracteres, separadas por vírgulas.");
        return string.Join(", ", values.Distinct(StringComparer.OrdinalIgnoreCase));
    }

    private async Task<Dictionary<Guid, SstEncounterEsocial>> EsocialAsync(Guid[] orderIds, CancellationToken ct)
    {
        if (orderIds.Length == 0) return [];
        var events = await SstEsocialEvents.CurrentVisibleRevisions(db, access)
            .Where(entry => entry.Record.Kind == SstEsocialSources.Medical && entry.Record.OrderId != null && orderIds.Contains(entry.Record.OrderId.Value))
            .OrderBy(entry => entry.Record.Environment).ThenByDescending(entry => entry.Record.SequenceNumber)
            .Select(entry => new { Order = entry.Record.OrderId!.Value, entry.Record.Id, entry.Record.SequenceNumber, entry.Record.Environment,
                entry.Record.SourceId, entry.Status })
            .ToArrayAsync(ct);
        var documents = await db.IssuedStageDocuments.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch
            && orderIds.Contains(row.OrderId) && row.Kind == "aso" && db.SstExams.Any(exam => exam.CompanyId == Company
                && exam.BranchId == Branch && exam.OrderId == row.OrderId && exam.Status == SstExams.Performed))
            .OrderByDescending(row => row.Issued).ThenByDescending(row => row.Id).Select(row => new { row.Id, row.OrderId }).ToArrayAsync(ct);
        var byOrder = events.ToLookup(row => row.Order);
        var byDocument = documents.GroupBy(row => row.OrderId).ToDictionary(group => group.Key, group => (Guid?)group.First().Id);
        return orderIds.ToDictionary(order => order, order =>
        {
            var aso = byDocument.GetValueOrDefault(order);
            var current = byOrder[order].GroupBy(row => row.Environment)
                .Select(group => group.FirstOrDefault(row => row.SourceId == aso) ?? group.First())
                .Select(row => new SstEncounterEsocialEntry(row.Id, RecordCode.Format(row.SequenceNumber, SstEsocialEvents.Prefix),
                    row.Environment, row.Status, row.SourceId == aso)).ToArray();
            return new SstEncounterEsocial(aso, current);
        });
    }

    private IQueryable<SstEncounterBill> Bills => db.SstEncounterBills.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<WorkshopReceivable> Titles => db.WorkshopReceivables.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private async Task<Dictionary<Guid, SstEncounterBilling>> BillsAsync(Guid[] encounters, CancellationToken ct)
    {
        if (!MayReadBilling || encounters.Length == 0) return [];
        var rows = await (from link in Bills.AsNoTracking()
                          join title in Titles on link.ReceivableId equals title.Id
                          where encounters.Contains(link.EncounterId)
                          select new { link.EncounterId, title.Id, title.SequenceNumber, title.Amount, title.Received,
                              title.ExpectedMethod, title.DueOn, title.CancelledAt }).ToArrayAsync(ct);
        return rows.ToDictionary(row => row.EncounterId, row => new SstEncounterBilling(row.Id, RecordCode.Format(row.SequenceNumber, WorkshopReceivables.Prefix),
            row.Amount, row.Received, row.ExpectedMethod, row.DueOn, row.CancelledAt.HasValue));
    }

    public async Task<Guid> BillAsync(Guid id, SstEncounterCharge input, CancellationToken ct)
    {
        Require();
        if (!MayCreateBilling) throw new AccessDenied();
        if (input.Operation == Guid.Empty || input.Amount is not decimal amount || input.Due is not DateOnly due)
            throw new InvalidData("Informe valor, vencimento e identificador da cobrança.");
        var method = CompanyService.Text(input.Method, "Forma de pagamento prevista", 100);
        if (!WorkshopPayables.Methods.Contains(method)) throw new InvalidData("Selecione a forma de pagamento prevista.");
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockClinicalWriteAsync(db, access, ct, requireFinance: true);
        var row = await FindAsync(id, ct);
        var existing = await (from link in Bills.AsNoTracking()
                              join title in Titles on link.ReceivableId equals title.Id
                              where link.EncounterId == id || link.OperationId == input.Operation
                              select new { Link = link, Title = title }).FirstOrDefaultAsync(ct);
        if (existing is not null)
        {
            if (existing.Link.EncounterId == id && existing.Link.OperationId == input.Operation
                && existing.Title.Amount == amount && existing.Title.DueOn == due && existing.Title.ExpectedMethod == method)
                return existing.Link.ReceivableId;
            throw new ConcurrentEdit("Já existe uma cobrança para o atendimento ou identificador informado.");
        }
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Status != Final) throw new InvalidData("Finalize o atendimento antes de gerar a cobrança.");
        var employer = await (from site in db.SstEstablishments.AsNoTracking()
                              join unit in db.ClientUnits.AsNoTracking() on site.ClientUnitId equals unit.Id
                              join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                              where site.Id == row.EstablishmentId && site.CompanyId == Company && site.BranchId == Branch
                                  && unit.CompanyId == Company && unit.BranchId == Branch && client.CompanyId == Company
                              select new { unit.Id, client.Name }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var receivable = WorkshopReceivables.AddSstEncounterCharge(db, row, employer.Id, employer.Name, due, amount, method);
        db.SstEncounterBills.Add(new() { CompanyId = Company, BranchId = Branch, EncounterId = id, ReceivableId = receivable, OperationId = input.Operation });
        await AuditAsync(id, "sst.prontuario_cobrar", ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return receivable;
    }
}
