using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopCounterItemInput(string? Material, string? Service, string? Quantity, string? UnitPrice,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CatalogServiceId = null);
public sealed record WorkshopCounterInput(Guid Operation, Guid? Client, string? Reference, string? Method, string? Discount,
    IReadOnlyList<WorkshopCounterItemInput>? Items, int Version = 0);
public sealed record WorkshopCounterItemRow(int Number, Guid? MaterialId, string Material, string Description,
    decimal Quantity, decimal UnitPrice, decimal Total, decimal? Available = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorkshopCatalogSnapshot? Catalog = null);
public sealed record WorkshopCounterPreview(string Client, string Reference, string Method, decimal Subtotal, decimal Discount,
    decimal Total, IReadOnlyList<WorkshopCounterItemRow> Items);
public sealed record WorkshopCounterRow(Guid Id, string Code, string Client, string Reference, string Method, decimal Total, string Status,
    DateOnly Day, int Version, int ItemCount);
public sealed record WorkshopCounterDetail(WorkshopCounterRow Sale, WorkshopCounterPreview Values, Guid? ClientId, DateTimeOffset? Posted,
    string Cashier, DateTimeOffset? Cancelled, string CancelActor, string CancelReason, string? ReceiptFooter = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorkshopSaleLocation? Location = null);
public sealed record WorkshopCounterPage(IReadOnlyList<WorkshopCounterRow> Items, bool More);
public sealed record WorkshopCounterMaterial(string Code, string Name, decimal Balance, decimal? SalePrice = null);

public sealed partial class WorkshopCounter(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Title = "Frente de caixa";
    public const string Draft = "Rascunho";
    public const string Posted = "Confirmada";
    public const string Cancelled = "Cancelada";
    internal const string StockSale = "Saída de balcão";
    internal const string StockReturn = "Retorno de balcão";
    internal const string Prefix = "VB";
    private const decimal MaximumMoney = 999_999_999_999m;
    private const int PageSize = 25;
    public const int MaximumItems = 25;

    internal static void ValidateSalePrice(decimal amount)
    {
        if (amount <= 0 || amount > MaximumMoney || amount != decimal.Round(amount, 2))
            throw new InvalidData("Informe um preço de venda positivo com até duas casas decimais.");
    }
    public static IReadOnlyList<string> Methods { get; } = ["Pix", "Dinheiro", "Cartão de débito", "Cartão de crédito"];
    public static IReadOnlyList<string> States { get; } = [Draft, Posted, Cancelled];
    public bool MayManage => access.Unit.Administrator && access.Unit.Can(Permission.Finance);

    internal static decimal ProductDiscount(decimal discount, decimal subtotal, decimal products) =>
        decimal.Round(discount * products / subtotal, 2, MidpointRounding.AwayFromZero);

    private IQueryable<WorkshopCounterSale> Sales => db.WorkshopCounterSales.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<WorkshopCounterItem> Items => db.WorkshopCounterItems.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<WorkshopMaterial> Materials => db.WorkshopMaterials.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public void Require(bool manage = false)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manage) access.RequireAdmin();
    }

    public async Task<WorkshopCounterPage> ListAsync(string? q, string? status, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(q, "Busca", 150, false);
        var query = ListScope(term, status);
        var result = await query.AsNoTracking().OrderByDescending(row => row.SequenceNumber)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1)
            .Select(row => new { Sale = row, ItemCount = Items.Count(item => item.SaleId == row.Id) }).ToArrayAsync(ct);
        await SaveAuditAsync(Guid.Empty, "oficina.balcao_listar", ct);
        return new(result.Take(PageSize).Select(row => View(row.Sale, row.ItemCount)).ToArray(), result.Length > PageSize);
    }

    private IQueryable<WorkshopCounterSale> ListScope(string term, string? status)
    {
        var query = status switch
        {
            null or "" => Sales,
            Draft => Sales.Where(row => row.Posted == null && row.Cancelled == null),
            Posted => Sales.Where(row => row.Posted != null && row.Cancelled == null),
            Cancelled => Sales.Where(row => row.Cancelled != null),
            _ => throw new InvalidData("Selecione uma situação de venda.")
        };
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, Prefix);
            query = query.Where(row => row.SequenceNumber == number || row.Client.Contains(term) || row.Reference.Contains(term));
        }
        return query.AsNoTracking();
    }

    public async Task<WorkshopCounterDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var sale = await Sales.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var items = await Items.AsNoTracking().Where(row => row.SaleId == id).OrderBy(row => row.Number).ToArrayAsync(ct);
        var location = sale.ClientUnitId is Guid client ? (await SaleLocationsAsync([client], ct)).GetValueOrDefault(client) : null;
        await SaveAuditAsync(id, "oficina.balcao_consultar", ct);
        return new(View(sale, items.Length), new(sale.Client, sale.Reference, sale.Method, sale.Subtotal, sale.Discount, sale.Total,
            items.Select(row => ItemView(row)).ToArray()), sale.ClientUnitId, sale.Posted, sale.Cashier, sale.Cancelled, sale.CancelActor, sale.CancelReason, sale.ReceiptFooter, location);
    }

    public async Task<IReadOnlyList<WorkshopCounterMaterial>> MaterialOptionsAsync(CancellationToken ct)
    {
        Require(true);
        return await SaleMaterials.AsNoTracking().Where(row => row.Balance > 0).OrderBy(row => row.Name).ThenBy(row => row.Code)
            .Select(row => new WorkshopCounterMaterial(row.Code, row.Name, row.Balance, row.SalePrice)).Take(100).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<string>> MethodOptionsAsync(CancellationToken ct)
    {
        Require();
        var choices = await WorkshopAuxiliaries.ActiveNamesAsync(db, access, WorkshopAuxiliaries.SaleMethods, ct);
        return [.. Methods, .. choices];
    }

    private IQueryable<WorkshopMaterial> SaleMaterials => Materials.Where(row => row.Active && row.Category != "Selo");

    public async Task<WorkshopCounterPreview> PreviewAsync(Guid? id, WorkshopCounterInput input, CancellationToken ct)
    {
        Require(true);
        var draft = id.HasValue ? await FindAsync(id.Value, ct) : null;
        if (draft is not null) RequireDraft(draft, input.Version);
        var (client, reference, method, discount, items) = await PrepareAsync(id ?? Guid.Empty, input, draft?.Method, ct);
        var subtotal = Subtotal(items);
        return new(client, reference, method, subtotal, discount, subtotal - discount, items.Select(value => ItemView(value.Item, value.Balance)).ToArray());
    }

    public async Task<Guid> SaveAsync(Guid? id, WorkshopCounterInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (!id.HasValue && input.Operation == Guid.Empty) throw new InvalidData("Identifique o envio da venda.");
        var submission = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
        if (!id.HasValue && await Sales.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct) is { } existing)
        {
            if (existing.Submission != submission) throw new ConcurrentEdit("Este envio já criou uma venda com outros dados.");
            return existing.Id;
        }
        var sale = id.HasValue ? await FindAsync(id.Value, ct) : new WorkshopCounterSale
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, OperationId = input.Operation, Submission = submission,
            Created = DateTimeOffset.UtcNow
        };
        if (id.HasValue) RequireDraft(sale, input.Version);
        var (client, reference, method, discount, items) = await PrepareAsync(sale.Id, input, id.HasValue ? sale.Method : null, ct);
        if (id.HasValue)
        {
            db.WorkshopCounterItems.RemoveRange(await Items.Where(row => row.SaleId == sale.Id).ToArrayAsync(ct));
            await db.SaveChangesAsync(ct);
            sale.Version++;
        }
        else db.WorkshopCounterSales.Add(sale);
        sale.ClientUnitId = input.Client;
        sale.Client = client;
        sale.Reference = reference;
        sale.Method = method;
        sale.Subtotal = Subtotal(items);
        sale.Discount = discount;
        sale.Total = sale.Subtotal - discount;
        db.WorkshopCounterItems.AddRange(items.Select(row => row.Item));
        await SaveAuditAsync(sale.Id, id.HasValue ? "oficina.balcao_editar" : "oficina.balcao_criar", ct);
        return sale.Id;
    }

    public async Task PostAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var sale = await FindAsync(id, ct);
        if (sale.Posted.HasValue && !sale.Cancelled.HasValue && sale.Version - 1 == version) return;
        RequireDraft(sale, version);
        var day = WorkshopPayables.Today;
        await WorkshopCash.RequireOpenDayAsync(db, sale.CompanyId, sale.BranchId, day, ct);
        if (sale.ClientUnitId is Guid client) _ = await WorkshopReceivables.ClientNameAsync(db, sale.CompanyId, sale.BranchId, client, false, ct);
        var items = await Items.Where(row => row.SaleId == id).OrderBy(row => row.Number).ToArrayAsync(ct);
        if (items.Length == 0) throw new InvalidData("Inclua ao menos um item na venda.");
        var movements = await StockPlanAsync(items, refund: false, ct);
        foreach (var (item, stock) in movements)
        {
            var move = WorkshopInventory.RecordMovement(stock, Guid.NewGuid(), access.User.Id, StockSale, -item.Quantity, $"Venda {Code(sale.SequenceNumber)}");
            item.MovementId = move.Id;
            db.WorkshopMaterialMovements.Add(move);
        }
        sale.CashierId = access.User.Id;
        sale.Cashier = access.User.Name;
        sale.SaleDay = day;
        sale.ReceiptFooter = (await WorkshopCommercialSettings.ReadAsync(db, access, ct)).ReceiptFooter;
        sale.Posted = DateTimeOffset.UtcNow;
        sale.Version++;
        await SaveAuditAsync(id, "oficina.balcao_confirmar", ct);
    }

    public async Task CancelAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var why = CompanyService.Text(reason, "Motivo do cancelamento", 300);
        var sale = await FindAsync(id, ct);
        if (sale.Cancelled.HasValue && sale.CancelReason == why && sale.Version - 1 == version) return;
        if (sale.Version != version) throw new ConcurrentEdit();
        if (sale.Cancelled.HasValue) throw new InvalidData("A venda já foi cancelada.");
        if (sale.Posted.HasValue)
        {
            var day = WorkshopPayables.Today;
            await WorkshopCash.RequireOpenDayAsync(db, sale.CompanyId, sale.BranchId, day, ct);
            var posted = await Items.Where(row => row.SaleId == id).ToArrayAsync(ct);
            foreach (var (item, stock) in await StockPlanAsync(posted, refund: true, ct))
            {
                var original = item.MovementId is Guid issue
                    ? await DbScope.WorkshopMaterialMovementAsync(db, sale.CompanyId, sale.BranchId, issue, ct) : null;
                var move = WorkshopInventory.RecordMovement(stock, Guid.NewGuid(), access.User.Id, StockReturn, item.Quantity,
                    $"Estorno de {Code(sale.SequenceNumber)}", new WorkshopStockCost(original?.UnitCost, original?.CostAmount));
                item.ReturnMovementId = move.Id;
                db.WorkshopMaterialMovements.Add(move);
            }
            sale.RefundDay = day;
        }
        sale.CancelReason = why;
        sale.CancelActor = access.User.Name;
        sale.Cancelled = DateTimeOffset.UtcNow;
        sale.Version++;
        await SaveAuditAsync(id, "oficina.balcao_cancelar", ct);
    }

    public async Task<(byte[] Content, string Name)> ReceiptAsync(Guid id, CancellationToken ct)
    {
        var detail = await DetailAsync(id, ct);
        if (!detail.Posted.HasValue) throw new InvalidData("Confirme a venda para emitir o recibo.");
        var row = detail.Sale;
        var values = detail.Values;
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        string Money(decimal value) => value.ToString("C", pt);
        var lines = new List<string> { access.Unit.Company + " · " + access.Unit.Branch, $"Venda {row.Code} · {row.Day:dd/MM/yyyy}",
            $"Cliente: {row.Client}", $"Forma de pagamento: {row.Method}", $"Responsável: {detail.Cashier}" };
        if (row.Reference.Length > 0) lines.Add($"Referência: {row.Reference}");
        lines.AddRange(values.Items.Select(item => $"{item.Number}. {item.Description} · {item.Quantity.ToString("0.###", pt)} × {Money(item.UnitPrice)} = {Money(item.Total)}"));
        lines.AddRange([$"Subtotal: {Money(values.Subtotal)}", $"Desconto: {Money(values.Discount)}", $"Total: {Money(values.Total)}"]);
        if (detail.Cancelled.HasValue) lines.Add($"Venda cancelada · {detail.CancelReason}");
        if (detail.ReceiptFooter is { Length: > 0 } footer) lines.Add(footer);
        await SaveAuditAsync(id, "oficina.balcao_recibo", ct);
        var brand = await WorkshopCompanyAccount.DocumentBrandAsync(db, access.CompanyId, access.Unit.Company, ct);
        return (PdfReport.Create("Recibo de venda de balcão", lines, brand: brand), row.Code + ".pdf");
    }

    private async Task<(string Client, string Reference, string Method, decimal Discount, PreparedItem[] Items)> PrepareAsync(
        Guid sale, WorkshopCounterInput input, string? currentMethod, CancellationToken ct)
    {
        if (input.Items is not { Count: >= 1 and <= MaximumItems } || input.Items.Any(row => row is null))
            throw new InvalidData($"Inclua de 1 a {MaximumItems} itens.");
        var method = CompanyService.Text(input.Method, "Forma de pagamento", 30);
        if (!Methods.Contains(method))
            method = (await WorkshopAuxiliaries.ResolveNameAsync(db, access, WorkshopAuxiliaries.SaleMethods, method, currentMethod, true, ct))!;
        var reference = CompanyService.Text(input.Reference, "Referência", 120, false);
        var client = input.Client is Guid id
            ? await WorkshopReceivables.ClientNameAsync(db, access.CompanyId, access.BranchId, id, false, ct) : "Consumidor final";
        var discount = string.IsNullOrWhiteSpace(input.Discount) ? 0 : WaterPricing.Money(input.Discount, "Desconto");
        var codes = input.Items.Select(row => string.IsNullOrWhiteSpace(row.Material) ? "" : WorkshopInventory.Code(row.Material)).ToArray();
        var selected = codes.Where(code => code.Length > 0).ToArray();
        if (selected.Distinct().Count() != selected.Length) throw new InvalidData("Some a quantidade do mesmo código em um único item.");
        var stock = await SaleMaterials.AsNoTracking().Where(row => selected.Contains(row.Code)).ToDictionaryAsync(row => row.Code, ct);
        var services = input.Items.Select(row => row.CatalogServiceId).OfType<Guid>().ToArray();
        if (services.Distinct().Count() != services.Length) throw new InvalidData("Some a quantidade do mesmo serviço do catálogo em um único item.");
        var catalog = await WorkshopServiceCatalog.SelectedAsync(db, access.CompanyId, access.BranchId, input.Items.Select(row => row.CatalogServiceId), ct);
        var previous = sale == Guid.Empty || services.Length + selected.Length == 0 ? []
            : await Items.AsNoTracking().Where(row => row.SaleId == sale && (row.CatalogServiceId.HasValue && services.Contains(row.CatalogServiceId.Value)
                || row.MaterialId.HasValue && selected.Contains(row.MaterialCode))).ToArrayAsync(ct);
        var priorServices = previous.Where(row => row.CatalogServiceId.HasValue).ToDictionary(row => row.CatalogServiceId!.Value);
        var priorMaterials = previous.Where(row => row.MaterialId.HasValue).ToDictionary(row => row.MaterialId!.Value);
        var items = new List<PreparedItem>(input.Items.Count);
        for (var i = 0; i < input.Items.Count; i++)
        {
            var number = i + 1;
            var source = input.Items[i];
            var service = CompanyService.Text(source.Service, $"Descrição do item {number}", 150, false);
            var code = codes[i];
            if (code.Length > 0 && (service.Length > 0 || source.CatalogServiceId.HasValue))
                throw new InvalidData($"Item {number}. Informe um produto ou um serviço.");
            WorkshopCatalogSnapshot? snapshot = null;
            decimal? defaultPrice = null;
            if (source.CatalogServiceId is Guid serviceId)
            {
                if (priorServices.TryGetValue(serviceId, out var printed))
                {
                    snapshot = new(serviceId, printed.CatalogName!, printed.CatalogTaxCode, printed.CatalogIssRate);
                    defaultPrice = printed.UnitPrice;
                }
                else
                {
                    if (!catalog.TryGetValue(serviceId, out var registered))
                        throw new InvalidData($"Item {number}. Escolha um serviço ativo da filial.");
                    snapshot = new(serviceId, registered.Name, registered.TaxCode, registered.IssRate);
                    defaultPrice = registered.DefaultPrice;
                }
                if (service.Length == 0) service = snapshot.Name;
            }
            var material = code.Length == 0 ? null : stock.GetValueOrDefault(code)
                ?? throw new InvalidData($"Item {number}. Escolha um produto ativo da filial disponível para venda.");
            if (material is null && service.Length == 0) throw new InvalidData($"Item {number}. Informe um produto ou serviço.");
            if (!decimal.TryParse(source.Quantity?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var quantity))
                throw new InvalidData($"Item {number}. Informe uma quantidade com até três casas decimais.");
            WorkshopInventory.ValidQuantity(quantity, 0.001m, $"Quantidade no item {number}");
            if (material is not null)
            {
                if (quantity > material.Balance) throw new InvalidData($"Item {number}. Confira o saldo de {material.Code}.");
                defaultPrice = priorMaterials.TryGetValue(material.Id, out var prior) ? prior.UnitPrice : material.SalePrice;
            }
            var unitPrice = string.IsNullOrWhiteSpace(source.UnitPrice) && defaultPrice.HasValue ? defaultPrice.Value
                : WaterPricing.Money(source.UnitPrice, $"Valor unitário do item {number}");
            var total = decimal.Round(quantity * unitPrice, 2, MidpointRounding.AwayFromZero);
            if (total is <= 0 or > MaximumMoney) throw new InvalidData($"Item {number}. Informe um valor total positivo dentro do limite.");
            items.Add(new(new WorkshopCounterItem
            {
                CompanyId = access.CompanyId, BranchId = access.BranchId, SaleId = sale, Number = number,
                MaterialId = material?.Id, MaterialCode = code, Description = material?.Name ?? service,
                CatalogServiceId = snapshot?.Id, CatalogName = snapshot?.Name, CatalogTaxCode = snapshot?.TaxCode, CatalogIssRate = snapshot?.IssRate,
                Quantity = quantity, UnitPrice = unitPrice, Total = total
            }, material?.Balance));
        }
        var subtotal = Subtotal(items);
        if (subtotal > MaximumMoney || discount >= subtotal)
            throw new InvalidData("Confira o valor da venda e use um desconto menor que o subtotal.");
        return (client, reference, method, discount, items.ToArray());
    }

    private async Task<(WorkshopCounterItem Item, WorkshopMaterial Material)[]> StockPlanAsync(WorkshopCounterItem[] items, bool refund, CancellationToken ct)
    {
        var productItems = items.Where(row => row.MaterialId.HasValue).ToArray();
        var ids = productItems.Select(row => row.MaterialId!.Value).ToArray();
        var stock = await Materials.Where(row => ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
        return productItems.Select(item =>
        {
            if (!stock.TryGetValue(item.MaterialId!.Value, out var material) || !material.Active)
                throw new InvalidData($"Reative o lote {item.MaterialCode} na filial para movimentar o estoque.");
            if (refund ? !item.MovementId.HasValue || material.Balance + item.Quantity > WorkshopInventory.MaxBalance : material.Balance < item.Quantity)
                throw new InvalidData($"Confira o saldo e o movimento de estoque do produto {item.MaterialCode}.");
            return (item, material);
        }).ToArray();
    }

    private sealed record PreparedItem(WorkshopCounterItem Item, decimal? Balance);
    private static decimal Subtotal(IEnumerable<PreparedItem> items) => items.Sum(row => row.Item.Total);

    private async Task<WorkshopCounterSale> FindAsync(Guid id, CancellationToken ct) =>
        await Sales.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task SaveAuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }

    private static void RequireDraft(WorkshopCounterSale row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Posted.HasValue || row.Cancelled.HasValue) throw new InvalidData("A edição está disponível para vendas em rascunho.");
    }

    internal static string Code(ushort number) => RecordCode.Format(number, Prefix);
    internal static ushort? SearchCode(string code) => RecordCode.Parse(code, Prefix);
    private static WorkshopCounterRow View(WorkshopCounterSale row, int itemCount) => new(row.Id, Code(row.SequenceNumber), row.Client, row.Reference, row.Method,
        row.Total, row.Cancelled.HasValue ? Cancelled : row.Posted.HasValue ? Posted : Draft, row.SaleDay ?? ClimateAgenda.LocalDay(row.Created), row.Version, itemCount);
    private static WorkshopCounterItemRow ItemView(WorkshopCounterItem row, decimal? balance = null) =>
        new(row.Number, row.MaterialId, row.MaterialCode, row.Description, row.Quantity, row.UnitPrice, row.Total, balance,
            row.CatalogServiceId is Guid service ? new(service, row.CatalogName!, row.CatalogTaxCode, row.CatalogIssRate) : null);
}
