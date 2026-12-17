using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterReceiptPreview(decimal Total, decimal Received, decimal Balance, string Method, DateOnly DueOn);

public sealed partial class WorkService
{
    public async Task<WaterReceiptPreview> PreviewWaterReceiptAsync(Guid id, int version, IReadOnlyDictionary<string, string?> input, CancellationToken ct)
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        access.Require(Permission.Finance);
        var view = await GetAsync(id, false, ct);
        if (view.Order.Version != version) throw new ConcurrentEdit();
        if (view.Next is not { Key: "receber" } stage || !view.CanAdvance) throw new AccessDenied();
        return await PrepareWaterReceiptAsync(view.Order, ValidateFields(stage, input), ct);
    }

    private async Task<WaterReceiptPreview> PrepareWaterReceiptAsync(WorkOrder order, IReadOnlyDictionary<string, string> values, CancellationToken ct)
    {
        if (!await Events(order.Id, includeInternalFinancialInputs: true).AnyAsync(row => row.Stage == "entregas" && !row.Held, ct))
            throw new InvalidData("Confirme a entrega antes de registrar o recebimento.");
        return WorkshopReceivables.WaterTerms(order.Amount, values, WaterPricing.Today);
    }

    private static void CheckWaterReceiptReplay(Dictionary<string, string> saved, WorkAction action)
    {
        if (saved.TryGetValue("__recebimento_solicitado", out var stamp) && stamp != WaterInputsStamp(action.Values ?? []))
            throw new ConcurrentEdit("Identificador de operação já usado para outro recebimento.");
    }
}

public sealed partial class WorkshopReceivables
{
    internal static async Task<Guid> AddWaterSupplyChargeAsync(TonniDb db, WaterSupplyContract contract, DateOnly period, CancellationToken ct)
    {
        var name = await ClientNameAsync(db, contract.CompanyId, contract.BranchId, contract.ClientUnitId, allowInactive: false, ct);
        var code = WaterSupplyContracts.Code(contract);
        var row = new WorkshopReceivable { CompanyId = contract.CompanyId, BranchId = contract.BranchId,
            ClientUnitId = contract.ClientUnitId, ClientName = name, Description = $"Faturamento periódico do contrato {code}",
            Reference = $"{code} · {period:dd/MM/yyyy}", ExpectedMethod = "A prazo", IssuedOn = WaterPricing.Today,
            DueOn = period, Amount = contract.PeriodAmount };
        db.WorkshopReceivables.Add(row);
        db.WorkshopReceivableParts.Add(NewPart(row, 1, new(period, row.Amount)));
        return row.Id;
    }

    internal static WaterReceiptPreview WaterTerms(decimal total, IReadOnlyDictionary<string, string> values, DateOnly issued, bool legacy = false)
    {
        if (!values.TryGetValue("valor", out var value) || !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var received)
            || received < 0 || received > total || received != decimal.Round(received, 2))
            throw new InvalidData("O recebimento deve ser não negativo e não pode ultrapassar o total faturado.");
        var method = CompanyService.Text(values.GetValueOrDefault("meio"), "Meio de pagamento", 40);
        if (legacy)
        {
            method = WaterOrderFields.Payments.Concat(WorkshopPayables.Methods)
                .FirstOrDefault(option => string.Equals(option, method, StringComparison.OrdinalIgnoreCase)) ?? "Outro";
            if (method == "A prazo") received = 0;
        }
        else if (!WaterOrderFields.Payments.Contains(method)) throw new InvalidData("Selecione Pix, Dinheiro, Cartão ou A prazo.");
        if (method == "A prazo" && received != 0) throw new InvalidData("Informe zero no recebimento inicial da venda a prazo.");
        var balance = total - received;
        var date = values.GetValueOrDefault("vencimento");
        var due = issued;
        if (!string.IsNullOrEmpty(date))
        {
            if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out due) || due < issued)
                throw new InvalidData("O saldo deve vencer na data do lançamento ou depois dela.");
        }
        else if (balance > 0 && method == "A prazo" && !legacy) throw new InvalidData("Informe o vencimento da venda a prazo.");
        return new(total, received, balance, method, due);
    }

    internal static async Task<Guid> AddWaterFromOrderAsync(TonniDb db, AllowedUnit unit, WorkOrder order, WorkEvent entry,
        IReadOnlyDictionary<string, string> values, CancellationToken ct, bool legacy = false)
    {
        var issued = ClimateAgenda.LocalDay(entry.Created);
        var terms = WaterTerms(order.Amount, values, issued, legacy);
        if (!legacy && await db.WorkshopReceivables.AnyAsync(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
                && row.OrderId == order.Id, ct)) throw new InvalidData("Este pedido já tem um recebível vinculado.");
        if (terms.Received > 0) await WorkshopCash.RequireOpenDayAsync(db, order.CompanyId, order.BranchId, issued, ct);
        var name = await ClientNameAsync(db, order.CompanyId, order.BranchId, order.ClientUnitId, allowInactive: true, ct);
        var row = new WorkshopReceivable { CompanyId = order.CompanyId, BranchId = order.BranchId, ClientUnitId = order.ClientUnitId,
            OrderId = order.Id, BillingEventId = entry.Id, ClientName = name, Description = order.Title, Reference = order.Number,
            ExpectedMethod = terms.Method, IssuedOn = issued, DueOn = terms.DueOn, Amount = terms.Total,
            Received = terms.Received, ActivityRecorded = terms.Received > 0 };
        db.WorkshopReceivables.Add(row);
        var part = NewPart(row, 1, new(terms.DueOn, terms.Total));
        part.Received = terms.Received;
        db.WorkshopReceivableParts.Add(part);
        if (terms.Received > 0)
        {
            var actor = await db.Accounts.AsNoTracking().Where(account => account.Id == entry.ActorId)
                .Select(account => account.Name).SingleOrDefaultAsync(ct) ?? "Responsável pelo recebimento";
            var footer = legacy ? null : (await WorkshopCommercialSettings.ReadAsync(db, order.CompanyId, order.BranchId, ct)).ReceiptFooter;
            db.WorkshopReceiptPayments.Add(new WorkshopReceiptPayment { Id = entry.Id, CompanyId = order.CompanyId, BranchId = order.BranchId,
                ReceivableId = row.Id, PartNumber = 1, ActorId = entry.ActorId, ReceivedOn = issued, Created = entry.Created,
                Amount = terms.Received, Method = terms.Method, Reference = order.Number, CompanyName = unit.Company,
                BranchName = unit.Branch, ActorName = actor, ReceiptFooter = footer,
                WaterBrandVersion = legacy ? null : await WaterDocumentBrand.CurrentVersionAsync(db, order.CompanyId, ct) });
        }
        return row.Id;
    }
}
