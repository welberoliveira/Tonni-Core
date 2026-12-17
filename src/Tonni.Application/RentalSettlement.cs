using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalSettlementPreview(decimal Original, decimal Extensions, decimal Adjustment, decimal Total, DateOnly DueOn, string? Method,
    IReadOnlyList<RentalIndemnity> Indemnities)
{
    public decimal Damage => Indemnities.Sum(item => item.Damage);
    public decimal Cleaning => Indemnities.Sum(item => item.Cleaning);
}

public sealed partial class WorkService
{
    public async Task<RentalSettlementPreview> PreviewRentalSettlementAsync(Guid id, int version, Dictionary<string, string?> input, CancellationToken ct)
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Finance);
        var view = await GetAsync(id, false, ct);
        if (view.Order.Version != version) throw new ConcurrentEdit();
        if (view.Next is not { Key: "receber" } stage || !view.CanAdvance) throw new AccessDenied();
        var supplied = new Dictionary<string, string?>(input);
        await SupplyRentalQuoteAsync(view.Order, stage.Key, supplied, ct);
        await SupplyRentalBookingAsync(view.Order, stage.Key, supplied, ct);
        return await RentalSettlementAsync(view.Order, ValidateFields(stage, supplied), ct);
    }

    private async Task<RentalSettlementPreview> RentalSettlementAsync(WorkOrder order, Dictionary<string, string> values, CancellationToken ct,
        bool requireConfirmation = false)
    {
        var original = decimal.Parse(values["valor"], CultureInfo.InvariantCulture);
        var extensions = await RentalAmendments.ExtraAsync(db, order, ct) ?? 0m;
        var assessed = await RentalIndemnities.AssessedAsync(db, order, ct);
        if (requireConfirmation && assessed.Length != 0 && values.GetValueOrDefault(RentalIndemnities.Confirmed) != "true")
            throw new InvalidData("Confira a prévia do acerto e confirme as indenizações identificadas nas vistorias.");
        var gross = RentalAmendments.Total(original, extensions + assessed.Sum(item => item.Damage + item.Cleaning));
        var total = ApplyRentalAdjustment(gross, values);
        var day = RentalAvailability.Today;
        var due = values.TryGetValue("vencimento", out var stored)
            ? DateOnly.ParseExact(stored, "yyyy-MM-dd", CultureInfo.InvariantCulture) : day;
        if (due < day)
        {
            var snapshot = await RentalQuotes.ForOrder(db, order).AsNoTracking().Select(row => row.Snapshot).SingleOrDefaultAsync(ct);
            if (snapshot is null || RentalQuotes.ReadSnapshot(snapshot).Opening?.DueOn != due)
                throw new InvalidData("Informe um vencimento igual ou posterior à data do acerto.");
        }
        return new(original, extensions, total - gross, total, due, values.GetValueOrDefault("meio"), assessed);
    }
}

public sealed partial class WorkshopReceivables
{
    internal static async Task<Guid> AddFromRentalAsync(TonniDb db, WorkOrder order, WorkEvent bill, IReadOnlyDictionary<string, string> values,
        CancellationToken ct, bool legacy = false)
    {
        var source = await db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id && row.Stage == "contratos" && !row.Held && row.ResultVersion < bill.ResultVersion)
            .OrderByDescending(row => row.ResultVersion).Select(row => row.Values).FirstOrDefaultAsync(ct);
        var contract = source is null ? null : WorkService.Parse(source).GetValueOrDefault("contrato");
        var reference = string.IsNullOrWhiteSpace(contract) ? order.Number : $"{contract[..Math.Min(125, contract.Length)]} · {order.Number}";
        var terms = new Dictionary<string, string>(values);
        terms.TryAdd("vencimento", DateOnly.FromDateTime(bill.Created.ToOffset(TimeSpan.FromHours(-3)).DateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return await AddFromBillingAsync(db, order, bill, terms, ct, reference, applyRentalCharges: !legacy);
    }
}
