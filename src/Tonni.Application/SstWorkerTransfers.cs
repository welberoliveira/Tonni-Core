using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstTransferLine(Guid Worker, int Version, Guid Role, string? Registration, string? Employment, DateOnly? Admission, Guid? ThirdPartyId = null);
public sealed record SstTransferInput(Guid Source, Guid Destination, string? Reason, SstTransferLine[]? Lines);
public sealed record SstTransferCandidate(Guid Id, string Name, string Registration, int Version, string Employment, DateOnly? Admission, Guid? ThirdPartyId = null);
public sealed record SstTransferPreviewLine(Guid Worker, string Name, string SourceRegistration, string DestinationRegistration,
    string DestinationRole, string Employment, DateOnly? Admission, string? ThirdPartyName = null);
public sealed record SstTransferPreview(string Token, string Source, string Destination, string Reason, IReadOnlyList<SstTransferPreviewLine> Workers);
public sealed record SstTransferReceipt(Guid Id, ushort Number, string Source, string Destination, string Author, DateTimeOffset Created, string Reason,
    int Count, IReadOnlyList<SstTransferReceiptLine>? Workers = null)
{
    public string Code => RecordCode.Format(Number, "TF");
}
public sealed record SstTransferReceiptLine(Guid SourceWorker, Guid DestinationWorker, string Name, string SourceRegistration,
    string DestinationRegistration, string DestinationRole, string Employment, DateOnly? Admission, string? ThirdPartyName = null);
public sealed record SstTransferHistoryPage(IReadOnlyList<SstTransferReceipt> Items, int Page, bool HasNext);
public sealed record SstTransferRelation(Guid Id, ushort Number, Guid OtherWorker, bool Outgoing)
{
    public string Code => RecordCode.Format(Number, "TF");
}

public sealed class SstWorkerTransfers(TonniDb db, SstStructure structure, Access access, AccessService audit, IDataProtectionProvider protection)
{
    public const int Limit = 25;
    private readonly ITimeLimitedDataProtector tokens = protection.CreateProtector("Tonni.SST.Trabalhadores.Transferencia.v1").ToTimeLimitedDataProtector();
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    private sealed record TransferSite(Guid Id, Guid Employer, string Title, int Version);
    private sealed record PlannedLine(SstTransferPreviewLine Preview, int Version, Guid Role, int RoleVersion, Guid? ThirdPartyId = null);
    private sealed record TransferPlan(TransferSite Source, TransferSite Destination, string Reason, PlannedLine[] Lines);
    private sealed record ProtectedPlan(Guid Operation, Guid Company, Guid Branch, Guid Actor, SstTransferInput Input, TransferPlan Plan);

    public void RequireManage()
    {
        structure.Require(SstStructure.Workers);
        access.RequireAdmin();
    }

    public async Task<SstDirectoryPage<string, SstTransferCandidate>> CandidatesAsync(Guid source, string? search, int page, CancellationToken ct)
    {
        RequireManage();
        await structure.ActiveEstablishmentAsync(source, ct);
        var term = CompanyService.Text(search, "Busca", 150, false);
        var rows = from worker in Local(db.SstWorkers).AsNoTracking()
                   join item in Local(db.Catalog).AsNoTracking() on worker.Id equals item.Id
                   where worker.EstablishmentId == source && item.Active
                   select new { item.Id, item.Name, item.Code, item.Version, worker.Employment, worker.AdmittedOn, worker.ThirdPartyId };
        if (term.Length > 0) rows = rows.Where(row => row.Name.Contains(term) || row.Code.Contains(term));
        var total = await rows.CountAsync(ct);
        page = Math.Clamp(page, 1, SstDirectoryPagination.Pages(total, Limit));
        var candidates = await rows.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip((page - 1) * Limit).Take(Limit)
            .Select(row => new SstTransferCandidate(row.Id, row.Name, row.Code, row.Version, row.Employment, row.AdmittedOn, row.ThirdPartyId)).ToArrayAsync(ct);
        audit.Log(source, "sst.transferencia_listar_trabalhadores");
        await db.SaveChangesAsync(ct);
        return new(term, page, Limit, total, candidates);
    }

    public async Task<IReadOnlyList<SstTransferCandidate>> SelectionAsync(Guid source, Guid[]? selected, CancellationToken ct)
    {
        RequireManage();
        if (selected is not { Length: > 0 and <= Limit } || selected.Distinct().Count() != selected.Length)
            throw new InvalidData($"Selecione de 1 a {Limit} trabalhadores distintos.");
        await structure.ActiveEstablishmentAsync(source, ct);
        var candidates = await (from worker in Local(db.SstWorkers).AsNoTracking()
                                join item in Local(db.Catalog).AsNoTracking() on worker.Id equals item.Id
                                where worker.EstablishmentId == source && item.Active && selected.Contains(item.Id)
                                orderby item.Name, item.Id
                                select new SstTransferCandidate(item.Id, item.Name, item.Code, item.Version, worker.Employment, worker.AdmittedOn, worker.ThirdPartyId))
            .ToArrayAsync(ct);
        if (candidates.Length != selected.Length) throw new InvalidData("Selecione apenas trabalhadores ativos do estabelecimento de origem.");
        return candidates;
    }

    public async Task<SstTransferPreview> PreviewAsync(SstTransferInput input, CancellationToken ct)
    {
        RequireManage();
        var plan = await PlanAsync(input, ct);
        var draft = new ProtectedPlan(Guid.NewGuid(), Company, Branch, access.User.Id, input, plan);
        var token = tokens.Protect(JsonSerializer.Serialize(draft), TimeSpan.FromMinutes(20));
        audit.Log(plan.Source.Id, "sst.transferencia_prever", detail: $"Trabalhadores: {plan.Lines.Length}");
        await db.SaveChangesAsync(ct);
        return new(token, plan.Source.Title, plan.Destination.Title, plan.Reason, plan.Lines.Select(row => row.Preview).ToArray());
    }

    public async Task<SstTransferReceipt> ConfirmAsync(string? token, CancellationToken ct)
    {
        RequireManage();
        var draft = Open(token);
        if (draft.Company != Company || draft.Branch != Branch || draft.Actor != access.User.Id) throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        if (!await DbScope.BranchAdministratorAsync(db, Company, Branch, access.User.Id, ct)) throw new AccessDenied();
        var previous = await Local(db.SstWorkerTransfers).AsNoTracking().SingleOrDefaultAsync(row => row.Id == draft.Operation, ct);
        if (previous is not null) return await ReceiptAsync(previous, ct);
        TransferPlan plan;
        try { plan = await PlanAsync(draft.Input, ct); }
        catch (InvalidData error) { throw new ConcurrentEdit($"{error.Message} Gere uma nova prévia."); }
        if (plan.Source != draft.Plan.Source || plan.Destination != draft.Plan.Destination || !plan.Lines.SequenceEqual(draft.Plan.Lines))
            throw new ConcurrentEdit("Os dados ocupacionais mudaram. Gere uma nova prévia.");

        var number = (await Local(db.SstWorkerTransfers).Select(row => (int?)row.Number).MaxAsync(ct) ?? 0) + 1;
        if (number > ushort.MaxValue) throw new InvalidData("A sequência de transferências da filial atingiu o limite.");
        var transfer = new SstWorkerTransfer
        {
            Id = draft.Operation, CompanyId = Company, BranchId = Branch, Number = (ushort)number,
            SourceEstablishmentId = plan.Source.Id, DestinationEstablishmentId = plan.Destination.Id, Source = plan.Source.Title,
            Destination = plan.Destination.Title, ActorId = access.User.Id, Author = access.User.Name[..Math.Min(access.User.Name.Length, 150)],
            Created = DateTimeOffset.UtcNow, Reason = plan.Reason
        };
        db.SstWorkerTransfers.Add(transfer);
        var items = new List<SstWorkerTransferItem>();
        foreach (var line in plan.Lines)
        {
            var entry = line.Preview;
            var source = await Local(db.Catalog).SingleAsync(row => row.Id == entry.Worker, ct);
            var sourceWorker = await Local(db.SstWorkers).AsNoTracking().SingleAsync(row => row.Id == entry.Worker, ct);
            var next = await structure.SaveWorkerAsync(null, new()
            {
                Parent = plan.Destination.Id, Role = line.Role, Code = entry.DestinationRegistration, Name = entry.Name,
                Employment = entry.Employment, AdmittedOn = entry.Admission, ThirdPartyId = line.ThirdPartyId
            }, linkLegacy: false, ct);
            var destinationWorker = db.SstWorkers.Local.Single(row => row.Id == next);
            destinationWorker.CpfHash = sourceWorker.CpfHash;
            destinationWorker.ProtectedBirthDate = structure.ProtectBirthDate(next, structure.ReadBirthDate(sourceWorker.Id, sourceWorker.ProtectedBirthDate));
            source.Active = false;
            source.Version++;
            var item = new SstWorkerTransferItem
            {
                SourceWorkerId = source.Id, DestinationWorkerId = next, TransferId = transfer.Id, CompanyId = Company, BranchId = Branch,
                SourceEstablishmentId = plan.Source.Id, DestinationEstablishmentId = plan.Destination.Id, Name = entry.Name,
                SourceRegistration = entry.SourceRegistration, DestinationRegistration = entry.DestinationRegistration,
                DestinationRole = entry.DestinationRole, Employment = entry.Employment, Admission = entry.Admission, ThirdPartyName = entry.ThirdPartyName
            };
            items.Add(item);
            db.SstWorkerTransferItems.Add(item);
            audit.Log(source.Id, "sst.transferencia_encerrar_vinculo", detail: RecordCode.Format(transfer.Number, "TF"));
            audit.Log(next, "sst.transferencia_abrir_vinculo", detail: RecordCode.Format(transfer.Number, "TF"));
        }
        audit.Log(transfer.Id, "sst.transferencia_confirmar", detail: $"Trabalhadores: {items.Count}");
        await db.SaveChangesAsync(ct);
        return Receipt(transfer, items.Select(ReceiptLine).ToArray());
    }

    public async Task<SstTransferHistoryPage> ListAsync(int page, CancellationToken ct)
    {
        structure.Require(SstStructure.Workers);
        page = Math.Clamp(page, 1, 10000);
        var rows = await Local(db.SstWorkerTransfers).AsNoTracking().OrderByDescending(row => row.Number)
            .Skip((page - 1) * Limit).Take(Limit + 1)
            .Select(row => new SstTransferReceipt(row.Id, row.Number, row.Source, row.Destination, row.Author, row.Created, row.Reason,
                Local(db.SstWorkerTransferItems).Count(item => item.TransferId == row.Id), null)).ToArrayAsync(ct);
        audit.Log(Branch, "sst.transferencia_listar");
        await db.SaveChangesAsync(ct);
        return new(rows.Take(Limit).ToArray(), page, rows.Length > Limit);
    }

    public async Task<SstTransferReceipt> ReadAsync(Guid id, CancellationToken ct)
    {
        structure.Require(SstStructure.Workers);
        var record = await Local(db.SstWorkerTransfers).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var receipt = await ReceiptAsync(record, ct);
        audit.Log(id, "sst.transferencia_consultar");
        await db.SaveChangesAsync(ct);
        return receipt;
    }

    public async Task<IReadOnlyList<SstTransferRelation>> RelationsAsync(Guid worker, CancellationToken ct)
    {
        structure.Require(SstStructure.Workers);
        return await (from item in Local(db.SstWorkerTransferItems).AsNoTracking()
                      join transfer in Local(db.SstWorkerTransfers).AsNoTracking() on item.TransferId equals transfer.Id
                      where item.SourceWorkerId == worker || item.DestinationWorkerId == worker
                      orderby transfer.Number descending
                      select new SstTransferRelation(transfer.Id, transfer.Number,
                          item.SourceWorkerId == worker ? item.DestinationWorkerId : item.SourceWorkerId, item.SourceWorkerId == worker)).ToArrayAsync(ct);
    }

    private async Task<TransferPlan> PlanAsync(SstTransferInput input, CancellationToken ct)
    {
        if (input.Source == input.Destination) throw new InvalidData("Escolha estabelecimentos diferentes para origem e destino.");
        if (input.Lines is not { Length: > 0 and <= Limit } lines || lines.Any(line => line is null)
            || lines.Select(line => line.Worker).Distinct().Count() != lines.Length)
            throw new InvalidData($"Informe de 1 a {Limit} trabalhadores distintos.");
        var source = await SiteAsync(input.Source, ct);
        var destination = await SiteAsync(input.Destination, ct);
        var reason = CompanyService.Text(input.Reason, "Motivo da transferência", 300);
        var people = (await SelectionAsync(source.Id, lines.Select(line => line.Worker).ToArray(), ct)).ToDictionary(row => row.Id);
        var roleIds = lines.Select(line => line.Role).Distinct().ToArray();
        var roles = await Local(db.SstRoles).AsNoTracking().Where(row => row.EstablishmentId == destination.Id && row.Active && roleIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, ct);
        if (roles.Count != roleIds.Length) throw new InvalidData("Escolha funções ativas no estabelecimento de destino.");
        var sameEmployer = source.Employer == destination.Employer;
        var planned = new List<PlannedLine>();
        foreach (var line in lines)
        {
            var worker = people[line.Worker];
            if (worker.Version != line.Version) throw new ConcurrentEdit("O vínculo de origem mudou. Selecione os trabalhadores novamente.");
            var role = roles[line.Role];
            var admission = sameEmployer ? worker.Admission : line.Admission;
            if (!sameEmployer && admission is null) throw new InvalidData("Informe a data de admissão no novo empregador.");
            var registration = CompanyService.Text(line.Registration, "Matrícula de destino", 50);
            var (name, code) = SstStructure.WorkerData(new() { Name = worker.Name, Code = registration,
                Employment = line.Employment, AdmittedOn = admission });
            if (!sameEmployer && worker.ThirdPartyId.HasValue && line.Employment == SstStructure.ThirdPartyEmployment && line.ThirdPartyId is null)
                throw new InvalidData("Escolha o prestador do destino ou indique que ficará sem prestador identificado.");
            var thirdParty = await structure.ResolveWorkerThirdPartyAsync(destination.Employer, line.Employment, line.ThirdPartyId,
                sameEmployer ? worker.ThirdPartyId : null, ct);
            planned.Add(new(new(worker.Id, name, worker.Registration, code, $"{role.Sector} · {role.Name}", line.Employment!, admission, thirdParty?.Name),
                worker.Version, role.Id, role.Version, thirdParty?.Id));
        }
        var codes = planned.Select(row => row.Preview.DestinationRegistration).ToArray();
        if (codes.Select(SstWorkerSheet.Key).Distinct().Count() != codes.Length
            || await Local(db.Catalog).AnyAsync(row => codes.Contains(row.Code), ct))
            throw new InvalidData("Cada matrícula de destino deve ser diferente e estar livre nesta filial.");
        var ids = people.Keys.ToArray();
        if (await (from link in Local(db.SstOrderExposures) join order in Local(db.Orders) on link.OrderId equals order.Id
                   where ids.Contains(link.WorkerId) && order.Closed == null && !order.Archived select link.OrderId).AnyAsync(ct))
            throw new InvalidData("Conclua as ordens vinculadas antes de transferir os trabalhadores.");
        if (await Local(db.SstExams).AnyAsync(row => ids.Contains(row.WorkerId) && (row.Status == SstExams.Scheduled || row.Status == SstExams.Invited), ct))
            throw new InvalidData("Resolva as pendências da agenda de exames dos trabalhadores selecionados.");
        if (await Local(db.SstPpeDeliveries).AnyAsync(row => ids.Contains(row.WorkerId) && row.Status == SstPpe.Pending, ct))
            throw new InvalidData("Confira as entregas de EPI aguardando confirmação dos trabalhadores selecionados.");
        return new(source, destination, reason, planned.ToArray());
    }

    private async Task<TransferSite> SiteAsync(Guid id, CancellationToken ct)
    {
        var site = await structure.ActiveEstablishmentAsync(id, ct);
        var employer = await (from unit in Local(db.ClientUnits).AsNoTracking() join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                              where unit.Id == site.ClientUnitId select client.Name).SingleAsync(ct);
        return new(site.Id, site.ClientUnitId, $"{employer} · {site.Name}", site.Version);
    }

    private ProtectedPlan Open(string? token)
    {
        const string message = "A prévia de transferência expirou ou é inválida.";
        if (string.IsNullOrWhiteSpace(token) || token.Length > 96_000) throw new InvalidData(message);
        try { return JsonSerializer.Deserialize<ProtectedPlan>(tokens.Unprotect(token)) ?? throw new InvalidData(message); }
        catch (Exception error) when (error is CryptographicException or JsonException or FormatException) { throw new InvalidData(message); }
    }

    private async Task<SstTransferReceipt> ReceiptAsync(SstWorkerTransfer record, CancellationToken ct)
    {
        var items = await Local(db.SstWorkerTransferItems).AsNoTracking().Where(row => row.TransferId == record.Id)
            .OrderBy(row => row.Name).ThenBy(row => row.SourceWorkerId).ToArrayAsync(ct);
        return Receipt(record, items.Select(ReceiptLine).ToArray());
    }

    private static SstTransferReceipt Receipt(SstWorkerTransfer row, SstTransferReceiptLine[] items) =>
        new(row.Id, row.Number, row.Source, row.Destination, row.Author, row.Created, row.Reason, items.Length, items);

    private static SstTransferReceiptLine ReceiptLine(SstWorkerTransferItem row) => new(row.SourceWorkerId, row.DestinationWorkerId,
        row.Name, row.SourceRegistration, row.DestinationRegistration, row.DestinationRole, row.Employment, row.Admission, row.ThirdPartyName);

    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);
}
