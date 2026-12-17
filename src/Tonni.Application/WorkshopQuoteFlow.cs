using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class WorkService
{
    private const string QuoteStamp = "__orcamento_oficina";

    internal async Task<IReadOnlyList<WorkSummary>> WorkshopQuoteChoicesAsync(string? search, CancellationToken ct)
    {
        var pending = await PendingStageOrdersAsync(product.StageOf(WorkshopQuotes.Stage)!, ct);
        var events = db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        var confirmed = events.Where(row => row.Stage == "inspecoes" && !row.Held);
        var intake = db.ExtinguisherReceipts.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        var items = db.ExtinguisherReceiptItems.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        var inspections = db.ExtinguisherInspections.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        var quotes = db.WorkshopQuotes.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        var choices =
            from order in pending
            where confirmed.Any(entry => entry.OrderId == order.Id)
            where !intake.Any(row => row.OrderId == order.Id)
                || intake.Any(row => row.OrderId == order.Id && row.BatchedOn != null)
                    && items.Any(row => row.OrderId == order.Id)
                    && !items.Any(item => item.OrderId == order.Id && !inspections.Any(inspection => inspection.OrderId == order.Id
                        && inspection.AssetId == item.AssetId && events.Any(entry => entry.Id == inspection.EventId)))
            let status = quotes.Where(row => row.OrderId == order.Id).OrderByDescending(row => row.Revision).Select(row => row.Status).FirstOrDefault()
            where status == null || status == WorkshopQuotes.Rejected
            select order;
        return await ListAsync(choices, search, 0, 60, ct, false);
    }

    private IQueryable<WorkshopQuote> WorkshopOrderQuotes(WorkOrder order) => db.WorkshopQuotes.Where(row =>
        row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id);

    private async Task<WorkshopQuote?> AcceptedWorkshopQuoteAsync(WorkOrder order, string stage, CancellationToken ct)
    {
        var quote = await WorkshopOrderQuotes(order).AsNoTracking().OrderByDescending(row => row.Revision).FirstOrDefaultAsync(ct);
        if (quote is null && !order.RequiresWorkshopQuote) return null;
        if (quote?.Status != WorkshopQuotes.Approved) throw new InvalidData("Registre a aprovação do orçamento desta ordem para avançar.");
        if (stage == "cobranca" && !quote.AppliedEventId.HasValue)
            throw new InvalidData("Registre a etapa com o orçamento aprovado antes da cobrança.");
        return quote;
    }

    private async Task<Guid?> SupplyWorkshopQuoteAsync(WorkOrder order, string stage, Dictionary<string, string?> values, CancellationToken ct)
    {
        if (product.Slug != "extintores" || stage is not (WorkshopQuotes.Stage or "cobranca")) return null;
        var quote = await AcceptedWorkshopQuoteAsync(order, stage, ct);
        if (quote is null) return null;
        if (!string.IsNullOrWhiteSpace(values.GetValueOrDefault("valor")) && WaterPricing.Money(values["valor"], "Valor aprovado") != quote.Total)
            throw new InvalidData("O valor vem do orçamento aprovado desta ordem.");
        values["valor"] = quote.Total.ToString("0.00", CultureInfo.InvariantCulture);
        if (stage == WorkshopQuotes.Stage)
        {
            if (values.GetValueOrDefault("aceito") is { Length: > 0 } choice && choice is not ("true" or "on"))
                throw new InvalidData("O aceite vem da resposta registrada no orçamento.");
            values["aceito"] = "true";
        }
        return quote.Id;
    }

    private async Task VerifyWorkshopQuoteTransitionAsync(WorkOrder order, Stage[] layout, string stage, int target,
        Dictionary<string, string> values, CancellationToken ct)
    {
        var quoteIndex = Array.FindIndex(layout, item => item.Key == WorkshopQuotes.Stage);
        if (quoteIndex >= 0 && order.Step < quoteIndex && target > quoteIndex &&
            (order.RequiresWorkshopQuote || await WorkshopOrderQuotes(order).AnyAsync(ct)))
            throw new InvalidData("Passe pela etapa de orçamento e registre o aceite antes de liberar o serviço.");
        if (stage is not (WorkshopQuotes.Stage or "cobranca")) return;
        var quote = await AcceptedWorkshopQuoteAsync(order, stage, ct);
        if (quote is null) return;
        if (values.GetValueOrDefault(QuoteStamp) != quote.Id.ToString("D")
            || WaterPricing.Money(values.GetValueOrDefault("valor"), "Valor aprovado") != quote.Total)
            throw new ConcurrentEdit("O orçamento vinculado mudou. Confira a etapa antes de registrar.");
        if (stage == WorkshopQuotes.Stage)
        {
            var inspections = await IncludeWorkshopInspectionsAsync(order, await WorkshopItemListAsync(order, ct), ct);
            var bindings = await db.WorkshopQuoteLines.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
                && row.QuoteId == quote.Id && row.AssetId.HasValue).ToDictionaryAsync(row => row.AssetId!.Value, ct);
            if (inspections.Count != bindings.Count || inspections.Any(item => !bindings.TryGetValue(item.AssetId, out var line)
                || item.Inspection?.EventId != line.InspectionEventId))
                throw new ConcurrentEdit("A inspeção vinculada ao orçamento mudou. Confira a ordem antes de liberar.");
        }
    }

    private async Task RecordAppliedWorkshopQuoteAsync(WorkOrder order, WorkEvent entry, Dictionary<string, string> values, CancellationToken ct)
    {
        if (!Guid.TryParse(values.GetValueOrDefault(QuoteStamp), out var quoteId)) return;
        var quote = await WorkshopOrderQuotes(order).SingleAsync(row => row.Id == quoteId, ct);
        if (quote.AppliedEventId.HasValue) return;
        quote.AppliedEventId = entry.Id;
        quote.Version++;
        security.Log(quote.Id, "oficina.orcamento_vincular_etapa");
    }

    private async Task<List<WorkshopItem>> ApprovedWorkshopServicesAsync(WorkOrder order, List<WorkshopItem> items, CancellationToken ct)
    {
        if (items.Count == 0) return items;
        var applied = WorkshopOrderQuotes(order).Where(row => row.AppliedEventId != null);
        var lines = await db.WorkshopQuoteLines.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id && row.AssetId.HasValue && applied.Any(quote => quote.Id == row.QuoteId))
            .ToDictionaryAsync(row => row.AssetId!.Value, row => row.Service, ct);
        return items.Select(row => row with { ApprovedService = lines.GetValueOrDefault(row.AssetId) }).ToList();
    }
}
