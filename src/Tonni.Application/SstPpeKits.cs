using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPpeKitLine(Guid Lot, int Quantity);
public sealed record SstPpeKitInput(string? Name, IReadOnlyList<SstPpeKitLine>? Items, int Version = 0);
public sealed record SstPpeKitPart(Guid Lot, string Equipment, string Approval, string Batch, int Quantity, int Balance, DateOnly? Expiry, bool Active, bool IsPpe)
{
    public bool Available => Active && (Expiry is null || Expiry >= SstPpe.Today) && Balance >= Quantity;
}
public sealed record SstPpeKitDetail(SstPpeKit Record, IReadOnlyList<SstPpeKitPart> Items);
public sealed record SstPpeKitIssueInput(Guid Operation, int Version, Guid Worker, DateOnly? Day, string? Receiver, Guid? Project = null);
public sealed record SstPpeKitIssueSummary(Guid Id, ushort Number, string KitName, string Worker, DateOnly Day, DateTimeOffset Confirmed);
public sealed record SstPpeKitIssueDetail(SstPpeKitIssue Receipt, IReadOnlyList<SstPpeDelivery> Deliveries);

public sealed partial class SstPpe
{
    public const int MaximumKitItems = 20;
    public const string KitPrefix = "KT";
    public const string KitIssuePrefix = "KE";

    public async Task<IReadOnlyList<SstPpeKit>> KitsAsync(string? search, bool archived, int page, CancellationToken ct)
    {
        Require();
        var query = Local(db.SstPpeKits).AsNoTracking().Where(row => row.Active == !archived);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var number = RecordCode.Parse(term, KitPrefix);
            query = number.HasValue ? query.Where(row => row.Number == number) : query.Where(row => row.Name.Contains(term));
        }
        return await query.OrderBy(row => row.Name).ThenBy(row => row.Number).Skip(Offset(page)).Take(PageSize).ToArrayAsync(ct);
    }

    public async Task<SstPpeKitDetail> KitAsync(Guid id, CancellationToken ct)
    {
        Require();
        var kit = await Local(db.SstPpeKits).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var items = await (from item in Local(db.SstPpeKitItems).AsNoTracking()
                           join lot in Local(db.SstPpeLots).AsNoTracking() on item.LotId equals lot.Id
                           where item.KitId == id
                           orderby lot.Name, lot.Number
                           select new SstPpeKitPart(lot.Id, lot.Name, lot.Approval, lot.Batch, item.Quantity, lot.Balance, lot.Expiry, lot.Active, lot.IsPpe))
            .ToArrayAsync(ct);
        return new(kit, items);
    }

    public async Task<Guid> SaveKitAsync(Guid? id, SstPpeKitInput input, CancellationToken ct)
    {
        RequireAdmin();
        var name = CompanyService.Text(input.Name, "Nome do kit", 120);
        if (input.Items is not { Count: >= 1 and <= MaximumKitItems } items || items.Any(item => item is null || item.Lot == Guid.Empty
            || item.Quantity is < 1 or > 9999) || items.Select(item => item.Lot).Distinct().Count() != items.Count)
            throw new InvalidData("Informe de 1 a 20 lotes distintos com quantidades entre 1 e 9.999 unidades.");
        await LockAsync(ct);
        var kits = Local(db.SstPpeKits);
        var kit = id is Guid key ? await FindKitAsync(key, ct) : new SstPpeKit { CompanyId = Company, BranchId = Branch };
        if (id.HasValue && (kit.Version != input.Version || !kit.Active)) throw new ConcurrentEdit();
        if (await kits.AnyAsync(row => row.Id != kit.Id && row.Name == name, ct))
            throw new InvalidData("Já existe um kit com este nome na filial.");
        var ids = items.Select(item => item.Lot).ToArray();
        var today = Today;
        if (await Local(db.SstPpeLots).CountAsync(row => ids.Contains(row.Id) && row.Active && (row.Expiry == null || row.Expiry >= today), ct) != ids.Length)
            throw new InvalidData("Selecione lotes ativos e dentro da validade nesta filial.");
        var prior = await Local(db.SstPpeKitItems).Where(row => row.KitId == kit.Id).ToDictionaryAsync(row => row.LotId, ct);
        if (id.HasValue) kit.Version++;
        else
        {
            kit.Number = await NextAsync(kits.Select(row => (int?)row.Number), ct);
            db.SstPpeKits.Add(kit);
        }
        kit.Name = name;
        foreach (var item in items)
        {
            if (prior.Remove(item.Lot, out var row)) row.Quantity = item.Quantity;
            else db.SstPpeKitItems.Add(new() { CompanyId = Company, BranchId = Branch, KitId = kit.Id, LotId = item.Lot, Quantity = item.Quantity });
        }
        db.SstPpeKitItems.RemoveRange(prior.Values);
        await AuditAsync(kit.Id, id.HasValue ? "sst.epi_kit_editar" : "sst.epi_kit_cadastrar", ct);
        return kit.Id;
    }

    public async Task SetKitActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        RequireAdmin();
        await LockAsync(ct);
        var kit = await FindKitAsync(id, ct);
        if (kit.Active == active) return;
        if (kit.Version != version) throw new ConcurrentEdit();
        kit.Active = active;
        kit.Version++;
        await AuditAsync(id, active ? "sst.epi_kit_restaurar" : "sst.epi_kit_arquivar", ct);
    }

    public async Task<IReadOnlyList<SstPpeKitIssueSummary>> KitIssuesAsync(Guid? kit, int page, CancellationToken ct)
    {
        Require();
        if (kit.HasValue && !await Local(db.SstPpeKits).AnyAsync(row => row.Id == kit, ct)) throw new MissingRecord();
        var issues = Local(db.SstPpeKitIssues).AsNoTracking();
        if (kit.HasValue) issues = issues.Where(row => row.KitId == kit);
        var history = await issues.OrderByDescending(row => row.Number).Skip(Offset(page)).Take(PageSize)
            .Select(row => new SstPpeKitIssueSummary(row.Id, row.Number, row.KitName,
                db.SstPpeDeliveries.Where(item => item.CompanyId == row.CompanyId && item.BranchId == row.BranchId && item.KitIssueId == row.Id)
                    .OrderBy(item => item.Number).Select(item => item.Worker).FirstOrDefault() ?? "", row.DeliveredOn, row.ConfirmedAt)).ToArrayAsync(ct);
        await AuditAsync(kit ?? Branch, "sst.epi_kit_entrega_listar", ct);
        return history;
    }

    public async Task<SstPpeKitIssueDetail> KitIssueAsync(Guid id, CancellationToken ct)
    {
        Require();
        var issue = await Local(db.SstPpeKitIssues).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var rows = await Local(db.SstPpeDeliveries).AsNoTracking().Where(row => row.KitIssueId == id).OrderBy(row => row.Number).ToArrayAsync(ct);
        await AuditAsync(id, "sst.epi_kit_entrega_consultar", ct);
        return new(issue, rows);
    }

    public async Task<Guid> IssueKitAsync(Guid id, SstPpeKitIssueInput input, CancellationToken ct)
    {
        Require();
        var today = Today;
        if (input.Operation == Guid.Empty || input.Worker == Guid.Empty || input.Day is not { Year: >= 1000 } day || day > today)
            throw new InvalidData("Confira o trabalhador e informe uma data de entrega válida até hoje.");
        var receiver = CompanyService.Text(input.Receiver, "Pessoa que recebeu", 150);
        await LockAsync(ct);
        var selectedProject = input.Project == Guid.Empty ? null : input.Project;
        var issues = Local(db.SstPpeKitIssues);
        var prior = await issues.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (prior is not null)
        {
            if (!Administrator && prior.AuthorId != access.User.Id) throw new MissingRecord();
            if (prior.KitId != id || prior.KitVersion != input.Version || prior.WorkerId != input.Worker || prior.DeliveredOn != day || prior.Receiver != receiver
                || prior.ProjectId != selectedProject)
                throw new ConcurrentEdit("Esta operação já foi usada para outra entrega de kit.");
            return prior.Id;
        }
        var kit = await FindKitAsync(id, ct);
        if (!kit.Active || kit.Version != input.Version) throw new ConcurrentEdit("O kit mudou. Atualize a página e confira a composição.");
        var worker = await structure.GetAsync(SstStructure.Workers, input.Worker, ct);
        if (!worker.Active) throw new InvalidData("Selecione um trabalhador ativo.");
        var establishment = await structure.ActiveEstablishmentAsync(worker.Form.Parent, ct);
        var project = await DeliveryProjectAsync(selectedProject, establishment, worker.Id, day, null, ct);
        var items = await (from component in Local(db.SstPpeKitItems)
                           join lot in Local(db.SstPpeLots) on component.LotId equals lot.Id
                           where component.KitId == id
                           orderby lot.Name, lot.Number
                           select new { Lot = lot, component.Quantity }).ToArrayAsync(ct);
        if (items.Length == 0) throw new InvalidData("Cadastre os itens do kit antes de usar.");
        foreach (var item in items)
        {
            EnsureValid(item.Lot, today);
            if (item.Lot.Balance < item.Quantity) throw new InvalidData($"Saldo insuficiente no lote {item.Lot.Batch} de {item.Lot.Name}.");
        }
        var first = await NextAsync(Local(db.SstPpeDeliveries).Select(row => (int?)row.Number), ct);
        if (first + items.Length - 1 > ushort.MaxValue) throw new InvalidData("A sequência de códigos foi esgotada.");
        var issue = new SstPpeKitIssue
        {
            Id = input.Operation, CompanyId = Company, BranchId = Branch, KitId = kit.Id, KitName = kit.Name, KitVersion = kit.Version,
            Number = await NextAsync(issues.Select(row => (int?)row.Number), ct), WorkerId = worker.Id, EstablishmentId = establishment.Id,
            AuthorId = access.User.Id, DeliveredOn = day, ConfirmedAt = DateTimeOffset.UtcNow, Receiver = receiver, ProjectId = project?.Id
        };
        db.SstPpeKitIssues.Add(issue);
        var code = RecordCode.Format(issue.Number, KitIssuePrefix);
        for (var i = 0; i < items.Length; i++)
        {
            var item = items[i];
            var delivery = new SstPpeDelivery { CompanyId = Company, BranchId = Branch, OperationId = Guid.NewGuid(),
                KitIssueId = issue.Id, Number = (ushort)(first + i), AuthorId = access.User.Id, Author = Author() };
            FillDelivery(delivery, worker, establishment, item.Lot, item.Quantity, day, null, project);
            db.SstPpeDeliveries.Add(delivery);
            ConfirmDelivery(delivery, item.Lot, receiver, issue.ConfirmedAt, $"Entrega de kit {code}");
            audit.Log(delivery.Id, "sst.epi_entrega_confirmar");
        }
        await AuditAsync(issue.Id, "sst.epi_kit_entregar", ct);
        return issue.Id;
    }

    public async Task<SstPreventionFile> KitReceiptAsync(Guid id, CancellationToken ct)
    {
        RequireReport();
        var issue = await KitIssueAsync(id, ct);
        await AuditAsync(id, "sst.epi_kit_ficha_exportar", ct);
        return SheetPdf(issue.Deliveries, $"{RecordCode.Format(issue.Receipt.Number, KitIssuePrefix)}.pdf");
    }

    private async Task<SstPpeKit> FindKitAsync(Guid id, CancellationToken ct) =>
        await Local(db.SstPpeKits).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
}
