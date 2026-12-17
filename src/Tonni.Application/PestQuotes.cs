using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;
using Tonni.Infrastructure;

namespace Tonni.Application;

public sealed partial class PestCommercial
{
    public async Task<PestQuoteView[]> QuotesAsync(string? search, string? status, Guid? opportunity, int page, CancellationToken ct)
    {
        Require(true);
        if (opportunity.HasValue && !await Opportunities.AnyAsync(row => row.Id == opportunity, ct)) throw new MissingRecord();
        var query = Quotes.AsNoTracking();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var code = RecordCode.Parse(term, QuotePrefix);
        if (term.Length > 0) query = query.Where(row => row.Number == code || row.Client.Contains(term)
            || row.Site.Contains(term) || row.Services.Contains(term));
        if (opportunity.HasValue) query = query.Where(row => row.OpportunityId == opportunity);
        if (!string.IsNullOrEmpty(status)) query = query.Where(row => row.Status == status);
        return await QuoteViewsAsync(query.OrderByDescending(row => row.Number).Skip(Offset(page)).Take(PageSize + 1), ct);
    }

    public async Task<PestQuoteView> QuoteAsync(Guid id, CancellationToken ct)
    {
        Require(true);
        return (await QuoteViewsAsync(Quotes.AsNoTracking().Where(row => row.Id == id), ct)).SingleOrDefault() ?? throw new MissingRecord();
    }

    private async Task<PestQuoteView[]> QuoteViewsAsync(IQueryable<PestQuote> quotes, CancellationToken ct)
    {
        var rows = await (from quote in quotes
                          join opportunity in Opportunities.AsNoTracking() on quote.OpportunityId equals opportunity.Id into opportunities
                          from opportunity in opportunities.DefaultIfEmpty()
                          join order in Local(db.Orders).AsNoTracking() on quote.OrderId equals order.Id into orders
                          from order in orders.DefaultIfEmpty()
                          orderby quote.Number descending
                          select new { Quote = quote, Opportunity = (ushort?)opportunity.Number, Order = (ushort?)order.SequenceNumber }).ToArrayAsync(ct);
        return rows.Select(row => new PestQuoteView(row.Quote, row.Opportunity is ushort opportunity
            ? RecordCode.Format(opportunity, OpportunityPrefix) : null, row.Order is ushort order
            ? RecordCode.Format(order, RecordCode.OrderPrefix) : null)).ToArray();
    }

    public async Task<Guid> SaveQuoteAsync(Guid? id, PestQuoteInput input, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        if (!id.HasValue && await Quotes.Where(row => row.OperationId == input.Operation).Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(ct) is Guid replay) return replay;
        var row = id.HasValue ? await Quotes.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord() : null;
        if (row is not null && (row.Version != input.Version || row.Status != Draft)) throw new ConcurrentEdit();
        if (row is not null && (row.ClientUnitId != input.Client || row.OpportunityId != input.Opportunity))
            throw new InvalidData("O cliente e a oportunidade são mantidos ao editar o orçamento.");
        var source = input.Opportunity is Guid opportunityId
            ? await Opportunities.AsNoTracking().SingleOrDefaultAsync(item => item.Id == opportunityId, ct) ?? throw new MissingRecord() : null;
        if (source is not null && (source.ClientUnitId != input.Client || source.LossReason is not null))
            throw new InvalidData("Escolha uma oportunidade aberta do cliente desta filial.");
        if (source is not null && await ActiveQuotes.AnyAsync(item => item.OpportunityId == source.Id && item.Id != id, ct))
            throw new InvalidData("Esta oportunidade já tem um orçamento em aberto ou convertido.");
        var client = await ActiveClientAsync(input.Client, ct);
        var places = new PestPlaces(db, access);
        var inherited = source is not null && (input.AddressId.HasValue || string.IsNullOrWhiteSpace(input.Site) || input.Site == source.Site) ? source.PlaceId : null;
        var place = await places.ResolveAsync(input.Client, input.AddressId, row is null ? inherited : row.PlaceId, ct);
        var site = place?.Name ?? CompanyService.Text(input.Site, "Local atendido", 240);
        var services = CompanyService.Text(input.Services, "Serviços", 2400);
        if (!ValidDate(input.ValidUntil) || !Frequencies.Contains(input.Frequency)
            || input.Amount is decimal amount && (amount <= 0 || amount > 99999999999.99m || decimal.Round(amount, 2) != amount))
            throw new InvalidData("Confira a periodicidade, o valor e a validade do orçamento.");
        if (input.EstimatedCost is decimal cost && (cost < 0 || cost > 99999999999.99m || decimal.Round(cost, 2) != cost))
            throw new InvalidData("Informe um custo previsto não negativo com até duas casas decimais.");
        var seller = await ResolveSellerAsync(input.SellerId, row is null ? source?.SellerId : row.SellerId,
            row is null ? source?.SellerName : row.SellerName, ct);
        if (row is null)
        {
            RequireOperation(input.Operation);
            row = new PestQuote { CompanyId = access.CompanyId, BranchId = access.BranchId, ClientUnitId = input.Client,
                OpportunityId = source?.Id, OperationId = input.Operation, Number = NextNumber(await Quotes.MaxAsync(item => (ushort?)item.Number, ct)),
                Created = DateTimeOffset.UtcNow, Status = Draft, Client = source?.Client ?? client, Contact = source?.Contact ?? "", Target = source?.Target ?? "" };
            db.PestQuotes.Add(row);
        }
        else row.Version++;
        var sellerChanged = row.SellerId != seller.Id;
        (row.SellerId, row.SellerName) = seller;
        row.Site = site;
        places.Apply(row, place);
        row.Services = services;
        row.Frequency = input.Frequency!;
        row.Amount = input.Amount;
        if (input.EstimatedCost.HasValue || input.UpdateEstimatedCost) row.EstimatedCost = input.EstimatedCost;
        row.ValidUntil = input.ValidUntil;
        audit.Log(row.Id, id.HasValue ? "dedet.orcamento_editar" : "dedet.orcamento_cadastrar",
            detail: sellerChanged ? (seller.Name is null ? "Vendedor removido" : "Vendedor: " + seller.Name) : null);
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task DecideQuoteAsync(Guid id, string status, PestCommercialDecision input, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var row = await Quotes.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (status is not (Approved or Rejected or Cancelled) || (row.Status != Draft && (row.Status != Approved || status != Cancelled)))
            throw new InvalidData("Esta transição não está disponível para o orçamento.");
        if (status == Approved) await RequireEligibleQuoteAsync(row, ct);
        var reason = CompanyService.Text(input.Reason, "Registro da decisão", 400);
        row.Status = status;
        row.DecisionNote = reason;
        row.DecidedAt = DateTimeOffset.UtcNow;
        row.DecidedBy = access.User.Name;
        row.Version++;
        audit.Log(id, "dedet.orcamento_decidir", detail: status);
        await db.SaveChangesAsync(ct);
    }

    public async Task<(byte[] Bytes, string Name)> QuotePdfAsync(Guid id, CancellationToken ct)
    {
        var quote = await QuoteAsync(id, ct);
        var row = quote.Record;
        audit.Log(id, "dedet.orcamento_exportar");
        await db.SaveChangesAsync(ct);
        return (PdfReport.Create($"Orçamento de serviço · {quote.Code}", [access.Unit.Company + " · " + access.Unit.Branch,
            $"Situação: {row.Status}", $"Cliente: {row.Client}", $"Contato local: {row.Contact}", $"Local atendido: {row.Site}",
            $"Serviços: {row.Services}", $"Periodicidade: {row.Frequency}", $"Valor: {row.Amount?.ToString("C", Pt) ?? "A definir"}",
            $"Validade: {row.ValidUntil?.ToString("d", Pt) ?? "A definir"}"]), $"{quote.Code}.pdf");
    }

    public async Task<PestConversionPreview> PreviewConversionAsync(Guid id, PestConversionInput input, CancellationToken ct)
    {
        var quote = await QuoteAsync(id, ct);
        var technician = await ValidateConversionAsync(quote.Record, input, ct);
        return new(quote, input.Due, technician, Interval(quote.Record.Frequency));
    }

    public async Task<Guid> ConvertAsync(Guid id, PestConversionInput input, CancellationToken ct)
    {
        Require(true);
        RequireOperation(input.Operation);
        await LockAsync(ct);
        var row = await Quotes.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (row.ConversionOperationId == input.Operation && row.OrderId is Guid repeated) return repeated;
        if (await Quotes.AnyAsync(item => item.ConversionOperationId == input.Operation, ct))
            throw new ConcurrentEdit("Identificador de conversão já utilizado.");
        await ValidateConversionAsync(row, input, ct);
        var code = RecordCode.Format(row.Number, QuotePrefix);
        var order = await work.CreateAsync(new($"Contrato · {code} · {row.Client[..Math.Min(120, row.Client.Length)]}",
            row.ClientUnitId, input.Technician, input.Due), ct);
        row.OrderId = order;
        row.ConversionOperationId = input.Operation;
        row.Status = Converted;
        row.Version++;
        audit.Log(id, "dedet.orcamento_converter", detail: code);
        audit.Log(order, "dedet.contrato_origem", detail: code);
        await db.SaveChangesAsync(ct);
        return order;
    }

    private async Task<string?> ValidateConversionAsync(PestQuote row, PestConversionInput input, CancellationToken ct)
    {
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Status != Approved) throw new InvalidData("Aprove o orçamento antes de convertê-lo em contrato.");
        await RequireEligibleQuoteAsync(row, ct);
        if (input.Due < PestMonitoring.Today || !ValidDate(input.Due)) throw new InvalidData("Informe um prazo de atendimento válido.");
        await work.ValidateAssignmentAsync(input.Technician, ct);
        return input.Technician is Guid person ? await db.Accounts.Where(item => item.Id == person).Select(item => item.Name).SingleAsync(ct) : null;
    }

    private async Task RequireEligibleQuoteAsync(PestQuote row, CancellationToken ct)
    {
        if (row.Amount is null || row.ValidUntil is not DateOnly expiry || expiry < PestMonitoring.Today)
            throw new InvalidData("Informe valor e validade vigente antes de aprovar ou converter o orçamento.");
        await ActiveClientAsync(row.ClientUnitId, ct);
    }

    internal static Task<PestQuote?> ForOrderAsync(TonniDb db, WorkOrder order, CancellationToken ct) => db.PestQuotes.AsNoTracking()
        .SingleOrDefaultAsync(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id, ct);

    public async Task<PestQuote?> SourceAsync(Guid orderId, CancellationToken ct)
    {
        if (product.Slug != "dedetizacao") return null;
        access.Require(Permission.Operations);
        var order = await Local(db.Orders).AsNoTracking().SingleOrDefaultAsync(row => row.Id == orderId
            && (access.Unit.Administrator || row.AssignedId == access.User.Id), ct) ?? throw new MissingRecord();
        return await ForOrderAsync(db, order, ct);
    }

    private static int? Interval(string frequency) => frequency switch { "Mensal" => 30, "Trimestral" => 90, "Semestral" => 180, _ => null };

    public static IReadOnlyDictionary<string, string> StageFields(string stage, PestQuote quote) => stage switch
    {
        "oportunidades" when quote.Target.Length > 0 => new Dictionary<string, string> { ["local"] = quote.Site, ["alvo"] = quote.Target },
        "oportunidades" => new Dictionary<string, string> { ["local"] = quote.Site },
        "orcamentos" => new Dictionary<string, string> { ["valor"] = quote.Amount!.Value.ToString("0.00", CultureInfo.InvariantCulture), ["aceito"] = "true" },
        "contratos" => new Dictionary<string, string> { ["frequencia"] = Interval(quote.Frequency)?.ToString(CultureInfo.InvariantCulture) ?? "",
            ["periodicidade"] = quote.Frequency, ["servicos"] = quote.Services },
        _ => new Dictionary<string, string>()
    };

    internal static async Task UseQuoteAsync(TonniDb db, WorkOrder order, Stage stage, Dictionary<string, string?> values, CancellationToken ct)
    {
        if (await ForOrderAsync(db, order, ct) is not { } quote) return;
        foreach (var (key, original) in StageFields(stage.Key, quote))
        {
            if (!stage.Fields.Any(field => field.Key == key)) continue;
            if (values.TryGetValue(key, out var entered) && !string.IsNullOrWhiteSpace(entered) && entered != original
                && !(key == "aceito" && entered == "on")
                && !(key == "valor" && decimal.TryParse(entered, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) && amount == quote.Amount))
                throw new InvalidData("Os dados desta etapa vêm do orçamento aprovado vinculado à ordem.");
            values[key] = original.Length > 0 ? original : null;
        }
    }
}
