using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalPurchaseItemInput(string? Description, int Quantity, decimal UnitPrice, bool AddToAcervo);
public sealed record RentalPurchaseInput(Guid Operation, int Version, Guid SupplierId, DateOnly OrderedOn, DateOnly DueOn,
    string? Reference, IReadOnlyList<RentalPurchaseItemInput>? Items);
public sealed record RentalPurchaseReceiptInput(Guid Operation, int Version, DateOnly ReceivedOn, int Quantity, string? Reference, string[]? Codes);
public sealed record RentalPurchaseSummary(Guid Id, string Number, Guid SupplierId, string Supplier, DateOnly OrderedOn, DateOnly DueOn,
    string Status, decimal Total, decimal ReceivedTotal, DateOnly? LastReceivedOn, string Reference, string? Reason, int Version);
public sealed record RentalPurchaseCounts(int Total, int Drafts, int Open, int Received);
public sealed record RentalPurchaseDirectory(IReadOnlyList<RentalPurchaseSummary> Items, RentalPurchaseCounts Counts, bool More);
public sealed record RentalPurchaseItem(Guid Id, int Number, string Description, int Quantity, int Received, decimal UnitPrice, bool AddToAcervo)
{
    public int Pending => Quantity - Received;
}
public sealed record RentalPurchaseDraft(string Supplier, decimal Total, IReadOnlyList<RentalPurchaseItemInput> Items);
public sealed record RentalPurchaseEquipment(Guid Id, string Code);
public sealed record RentalReceiptDetails(Guid Id, string Number, string Item, DateOnly ReceivedOn, int Quantity,
    string Reference, string Author, DateTimeOffset Created, IReadOnlyList<RentalPurchaseEquipment> Assets);
public sealed record RentalPurchaseDetails(RentalPurchaseSummary Purchase, IReadOnlyList<RentalPurchaseItem> Items,
    IReadOnlyList<RentalReceiptDetails> Receipts, Guid? Payable);
public sealed record RentalPurchaseReceiptPreview(string Item, int Current, int Receiving, int Remaining, decimal Value, string[] Codes);
public sealed record RentalPurchaseOrigin(Guid Purchase, string Number, Guid Receipt, DateOnly ReceivedOn);

public sealed class RentalPurchasing(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Title = "Compras e fornecedores";
    public const string Prefix = "CP";
    public const string ReceiptPrefix = "RC";
    public const string Draft = "Rascunho";
    public const string Pending = "Aguardando recebimento";
    public const string Partial = "Recebida parcialmente";
    public const string Received = "Recebida";
    public const string ClosedPartial = "Encerrada parcialmente";
    public const string Cancelled = "Cancelada";
    public const string OpenStatus = "Em aberto";
    public const string ReceivedStatus = "Recebidas";
    public const int MaximumItems = 24;
    public static IReadOnlyList<string> States { get; } = [Draft, Pending, Partial, Received, ClosedPartial, Cancelled];
    public bool MayRead => product.Slug == "locacao" && CanRead(access.Unit);
    public bool MayManage => MayRead && access.Unit.Administrator;

    internal static bool CanRead(AllowedUnit unit) => unit.Can(Permission.Operations) && unit.Can(Permission.Finance);
    internal static IQueryable<RentalPurchase> Open(IQueryable<RentalPurchase> rows) => rows.Where(row => row.Status == Pending || row.Status == Partial);
    public static bool MayReceive(string state) => state is Pending or Partial;
    public static bool MayBill(string state, decimal received) => state is (Received or ClosedPartial) && received > 0;
    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public void Require(bool manage = false)
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.Require(Permission.Finance);
        if (manage) access.RequireAdmin();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require(manage: true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private IQueryable<RentalPurchaseLine> Lines(Guid purchase) => Local(db.RentalPurchaseLines).Where(row => row.PurchaseId == purchase);
    private Task<RentalPurchase> FindAsync(Guid id, CancellationToken ct, bool tracked = false) =>
        FindAsync(Local(db.RentalPurchases), id, tracked, ct);

    private static async Task<RentalPurchase> FindAsync(IQueryable<RentalPurchase> rows, Guid id, bool tracked, CancellationToken ct) =>
        await (tracked ? rows : rows.AsNoTracking()).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    public async Task<IReadOnlyList<RentalPurchaseSummary>> ListAsync(string? search, string? status, Guid? supplier, DateOnly? from, DateOnly? to,
        int page, int size, CancellationToken ct, bool withNext = false)
    {
        Require();
        var rows = ByStatus(Matching(search, supplier, from, to), status);
        var limit = Math.Clamp(size, 1, 100);
        var batch = await ReadPageAsync(rows, page, limit, withNext, ct);
        await SaveChangeAsync(Guid.Empty, "locacao.compras_consultar", ct);
        return batch.Select(Summary).ToArray();
    }

    public async Task<RentalPurchaseDirectory> DirectoryAsync(string? search, string? status, Guid? supplier, DateOnly? from, DateOnly? to,
        int page, int size, CancellationToken ct)
    {
        Require();
        var matching = Matching(search, supplier, from, to);
        var rows = ByStatus(matching, status);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct, shared: true)) throw new MissingRecord();
        var counts = await matching.GroupBy(row => row.Status).Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Status, row => row.Count, ct);
        var totals = new RentalPurchaseCounts(counts.Values.Sum(), counts.GetValueOrDefault(Draft),
            counts.GetValueOrDefault(Pending) + counts.GetValueOrDefault(Partial), counts.GetValueOrDefault(Received) + counts.GetValueOrDefault(ClosedPartial));
        var limit = Math.Clamp(size, 1, 100);
        var batch = await ReadPageAsync(rows, page, limit, withNext: true, ct);
        await SaveChangeAsync(Guid.Empty, "locacao.compras_consultar", ct);
        return new(batch.Take(limit).Select(Summary).ToArray(), totals, batch.Length > limit);
    }

    private IQueryable<RentalPurchase> Matching(string? search, Guid? supplier, DateOnly? from, DateOnly? to)
    {
        if (from > to) throw new InvalidData("Confira a situação e o período.");
        var rows = Local(db.RentalPurchases).AsNoTracking();
        var query = CompanyService.Text(search, "Busca", 150, false);
        if (query.Length > 0)
        {
            var number = RecordCode.Parse(query, Prefix).GetValueOrDefault();
            rows = rows.Where(row => row.SequenceNumber == number || row.Supplier.Contains(query) || row.Reference.Contains(query)
                || Local(db.RentalPurchaseLines).Any(item => item.PurchaseId == row.Id && item.Description.Contains(query)));
        }
        if (supplier.HasValue) rows = rows.Where(row => row.SupplierId == supplier);
        if (from.HasValue) rows = rows.Where(row => row.OrderedOn >= from);
        if (to.HasValue) rows = rows.Where(row => row.OrderedOn <= to);
        return rows;
    }

    private static IQueryable<RentalPurchase> ByStatus(IQueryable<RentalPurchase> rows, string? status) => status switch
    {
        OpenStatus => Open(rows),
        ReceivedStatus => rows.Where(row => row.Status == Received || row.Status == ClosedPartial),
        _ when string.IsNullOrWhiteSpace(status) => rows,
        _ when States.Contains(status) => rows.Where(row => row.Status == status),
        _ => throw new InvalidData("Confira a situação e o período.")
    };

    private static Task<RentalPurchase[]> ReadPageAsync(IQueryable<RentalPurchase> rows, int page, int limit, bool withNext, CancellationToken ct) =>
        rows.OrderByDescending(row => row.OrderedOn).ThenByDescending(row => row.SequenceNumber)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * limit).Take(limit + (withNext ? 1 : 0)).ToArrayAsync(ct);

    public async Task<RentalPurchaseDetails> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var purchase = await FindAsync(id, ct);
        var items = await Lines(id).AsNoTracking().OrderBy(row => row.Number).Select(row => new RentalPurchaseItem(row.Id, row.Number,
            row.Description, row.Quantity, row.Received, row.UnitPrice, row.AddToAcervo)).ToArrayAsync(ct);
        var titles = items.ToDictionary(row => row.Id, row => row.Description);
        var receipts = await Local(db.RentalPurchaseReceipts).AsNoTracking().Where(row => row.PurchaseId == id)
            .OrderByDescending(row => row.Created).ThenByDescending(row => row.SequenceNumber).ToArrayAsync(ct);
        var ids = receipts.Select(row => row.Id).ToArray();
        var assets = await Local(db.RentalPurchasedAssets).AsNoTracking().Where(row => ids.Contains(row.ReceiptId))
            .OrderBy(row => row.Code).ToArrayAsync(ct);
        var byReceipt = assets.ToLookup(row => row.ReceiptId);
        var payable = await Local(db.WorkshopPayables).AsNoTracking().Where(row => row.PurchaseId == id).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
        await SaveChangeAsync(id, "locacao.compra_consultar", ct);
        return new(Summary(purchase), items, receipts.Select(row => new RentalReceiptDetails(row.Id, RecordCode.Format(row.SequenceNumber, ReceiptPrefix),
            titles[row.LineId], row.ReceivedOn, row.Quantity, row.Reference, row.Author, row.Created,
            byReceipt[row.Id].Select(asset => new RentalPurchaseEquipment(asset.Id, asset.Code)).ToArray())).ToArray(), payable);
    }

    public async Task<RentalPurchaseOrigin?> SourceForAssetAsync(Guid asset, CancellationToken ct)
    {
        if (!MayRead) return null;
        var link = await (from origin in Local(db.RentalPurchasedAssets).AsNoTracking()
            join receipt in Local(db.RentalPurchaseReceipts).AsNoTracking() on origin.ReceiptId equals receipt.Id
            join purchase in Local(db.RentalPurchases).AsNoTracking() on receipt.PurchaseId equals purchase.Id
            where origin.Id == asset
            select new { purchase.Id, purchase.SequenceNumber, Receipt = receipt.Id, receipt.ReceivedOn }).SingleOrDefaultAsync(ct);
        if (link is null) return null;
        await SaveChangeAsync(link.Id, "locacao.compra_consultar_origem", ct);
        return new(link.Id, RecordCode.Format(link.SequenceNumber, Prefix), link.Receipt, link.ReceivedOn);
    }

    public async Task<RentalPurchaseDraft> PreviewDraftAsync(Guid? id, RentalPurchaseInput input, CancellationToken ct)
    {
        Require(manage: true);
        if (id.HasValue) CheckDraft(await FindAsync(id.Value, ct), input.Version);
        var values = Validate(input);
        var supplier = await SupplierAsync(input.SupplierId, ct);
        return new(supplier.Name, values.Items.Sum(line => line.Quantity * line.UnitPrice), values.Items);
    }

    public async Task<Guid> SaveAsync(Guid? id, RentalPurchaseInput input, CancellationToken ct)
    {
        var (reference, items) = Validate(input);
        await LockAsync(ct);
        var submission = Hash(new { input.SupplierId, input.OrderedOn, input.DueOn, reference, items });
        if (id is null && await Local(db.RentalPurchases).AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct) is { } existing)
        {
            if (existing.AuthorId != access.User.Id || existing.Submission != submission)
                throw new ConcurrentEdit("Identificador já usado em outra compra.");
            return existing.Id;
        }
        var supplier = await SupplierAsync(input.SupplierId, ct);
        var purchase = id.HasValue ? await FindAsync(id.Value, ct, tracked: true) :
            new RentalPurchase { Id = input.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId, Status = Draft,
                AuthorId = access.User.Id, Submission = submission };
        if (id.HasValue) { CheckDraft(purchase, input.Version); purchase.Version++; }
        else db.RentalPurchases.Add(purchase);
        purchase.SupplierId = supplier.Id;
        purchase.Supplier = supplier.Name;
        purchase.OrderedOn = input.OrderedOn;
        purchase.DueOn = input.DueOn;
        purchase.Reference = reference;
        purchase.Total = items.Sum(row => row.Quantity * row.UnitPrice);
        var before = id.HasValue ? await Lines(id.Value).ToDictionaryAsync(row => row.Number, ct) : [];
        for (var i = 0; i < items.Length; i++)
        {
            if (!before.Remove(i + 1, out var line))
            {
                line = new() { CompanyId = purchase.CompanyId, BranchId = purchase.BranchId, PurchaseId = purchase.Id, Number = i + 1 };
                db.RentalPurchaseLines.Add(line);
            }
            line.Description = items[i].Description!;
            line.Quantity = items[i].Quantity;
            line.UnitPrice = items[i].UnitPrice;
            line.AddToAcervo = items[i].AddToAcervo;
        }
        db.RentalPurchaseLines.RemoveRange(before.Values);
        await SaveChangeAsync(purchase.Id, id.HasValue ? "locacao.compra_editar" : "locacao.compra_criar", ct);
        return purchase.Id;
    }

    public async Task ConfirmAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var purchase = await FindAsync(id, ct, tracked: true);
        CheckDraft(purchase, version);
        _ = await SupplierAsync(purchase.SupplierId, ct);
        purchase.Status = Pending;
        purchase.Version++;
        await SaveChangeAsync(id, "locacao.compra_confirmar", ct);
    }

    public async Task StopAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        var note = CompanyService.Text(reason, "Motivo", 350);
        await LockAsync(ct);
        var purchase = await FindAsync(id, ct, tracked: true);
        CheckVersion(purchase, version);
        if (purchase.Status is not (Draft or Pending or Partial)) throw new InvalidData("A compra já foi encerrada.");
        purchase.Status = purchase.Status == Partial ? ClosedPartial : Cancelled;
        purchase.Reason = note;
        purchase.Version++;
        await SaveChangeAsync(id, "locacao.compra_encerrar", ct);
    }

    public async Task<RentalPurchaseReceiptPreview> PreviewReceiptAsync(Guid id, Guid lineId, RentalPurchaseReceiptInput input, CancellationToken ct)
    {
        Require(manage: true);
        var purchase = await FindAsync(id, ct);
        var line = await Lines(id).AsNoTracking().SingleOrDefaultAsync(row => row.Id == lineId, ct) ?? throw new MissingRecord();
        return await CheckReceiptAsync(purchase, line, input, Codes(input), ct);
    }

    public async Task<PayableOperation> ReceiveAsync(Guid id, Guid lineId, RentalPurchaseReceiptInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var purchase = await FindAsync(id, ct, tracked: true);
        var codes = Codes(input);
        var reference = CompanyService.Text(input.Reference, "Referência", 150, false);
        var submission = Hash(new { lineId, input.ReceivedOn, input.Quantity, codes, reference });
        if (await Local(db.RentalPurchaseReceipts).AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct) is { } replay)
        {
            if (replay.PurchaseId != id || replay.AuthorId != access.User.Id || replay.Submission != submission)
                throw new ConcurrentEdit("Identificador já usado em outro recebimento.");
            return new(replay.Id, true);
        }
        var lines = await Lines(id).ToListAsync(ct);
        var line = lines.SingleOrDefault(row => row.Id == lineId) ?? throw new MissingRecord();
        var preview = await CheckReceiptAsync(purchase, line, input, codes, ct);
        var receipt = new RentalPurchaseReceipt { Id = input.Operation, CompanyId = purchase.CompanyId, BranchId = purchase.BranchId,
            PurchaseId = purchase.Id, LineId = line.Id, AuthorId = access.User.Id, Author = access.User.Name, ReceivedOn = input.ReceivedOn,
            Created = DateTimeOffset.UtcNow, Reference = reference, Quantity = input.Quantity, Submission = submission };
        db.RentalPurchaseReceipts.Add(receipt);
        foreach (var code in codes)
        {
            var asset = new CatalogItem { CompanyId = purchase.CompanyId, BranchId = purchase.BranchId, Code = code,
                Name = line.Description, Detail = "Aquisição · " + RecordCode.Format(purchase.SequenceNumber, Prefix) };
            db.Catalog.Add(asset);
            db.RentalPurchasedAssets.Add(new() { Id = asset.Id, CompanyId = asset.CompanyId, BranchId = asset.BranchId, ReceiptId = receipt.Id, Code = code });
            audit.Log(asset.Id, "cadastro.criar");
        }
        line.Received += input.Quantity;
        purchase.ReceivedTotal += preview.Value;
        if (purchase.LastReceivedOn is null || purchase.LastReceivedOn < input.ReceivedOn) purchase.LastReceivedOn = input.ReceivedOn;
        purchase.Status = lines.All(row => row.Received == row.Quantity) ? Received : Partial;
        purchase.Version++;
        await SaveChangeAsync(id, "locacao.compra_receber", ct);
        return new(receipt.Id, false);
    }

    private async Task<RentalPurchaseReceiptPreview> CheckReceiptAsync(RentalPurchase purchase, RentalPurchaseLine line,
        RentalPurchaseReceiptInput input, string[] codes, CancellationToken ct)
    {
        CheckVersion(purchase, input.Version);
        if (input.Operation == Guid.Empty || !MayReceive(purchase.Status)) throw new InvalidData("Confirme a compra para registrar um recebimento.");
        if (input.ReceivedOn < purchase.OrderedOn || input.ReceivedOn > WorkshopPayables.Today)
            throw new InvalidData("Informe uma data entre o pedido e hoje.");
        var pending = line.Quantity - line.Received;
        if (input.Quantity <= 0 || input.Quantity > pending) throw new InvalidData("A quantidade deve estar entre uma unidade e o saldo do item.");
        if (line.AddToAcervo ? codes.Length != input.Quantity : codes.Length != 0)
            throw new InvalidData(line.AddToAcervo ? "Informe um código de equipamento por unidade recebida."
                : "Este item não entra no acervo. Retire os códigos de equipamento.");
        _ = CompanyService.Text(input.Reference, "Referência", 150, false);
        if (codes.Length > 0 && await Local(db.Catalog).AsNoTracking().AnyAsync(row => codes.Contains(row.Code), ct))
            throw new InvalidData("Um dos códigos já existe no acervo desta filial, inclusive entre os arquivados.");
        return new(line.Description, line.Received, input.Quantity, pending - input.Quantity, line.UnitPrice * input.Quantity, codes);
    }

    private static (string Reference, RentalPurchaseItemInput[] Items) Validate(RentalPurchaseInput input)
    {
        if (input.Operation == Guid.Empty || input.OrderedOn.Year < 1000 || input.OrderedOn > WorkshopPayables.Today || input.DueOn < input.OrderedOn)
            throw new InvalidData("Informe a operação, a data do pedido até hoje e o vencimento previsto.");
        if (input.Items is not { Count: >= 1 and <= MaximumItems } || input.Items.Any(row => row is null))
            throw new InvalidData($"Informe de 1 a {MaximumItems} itens.");
        var items = input.Items.Select(row =>
        {
            if (row.Quantity is < 1 or > 500 || row.UnitPrice is < 0 or > 999_999_999m || row.UnitPrice != decimal.Round(row.UnitPrice, 2))
                throw new InvalidData("Informe de 1 a 500 unidades e preço com até duas casas decimais em cada item.");
            return row with { Description = CompanyService.Text(row.Description, "Item", 150) };
        }).ToArray();
        if (items.Sum(row => row.Quantity * row.UnitPrice) > 999_999_999m) throw new InvalidData("O total da compra excede o limite.");
        return (CompanyService.Text(input.Reference, "Referência", 150, false), items);
    }

    private static string[] Codes(RentalPurchaseReceiptInput input)
    {
        if (input.Codes is { Length: > 500 }) throw new InvalidData("Informe até 500 códigos por recebimento.");
        var codes = (input.Codes ?? []).Select(code => CompanyService.Text(code, "Código do equipamento", 150).ToUpperInvariant())
            .Order(StringComparer.Ordinal).ToArray();
        if (codes.Contains("") || codes.Any(code => code.Contains(',')) || codes.Distinct(StringComparer.InvariantCultureIgnoreCase).Count() != codes.Length)
            throw new InvalidData("Use códigos individuais e diferentes para os equipamentos.");
        return codes;
    }

    private async Task<WorkshopSupplier> SupplierAsync(Guid supplier, CancellationToken ct) =>
        await Local(db.WorkshopSuppliers).AsNoTracking().SingleOrDefaultAsync(row => row.Id == supplier && row.Active, ct)
        ?? throw new InvalidData("Selecione um fornecedor ativo desta filial.");

    private static RentalPurchaseSummary Summary(RentalPurchase row) => new(row.Id, RecordCode.Format(row.SequenceNumber, Prefix),
        row.SupplierId, row.Supplier, row.OrderedOn, row.DueOn, row.Status, row.Total, row.ReceivedTotal, row.LastReceivedOn,
        row.Reference, row.Reason, row.Version);

    private static void CheckVersion(RentalPurchase row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
    }

    private static void CheckDraft(RentalPurchase row, int version)
    {
        CheckVersion(row, version);
        if (row.Status != Draft) throw new InvalidData("Edite os itens enquanto a compra estiver em rascunho.");
    }

    private static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private async Task SaveChangeAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ConcurrentEdit(); }
        catch (DbUpdateException error) when (error.InnerException is MySqlException { Number: 1062 or 1205 or 1213 })
        { throw new ConcurrentEdit("Os dados mudaram. Confira os códigos e tente novamente."); }
    }
}
