using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterSupplyQuoteInput(Guid Operation, int ContractVersion, int SettingsVersion, DateOnly? ValidThrough);
public sealed record WaterSupplyQuoteDraft(int ContractVersion, int SettingsVersion, DateOnly Today, DateOnly SuggestedThrough,
    DateOnly MaximumThrough, string? ReplyTo);
public sealed record WaterSupplyQuoteRow(Guid Id, int Number, int ContractVersion, DateOnly ValidThrough, DateTimeOffset Issued, string? ReplyTo);
public sealed record WaterSupplyQuotePage(IReadOnlyList<WaterSupplyQuoteRow> Rows, bool More, WaterSupplyQuoteDraft? Draft);

public sealed partial class WaterSupplyContracts
{
    private IQueryable<WaterSupplyQuote> Quotes => inventory.Local(db.WaterSupplyQuotes);

    public async Task<WaterSupplyQuotePage> QuotesAsync(Guid id, int page, CancellationToken ct)
    {
        Require();
        var contract = await FindAsync(id, ct, tracking: false);
        var rows = await Quotes.AsNoTracking().Where(row => row.ContractId == id).OrderByDescending(row => row.Number)
            .Skip(WaterVessels.Offset(page)).Take(WaterInventory.PageSize + 1)
            .Select(row => new WaterSupplyQuoteRow(row.Id, row.Number, row.ContractVersion, row.ValidThrough, row.Issued, row.ReplyTo))
            .ToArrayAsync(ct);
        var draft = contract.Published is null && contract.Closed is null
            ? await QuoteDraftAsync(contract, ct)
            : null;
        audit.Log(id, "agua.fornecimento_orcamento_listar");
        await db.SaveChangesAsync(ct);
        return new(rows.Take(WaterInventory.PageSize).ToArray(), rows.Length > WaterInventory.PageSize, draft);
    }

    public async Task<Guid> IssueQuoteAsync(Guid id, WaterSupplyQuoteInput input, CancellationToken ct)
    {
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o envio do orçamento.");
        await LockAsync(ct);
        var existing = await Quotes.AsNoTracking().Where(row => row.Id == input.Operation)
            .Select(row => new { row.Id, row.ContractId, row.ActorId, row.ContractVersion, row.SettingsVersion, row.ValidThrough }).SingleOrDefaultAsync(ct);
        if (existing is not null)
        {
            if (existing.ContractId == id && existing.ActorId == access.User.Id && existing.ContractVersion == input.ContractVersion
                && existing.SettingsVersion == input.SettingsVersion && existing.ValidThrough == input.ValidThrough)
                return existing.Id;
            throw new ConcurrentEdit("Identificador já usado para outra emissão de orçamento.");
        }

        var contract = await FindAsync(id, ct, tracking: false);
        CheckDraft(contract, input.ContractVersion);
        var draft = await QuoteDraftAsync(contract, ct);
        if (contract.EndsOn < draft.Today) throw new InvalidData("Atualize a vigência antes de emitir um orçamento para o contrato vencido.");
        if (input.SettingsVersion != draft.SettingsVersion)
            throw new ConcurrentEdit("As condições comerciais mudaram. Confira o prazo e o e-mail antes de emitir.");
        if (input.ValidThrough is not DateOnly through || through < draft.Today || through > draft.MaximumThrough)
            throw new InvalidData("Informe a validade entre hoje e os próximos 365 dias.");
        var (client, product) = await ActivePartiesAsync(contract.ClientUnitId, contract.ProductId, contract.LoanId, ct);
        var last = await Quotes.Where(row => row.ContractId == id).MaxAsync(row => (int?)row.Number, ct) ?? 0;
        var quote = new WaterSupplyQuote
        {
            Id = input.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId,
            ContractId = id, ActorId = access.User.Id, Number = last + 1, ContractVersion = contract.Version,
            SettingsVersion = draft.SettingsVersion, ValidThrough = through, Issued = DateTimeOffset.UtcNow, ReplyTo = draft.ReplyTo
        };
        var brand = await WaterDocumentBrand.CurrentAsync(db, contract.CompanyId, access.Unit.Company, ct);
        quote.Pdf = RenderQuote(quote, contract, draft.Today, client, product, brand);
        db.WaterSupplyQuotes.Add(quote);
        audit.Log(id, "agua.fornecimento_orcamento_emitir", detail: quote.Number.ToString(CultureInfo.InvariantCulture));
        await db.SaveChangesAsync(ct);
        return quote.Id;
    }

    public async Task<(byte[] Content, string Name)> QuoteDocumentAsync(Guid id, Guid quote, CancellationToken ct)
    {
        Require();
        var row = await Quotes.AsNoTracking().SingleOrDefaultAsync(item => item.ContractId == id && item.Id == quote, ct)
            ?? throw new MissingRecord();
        var contract = await FindAsync(id, ct, tracking: false);
        audit.Log(id, "agua.fornecimento_orcamento_baixar", detail: row.Number.ToString(CultureInfo.InvariantCulture));
        await db.SaveChangesAsync(ct);
        return (row.Pdf, $"orcamento-{Code(contract)}-{row.Number}.pdf");
    }

    private async Task<WaterSupplyQuoteDraft> QuoteDraftAsync(WaterSupplyContract contract, CancellationToken ct)
    {
        var settings = await WorkshopCommercialSettings.ReadAsync(db, access, ct);
        var day = WaterPricing.Today;
        return new(contract.Version, settings.Version, day, day.AddDays(settings.ValidityDays),
            day.AddDays(WorkshopCommercialSettings.MaximumValidityDays), settings.Contacts?.QuoteEmail);
    }

    private byte[] RenderQuote(WaterSupplyQuote quote, WaterSupplyContract contract, DateOnly day, string client, string product, ReportBrand? brand)
    {
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        var delivery = WaterPricing.Totals(contract.UnitPrice, contract.DeliveryFee, contract.Quantity);
        string[] contact = quote.ReplyTo is { Length: > 0 } email ? [$"E-mail para resposta: {email}"] : [];
        return PdfReport.Create("Orçamento de fornecimento", [
            access.Unit.Company + " · " + access.Unit.Branch,
            $"Contrato {Code(contract)} · Orçamento {quote.Number}",
            $"Emissão: {day:dd/MM/yyyy} · Válido até {quote.ValidThrough:dd/MM/yyyy}",
            .. contact,
            $"Cliente: {client}", $"Produto: {product}", $"Quantidade por entrega: {contract.Quantity}",
            $"Preço unitário: {contract.UnitPrice.ToString("C", culture)}",
            $"Taxa por entrega: {contract.DeliveryFee.ToString("C", culture)}",
            $"Total por entrega: {delivery.Total.ToString("C", culture)}",
            $"Vigência proposta: {contract.StartsOn:dd/MM/yyyy} a {contract.EndsOn:dd/MM/yyyy}",
            $"Faturamento: {contract.BillingPeriod}, a partir de {contract.FirstBilling:dd/MM/yyyy}",
            $"Valor proposto por período: {contract.PeriodAmount.ToString("C", culture)}", contract.Terms
        ], brand: brand);
    }
}
