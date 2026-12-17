using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPpePurchaseInput(Guid Operation, int Version, string? Supplier, string? Reference, DateOnly? OrderedOn,
    DateOnly? ExpectedOn, string? Notes, IReadOnlyList<SstPpePurchaseLineInput>? Items);
public sealed record SstPpePurchaseLineInput(string? Equipment, string? Approval, int Quantity, decimal UnitPrice);
public sealed record SstPpePurchaseReceiptInput(Guid Operation, int Version, DateOnly? ReceivedOn, string? Reference, IReadOnlyList<SstPpeReceiptLineInput>? Items);
public sealed record SstPpeReceiptLineInput(Guid Item, Guid Lot, int Quantity);
public sealed record SstPpePurchaseSummary(Guid Id, ushort Number, string Supplier, string Reference, DateOnly OrderedOn,
    DateOnly? ExpectedOn, string Status, decimal Total);
public sealed record SstPpePurchaseView(SstPpePurchaseSummary Header, string Notes, int Version, DateTimeOffset? CanceledAt, string? CanceledBy,
    string? CancellationReason, IReadOnlyList<SstPpePurchaseItem> Items, IReadOnlyList<SstPpeReceiptSummary> Receipts);
public sealed record SstPpeReceiptOrigin(Guid PurchaseId, Guid ReceiptId);
public sealed record SstPpeReceiptSummary(Guid Id, ushort Number, DateOnly ReceivedOn, string Reference, string Author, DateTimeOffset Created);
public sealed record SstPpeReceiptItemView(Guid Lot, string Equipment, string Approval, string Batch, int Quantity, int Balance, decimal UnitPrice);
public sealed record SstPpeReceiptView(SstPpePurchaseSummary Purchase, SstPpeReceiptSummary Receipt, IReadOnlyList<SstPpeReceiptItemView> Items);
public sealed record SstPpeReceivingForm(SstPpePurchaseView Purchase, IReadOnlyDictionary<Guid, IReadOnlyList<SstChoice>> Choices);

public sealed partial class SstPpe
{
    public const string PurchaseOpen = "Em aberto";
    public const string PurchasePartial = "Recebida parcialmente";
    public const string PurchaseReceived = "Recebida";
    public const string PurchaseCanceled = "Cancelada";
    public const string PurchaseRemainderCanceled = "Saldo cancelado";
    public const string PurchasePrefix = "CP";
    public const string PurchaseReceiptPrefix = "RE";
    public const int MaximumPurchaseLines = 20;
    public static IReadOnlyList<string> PurchaseStatuses { get; } =
        [PurchaseOpen, PurchasePartial, PurchaseReceived, PurchaseCanceled, PurchaseRemainderCanceled];
    public bool MayManagePurchases => Administrator && access.Unit.Can(Permission.Operations) && access.Unit.Can(Permission.Finance);

    public void RequirePurchases()
    {
        RequireAdmin();
        access.Require(Permission.Finance);
    }

    public static bool AcceptsReceipt(string status) => status is PurchaseOpen or PurchasePartial;

    public async Task<IReadOnlyList<SstPpePurchaseSummary>> PurchasesAsync(string? search, string? status, DateOnly? from, DateOnly? to,
        int page, CancellationToken ct)
    {
        RequirePurchases();
        CheckPeriod(from, to);
        var term = CompanyService.Text(search, "Busca", 150, false);
        var rows = Local(db.SstPpePurchases).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!PurchaseStatuses.Contains(status)) throw new InvalidData("Selecione uma situação da lista.");
            rows = rows.Where(row => row.Status == status);
        }
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, PurchasePrefix);
            rows = number.HasValue ? rows.Where(row => row.Number == number) : rows.Where(row => row.Supplier.Contains(term) || row.Reference.Contains(term));
        }
        if (from.HasValue) rows = rows.Where(row => row.OrderedOn >= from);
        if (to.HasValue) rows = rows.Where(row => row.OrderedOn <= to);
        var purchases = await rows.OrderByDescending(row => row.OrderedOn).ThenByDescending(row => row.Number)
            .Skip(Offset(page)).Take(PageSize).ToArrayAsync(ct);
        var ids = purchases.Select(row => row.Id).ToArray();
        var totals = await Local(db.SstPpePurchaseItems).AsNoTracking().Where(row => ids.Contains(row.PurchaseId))
            .GroupBy(row => row.PurchaseId).Select(set => new { Id = set.Key, Total = set.Sum(item => item.Quantity * item.UnitPrice) })
            .ToDictionaryAsync(row => row.Id, row => row.Total, ct);
        await AuditAsync(Branch, "sst.epi_compra_listar", ct);
        return purchases.Select(row => Summary(row, totals.GetValueOrDefault(row.Id))).ToArray();
    }

    public async Task<SstPpePurchaseView> PurchaseAsync(Guid id, CancellationToken ct)
    {
        RequirePurchases();
        var purchase = await Local(db.SstPpePurchases).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var items = await PurchaseItems(id).AsNoTracking().OrderBy(row => row.Equipment).ThenBy(row => row.Approval).ToArrayAsync(ct);
        var receipts = await Local(db.SstPpePurchaseReceipts).AsNoTracking().Where(row => row.PurchaseId == id)
            .OrderByDescending(row => row.Number).Select(row => new SstPpeReceiptSummary(row.Id, row.Number, row.ReceivedOn, row.Reference, row.Author, row.Created))
            .ToArrayAsync(ct);
        await AuditAsync(id, "sst.epi_compra_consultar", ct);
        return new(Summary(purchase, items.Sum(item => item.Quantity * item.UnitPrice)), purchase.Notes, purchase.Version,
            purchase.CanceledAt, purchase.CanceledBy, purchase.CancellationReason, items, receipts);
    }

    public async Task<Guid> SavePurchaseAsync(Guid? id, SstPpePurchaseInput input, CancellationToken ct)
    {
        RequirePurchases();
        if (input.OrderedOn is not { Year: >= 1000 } day || day > Today || input.ExpectedOn < day)
            throw new InvalidData("Informe a data da compra até hoje e uma previsão igual ou posterior à data da compra.");
        if (input.Items is not { Count: >= 1 and <= MaximumPurchaseLines } items || items.Any(row => row is null
            || row.Quantity is < 1 or > 9999 || row.UnitPrice is < 0 or > 99_999_999.99m || decimal.Round(row.UnitPrice, 2) != row.UnitPrice))
            throw new InvalidData("Informe de 1 a 20 itens, com quantidade de 1 a 9.999 e valor unitário válido com até duas casas decimais.");
        var supplier = CompanyService.Text(input.Supplier, "Fornecedor", 150);
        var reference = CompanyService.Text(input.Reference, "Referência da compra", 100, false);
        var notes = CompanyService.Text(input.Notes, "Observações", 400, false);
        var lines = items.Select(row => new SstPpePurchaseLineInput(CompanyService.Text(row.Equipment, "Equipamento", 120),
            CompanyService.Text(row.Approval, "CA", 20, false), row.Quantity, row.UnitPrice)).ToArray();
        if (lines.Select(row => (row.Equipment!.ToUpperInvariant(), row.Approval!.ToUpperInvariant())).Distinct().Count() != lines.Length)
            throw new InvalidData("Informe cada combinação de equipamento e CA uma vez na compra.");
        await LockAsync(ct);
        SstPpePurchase purchase;
        if (id is Guid key)
        {
            purchase = await FindPurchaseAsync(key, ct);
            CheckPurchaseVersion(purchase, input.Version);
            if (purchase.Status != PurchaseOpen) throw new InvalidData("A compra só pode ser editada antes do primeiro recebimento ou cancelamento.");
            db.SstPpePurchaseItems.RemoveRange(await PurchaseItems(key).ToArrayAsync(ct));
            purchase.Version++;
        }
        else
        {
            if (input.Operation == Guid.Empty) throw new InvalidData("Identifique a operação de cadastro da compra.");
            var fingerprint = Fingerprint(new { supplier, reference, notes, day, input.ExpectedOn, lines });
            var prior = await Local(db.SstPpePurchases).AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
            if (prior is not null)
            {
                if (prior.CreationHash != fingerprint) throw new ConcurrentEdit("Esta operação de cadastro já foi usada para outra compra.");
                return prior.Id;
            }
            purchase = new() { Id = input.Operation, CompanyId = Company, BranchId = Branch, CreationHash = fingerprint,
                Number = await NextAsync(Local(db.SstPpePurchases).Select(row => (int?)row.Number), ct) };
            db.SstPpePurchases.Add(purchase);
        }
        purchase.Supplier = supplier;
        purchase.Reference = reference;
        purchase.OrderedOn = day;
        purchase.ExpectedOn = input.ExpectedOn;
        purchase.Notes = notes;
        db.SstPpePurchaseItems.AddRange(lines.Select(line => new SstPpePurchaseItem { CompanyId = Company, BranchId = Branch,
            PurchaseId = purchase.Id, Equipment = line.Equipment!, Approval = line.Approval!, Quantity = line.Quantity, UnitPrice = line.UnitPrice }));
        await AuditAsync(purchase.Id, id.HasValue ? "sst.epi_compra_editar" : "sst.epi_compra_cadastrar", ct);
        return purchase.Id;
    }

    public async Task<SstPpeReceivingForm> ReceivingFormAsync(Guid id, CancellationToken ct)
    {
        var purchase = await PurchaseAsync(id, ct);
        var equipment = purchase.Items.Where(row => row.Received < row.Quantity).Select(row => row.Equipment).Distinct().ToArray();
        var today = Today;
        var matches = await Local(db.SstPpeLots).AsNoTracking().Where(row => row.Active && (row.Expiry == null || row.Expiry >= today)
            && equipment.Contains(row.Name)).OrderBy(row => row.Batch).ThenBy(row => row.Number).ToArrayAsync(ct);
        var choices = purchase.Items.Where(row => row.Received < row.Quantity).ToDictionary(row => row.Id, item =>
            (IReadOnlyList<SstChoice>)matches.Where(lot => Compatible(item, lot)).Select(lot => new SstChoice(lot.Id,
                $"{RecordCode.Format(lot.Number, LotPrefix)} · Lote {lot.Batch} · {lot.Balance} em estoque")).ToArray());
        return new(purchase, choices);
    }

    public async Task<SstPpePurchaseItem> PurchaseLotSourceAsync(Guid purchase, Guid item, int version, bool saving, CancellationToken ct)
    {
        RequirePurchases();
        if (saving) await LockAsync(ct);
        var row = await Local(db.SstPpePurchases).AsNoTracking().SingleOrDefaultAsync(row => row.Id == purchase, ct) ?? throw new MissingRecord();
        CheckPurchaseVersion(row, version);
        if (!AcceptsReceipt(row.Status)) throw new InvalidData("A compra está encerrada para recebimento.");
        return await PurchaseItems(purchase).AsNoTracking().SingleOrDefaultAsync(line => line.Id == item && line.Received < line.Quantity, ct)
            ?? throw new MissingRecord();
    }

    public async Task<Guid> ReceivePurchaseAsync(Guid id, SstPpePurchaseReceiptInput input, CancellationToken ct)
    {
        RequirePurchases();
        if (input.Operation == Guid.Empty || input.ReceivedOn is not { Year: >= 1000 } day || day > Today)
            throw new InvalidData("Identifique a operação e informe a data de recebimento até hoje.");
        if (input.Items is not { Count: >= 1 and <= 40 } lines || lines.Any(row => row is null || row.Item == Guid.Empty
            || row.Lot == Guid.Empty || row.Quantity is < 1 or > 9999) || lines.Select(row => (row.Item, row.Lot)).Distinct().Count() != lines.Count)
            throw new InvalidData("Informe ao menos um item com lote compatível e quantidade. Cada lote pode ser informado uma vez por item.");
        var reference = CompanyService.Text(input.Reference, "Documento de recebimento", 100);
        var orderedLines = lines.OrderBy(row => row.Item).ThenBy(row => row.Lot).ToArray();
        var fingerprint = Fingerprint(new { id, input.Version, day, reference, orderedLines });
        await LockAsync(ct);
        var receipts = Local(db.SstPpePurchaseReceipts);
        var prior = await receipts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (prior is not null)
        {
            if (prior.PurchaseId != id || prior.InputHash != fingerprint) throw new ConcurrentEdit("Esta operação já foi usada para outro recebimento.");
            return prior.Id;
        }
        var purchase = await FindPurchaseAsync(id, ct);
        CheckPurchaseVersion(purchase, input.Version);
        if (!AcceptsReceipt(purchase.Status)) throw new InvalidData("A compra está encerrada para recebimento.");
        if (day < purchase.OrderedOn) throw new InvalidData("O recebimento deve ocorrer a partir da data da compra.");
        var items = await PurchaseItems(id).ToDictionaryAsync(row => row.Id, ct);
        var lotIds = lines.Select(row => row.Lot).Distinct().ToArray();
        var lots = await Local(db.SstPpeLots).Where(row => lotIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
        foreach (var line in lines)
        {
            if (!items.TryGetValue(line.Item, out var item) || !lots.TryGetValue(line.Lot, out var lot) || !Compatible(item, lot))
                throw new InvalidData("Selecione um lote da filial com equipamento e CA iguais aos do item comprado.");
            EnsureValid(lot, Today);
        }
        foreach (var group in lines.GroupBy(row => row.Item))
        {
            var item = items[group.Key];
            if (group.Sum(row => row.Quantity) > item.Quantity - item.Received)
                throw new InvalidData($"A quantidade recebida supera o saldo da compra para {item.Equipment}.");
        }
        foreach (var group in lines.GroupBy(row => row.Lot))
            if (group.Sum(row => row.Quantity) > MaxBalance - lots[group.Key].Balance)
                throw new InvalidData("O recebimento ultrapassa o saldo máximo de um dos lotes.");

        var receipt = new SstPpePurchaseReceipt { Id = input.Operation, CompanyId = Company, BranchId = Branch, PurchaseId = id,
            Number = await NextAsync(receipts.Where(row => row.PurchaseId == id).Select(row => (int?)row.Number), ct), ReceivedOn = day,
            Reference = reference, InputHash = fingerprint, Author = Author(), AuthorId = access.User.Id, Created = DateTimeOffset.UtcNow };
        db.SstPpePurchaseReceipts.Add(receipt);
        var note = $"Compra {RecordCode.Format(purchase.Number, PurchasePrefix)} · Recebimento {RecordCode.Format(receipt.Number, PurchaseReceiptPrefix)}";
        foreach (var line in orderedLines)
        {
            items[line.Item].Received += line.Quantity;
            var move = Move(lots[line.Lot], null, "Entrada por compra", line.Quantity, note, Guid.NewGuid());
            db.SstPpePurchaseReceiptItems.Add(new() { CompanyId = Company, BranchId = Branch, PurchaseId = id, ReceiptId = receipt.Id,
                ItemId = line.Item, LotId = line.Lot, MovementId = move.Id, Quantity = line.Quantity });
            audit.Log(line.Lot, "sst.epi_compra_lote_entrada");
        }
        purchase.Status = items.Values.All(row => row.Received == row.Quantity) ? PurchaseReceived : PurchasePartial;
        purchase.Version++;
        await AuditAsync(receipt.Id, "sst.epi_compra_receber", ct);
        return receipt.Id;
    }

    public async Task CancelPurchaseAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        RequirePurchases();
        var text = CompanyService.Text(reason, "Motivo do cancelamento", 400);
        await LockAsync(ct);
        var purchase = await FindPurchaseAsync(id, ct);
        if (purchase.CanceledAt.HasValue && purchase.CancellationReason == text) return;
        CheckPurchaseVersion(purchase, version);
        if (!AcceptsReceipt(purchase.Status)) throw new InvalidData("Não há saldo a cancelar nesta compra.");
        purchase.Status = purchase.Status == PurchasePartial ? PurchaseRemainderCanceled : PurchaseCanceled;
        purchase.CanceledAt = DateTimeOffset.UtcNow;
        purchase.CanceledBy = Author();
        purchase.CancellationReason = text;
        purchase.Version++;
        await AuditAsync(id, "sst.epi_compra_cancelar", ct);
    }

    public async Task<SstPpeReceiptView> PurchaseReceiptAsync(Guid purchase, Guid id, CancellationToken ct)
    {
        var source = await PurchaseAsync(purchase, ct);
        var receipt = source.Receipts.SingleOrDefault(row => row.Id == id) ?? throw new MissingRecord();
        var lines = await (from line in Local(db.SstPpePurchaseReceiptItems).AsNoTracking()
                           join item in PurchaseItems(purchase) on line.ItemId equals item.Id
                           join movement in Local(db.SstPpeMovements) on line.MovementId equals movement.Id
                           join lot in Local(db.SstPpeLots) on line.LotId equals lot.Id
                           where line.PurchaseId == purchase && line.ReceiptId == id
                           orderby item.Equipment, lot.Batch
                           select new SstPpeReceiptItemView(lot.Id, item.Equipment, item.Approval, lot.Batch, line.Quantity,
                               movement.BalanceAfter, item.UnitPrice)).ToArrayAsync(ct);
        await AuditAsync(id, "sst.epi_compra_recebimento_consultar", ct);
        return new(source.Header, receipt, lines);
    }

    public async Task<SstPreventionFile> PurchaseReceiptPdfAsync(Guid purchase, Guid id, CancellationToken ct)
    {
        var view = await PurchaseReceiptAsync(purchase, id, ct);
        var code = RecordCode.Format(view.Purchase.Number, PurchasePrefix);
        var receipt = RecordCode.Format(view.Receipt.Number, PurchaseReceiptPrefix);
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        var lines = new List<string> { $"Compra {code} · {view.Purchase.Supplier}", $"Documento: {view.Receipt.Reference}",
            $"Recebido em {view.Receipt.ReceivedOn:dd/MM/yyyy} por {view.Receipt.Author}", "" };
        lines.AddRange(view.Items.Select(row => $"{row.Equipment} · {ApprovalLabel(row.Approval)} · {row.Batch} · {row.Quantity} unidades · {(row.Quantity * row.UnitPrice).ToString("C", culture)}"));
        lines.Add($"Total recebido: {view.Items.Sum(row => row.UnitPrice * row.Quantity).ToString("C", culture)}");
        await AuditAsync(id, "sst.epi_compra_recebimento_exportar", ct);
        return new(PdfReport.Create($"Recebimento de EPIs {receipt}", lines), $"{code}-{receipt}.pdf");
    }

    private async Task<Dictionary<Guid, SstPpeReceiptOrigin>> LotReceiptOriginsAsync(Guid lot, IReadOnlyList<SstPpeMovement> moves, CancellationToken ct)
    {
        var ids = moves.Where(row => row.Kind == "Entrada por compra").Select(row => row.Id).ToArray();
        if (ids.Length == 0) return [];
        return await Local(db.SstPpePurchaseReceiptItems).AsNoTracking().Where(row => row.LotId == lot && ids.Contains(row.MovementId))
            .ToDictionaryAsync(row => row.MovementId, row => new SstPpeReceiptOrigin(row.PurchaseId, row.ReceiptId), ct);
    }

    private IQueryable<SstPpePurchaseItem> PurchaseItems(Guid id) => Local(db.SstPpePurchaseItems).Where(row => row.PurchaseId == id);
    private async Task<SstPpePurchase> FindPurchaseAsync(Guid id, CancellationToken ct) =>
        await Local(db.SstPpePurchases).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private static SstPpePurchaseSummary Summary(SstPpePurchase row, decimal total) =>
        new(row.Id, row.Number, row.Supplier, row.Reference, row.OrderedOn, row.ExpectedOn, row.Status, total);
    private static bool Compatible(SstPpePurchaseItem item, SstPpeLot lot) => string.Equals(item.Equipment, lot.Name, StringComparison.OrdinalIgnoreCase)
        && string.Equals(item.Approval, lot.Approval, StringComparison.OrdinalIgnoreCase);
    private static string Fingerprint<T>(T value) => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    private static void CheckPurchaseVersion(SstPpePurchase purchase, int version)
    {
        if (purchase.Version != version) throw new ConcurrentEdit("A compra mudou. Atualize a página antes de continuar.");
    }
}
