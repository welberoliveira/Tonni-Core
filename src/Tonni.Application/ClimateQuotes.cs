using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateQuoteItem(string Kind, string Description, decimal Quantity, decimal UnitPrice,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? StockPartId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StockCode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StockUnit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ServiceId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ServiceUnit = null)
{
    [JsonIgnore] public string? PricingUnit => StockUnit ?? ServiceUnit;
    public decimal Total => decimal.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);
}

public sealed record ClimateQuoteInput(Guid Operation, Guid ClientId, Guid? OpportunityId, Guid? EquipmentId, string? Title, string? Description,
    ClimateQuoteItem[]? Items, decimal Discount, decimal Surcharge, DateOnly ValidUntil, string? Payment, string? Terms, string? InternalNotes,
    string? Warranty, string? Destination, DateOnly? ExecutionDay, Guid? TechnicianId, bool AutoOrder, int Version = 0,
    Guid? PlaceId = null, TimeOnly? ExecutionTime = null, string? PaymentTerms = null, string? CustomerNotes = null);
public sealed record ClimateQuoteDecision(int Version, string Status, string? Note);
public sealed record ClimateQuoteConversion(Guid Operation, int Version, DateOnly StartsOrDue, DateOnly? EndsOn, int Months, Guid? Technician);
public sealed record ClimateQuoteResult(Guid? OrderId, Guid? ContractId);
public sealed record ClimateQuotePlannedItem(string Kind, string Description, decimal Quantity, string? StockCode = null,
    string? StockUnit = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ServiceUnit = null)
{
    [JsonIgnore] public string? PricingUnit => StockUnit ?? ServiceUnit;
}
public sealed record ClimateQuotePart(Guid Id, Guid? ClientId, Guid? ModelId, ushort Number, string Name, string Unit)
{
    public string Code => RecordCode.Format(Number, ClimateInventory.Prefix);
}
public sealed record ClimateQuoteOrigin(Guid Id, string Code, string Title, decimal? Amount = null, string? Scope = null,
    IReadOnlyList<ClimateQuotePlannedItem>? PlannedItems = null, ClimateOrderLocation? Location = null, DateOnly? ExecutionDay = null,
    TimeOnly? ExecutionTime = null);
internal sealed record ClimateQuoteFile(byte[] Content, string Name, ClimateQuotePaymentView? Payment);
public sealed record ClimateQuoteView(ClimateQuote Record, ClimateQuoteItem[] Items, IReadOnlyList<ClimateQuoteEvent> History, string? OpportunityCode,
    ClimateQuotePaymentView? Payment = null)
{
    public string Code => RecordCode.Format(Record.Number, ClimateCommercial.QuotePrefix);
    public bool Expired => Record.ValidUntil < ClimateAgenda.LocalDay(DateTimeOffset.UtcNow)
        && Record.Status is ClimateCommercial.Draft or ClimateCommercial.Presented or ClimateCommercial.Approved or ClimateCommercial.Converted;
}

public sealed partial class ClimateCommercial
{
    public const string QuoteTitle = "Orçamentos de climatização";
    public const string OpportunityTitle = "Oportunidades e clientes sem atendimento";
    public const string Draft = "Rascunho";
    public const string Presented = "Apresentado";
    public const string Approved = "Aprovado";
    public const string Rejected = "Recusado";
    public const string Cancelled = "Cancelado";
    public const string Converted = "Convertido";
    public const string WorkOrderDestination = "Ordem de serviço";
    public const string ContractDestination = "Contrato de manutenção";
    public static IReadOnlyList<string> QuoteStates { get; } = [Draft, Presented, Approved, Rejected, Cancelled, Converted];
    public static IReadOnlyList<string> Payments { get; } = ["Pix", "Cartão", "Boleto"];
    public static IReadOnlyList<string> ItemKinds { get; } = ["Serviço", "Peça", "Outro"];
    public static IReadOnlyList<string> Destinations { get; } = [WorkOrderDestination, ContractDestination];
    private static readonly JsonSerializerOptions QuoteJson = new(JsonSerializerDefaults.Web);

    public Task<ClimateServiceCatalogEntry[]> QuoteServiceOptionsAsync(CancellationToken ct)
    {
        RequireQuotes();
        return ClimateServiceCatalog.QuoteOptionsAsync(db, Company, Branch, ct);
    }

    public async Task<ClimateCommercialPage<ClimateQuote>> QuotesAsync(ClimateCommercialFilter filter, Guid? opportunity, CancellationToken ct)
    {
        RequireQuotes();
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        var query = Quotes.AsNoTracking();
        if (term.Length > 0)
        {
            var sequence = RecordCode.Parse(term, QuotePrefix);
            query = query.Where(row => row.Number == sequence || row.Title.Contains(term) || row.Client.Contains(term));
        }
        if (filter.ClientId.HasValue) query = query.Where(row => row.ClientUnitId == filter.ClientId);
        if (opportunity.HasValue) query = query.Where(row => row.OpportunityId == opportunity);
        if (QuoteStates.Contains(filter.Status)) query = query.Where(row => row.Status == filter.Status);
        var page = await PageAsync(query.OrderByDescending(row => row.Number), filter.Page, ct);
        audit.Log(Branch, "clima.orcamento_listar");
        await db.SaveChangesAsync(ct);
        return page;
    }

    public async Task<ClimateQuoteView> QuoteAsync(Guid id, CancellationToken ct)
    {
        var quote = await ReadQuoteAsync(id, ct);
        audit.Log(id, "clima.orcamento_consultar");
        await db.SaveChangesAsync(ct);
        return quote;
    }

    private async Task<ClimateQuoteView> ReadQuoteAsync(Guid id, CancellationToken ct)
    {
        RequireQuotes();
        var row = await FindQuoteAsync(id, ct, false);
        var history = await Local(db.ClimateQuoteEvents).AsNoTracking().Where(item => item.QuoteId == id).OrderBy(item => item.Version).ToListAsync(ct);
        var opportunityNumber = row.OpportunityId is Guid key
            ? await Visible.AsNoTracking().Where(item => item.Id == key).Select(item => (ushort?)item.Number).SingleOrDefaultAsync(ct)
            : null;
        var opportunity = opportunityNumber is ushort number ? RecordCode.Format(number, OpportunityPrefix) : null;
        var terms = payments is null ? null : await payments.ForQuoteAsync(row, ct);
        return new(row, ReadItems(row), history, opportunity, terms);
    }

    public Task<IReadOnlyList<ClimatePlanAsset>> AssetsAsync(CancellationToken ct)
    {
        RequireQuotes(manage: true);
        return plans.AssetsAsync(null, ct);
    }

    public async Task<IReadOnlyList<ClimateOrderPlace>> QuotePlacesAsync(CancellationToken ct)
    {
        RequireQuotes(manage: true);
        return await PlaceChoices().OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new ClimateOrderPlace(row.Id, row.ClientUnitId, row.Name)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ClimateQuotePart>> QuotePartsAsync(CancellationToken ct)
    {
        RequireQuotes(manage: true);
        if (!MayLookupStock) return [];
        return await Local(db.ClimateParts).AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.SequenceNumber)
            .Select(row => new ClimateQuotePart(row.Id, row.ClientUnitId, row.ModelId, row.SequenceNumber, row.Name, row.Unit)).ToListAsync(ct);
    }

    public Task<IReadOnlyList<ClimateChoice>> TechniciansAsync(CancellationToken ct)
    {
        RequireQuotes(manage: true);
        return plans.TechniciansAsync(ct);
    }

    public async Task<Guid> SaveQuoteAsync(Guid? id, ClimateQuoteInput input, CancellationToken ct)
    {
        await LockAsync(true, ct);
        var key = Operation(id ?? input.Operation);
        var row = await Quotes.SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        if (id.HasValue && row is not null && (row.Version != input.Version || row.Status != Draft)) throw new ConcurrentEdit();
        if (row is not null && (input.ClientId != row.ClientUnitId || input.OpportunityId != row.OpportunityId))
            throw new InvalidData("O cliente e a oportunidade são definidos ao cadastrar o orçamento.");
        var title = CompanyService.Text(input.Title, "Título", 120);
        var description = CompanyService.Text(input.Description, "Descrição dos serviços", 1600, false);
        var terms = CompanyService.Text(input.Terms, "Condições e prazo de execução", 1000, false);
        var warranty = CompanyService.Text(input.Warranty, "Garantia", 300, false);
        var paymentTerms = CompanyService.Text(input.PaymentTerms, "Condições de pagamento", 300, false);
        var customerNotes = CompanyService.Text(input.CustomerNotes, "Observações para o cliente", 1000, false);
        var notes = CompanyService.Text(input.InternalNotes, "Notas internas", 1000, false);
        if (!Payments.Contains(input.Payment) || !Destinations.Contains(input.Destination)) throw new InvalidData("Confira a forma de pagamento e o destino do orçamento.");
        ValidateDate(input.ValidUntil, "Informe uma validade entre 2000 e 2100.");
        ValidateDate(input.ExecutionDay, "Informe uma previsão de execução válida.");
        if (input.ExecutionTime is TimeOnly time)
        {
            if (input.ExecutionDay is not DateOnly day || time.Ticks % TimeSpan.TicksPerMinute != 0)
                throw new InvalidData("Informe data e horário previsto com precisão de minutos.");
            _ = ClimateAgenda.At(day, time);
        }
        if (input.AutoOrder && (input.Destination != WorkOrderDestination || !input.EquipmentId.HasValue || !input.ExecutionDay.HasValue))
            throw new InvalidData("Para gerar a ordem no aceite, selecione equipamento e data prevista de execução.");
        if (input.Destination == ContractDestination && !input.EquipmentId.HasValue)
            throw new InvalidData("Escolha o equipamento coberto pelo contrato de manutenção.");
        if (input.Items is not { Length: >= 1 and <= 30 }) throw new InvalidData("Informe de 1 a 30 itens no orçamento.");
        var items = input.Items.Select(ValidateItem).ToArray();
        var subtotal = items.Sum(item => item.Total);
        var discount = CheckMoney(input.Discount, "Desconto");
        var surcharge = CheckMoney(input.Surcharge, "Acréscimo");
        if (discount > subtotal) throw new InvalidData("O desconto não pode superar o subtotal.");
        var total = CheckMoney(subtotal - discount + surcharge, "Total");
        if (total <= 0) throw new InvalidData("O total do orçamento deve ser maior que zero.");
        if (!id.HasValue && row is not null)
        {
            var unchanged = row.Title == title && row.Description == description && row.EquipmentId == input.EquipmentId && row.Terms == terms && row.Warranty == warranty
                && row.InternalNotes == notes && row.Payment == input.Payment && row.Destination == input.Destination && row.ValidUntil == input.ValidUntil
                && row.ExecutionDay == input.ExecutionDay && row.TechnicianId == input.TechnicianId && row.AutoOrder == input.AutoOrder
                && (input.PlaceId == row.PlaceId || input.PlaceId is null && input.EquipmentId.HasValue)
                && row.ExecutionTime == input.ExecutionTime && row.PaymentTerms == paymentTerms && row.CustomerNotes == customerNotes
                && row.Discount == discount && row.Surcharge == surcharge && ReadItems(row).Select(ItemInput).SequenceEqual(items);
            return unchanged ? key : throw new ConcurrentEdit("Este identificador de orçamento já foi utilizado.");
        }
        if (input.ValidUntil < Today) throw new InvalidData("A validade precisa ser hoje ou posterior.");
        if (input.AutoOrder && input.ExecutionDay < Today) throw new InvalidData("Selecione uma data futura para a execução automática.");
        var client = await ActiveClientAsync(input.ClientId, ct);
        if (input.OpportunityId is Guid parent)
        {
            var source = await OpportunityAsync(parent, ct);
            if (source.ClientId != input.ClientId || source.Status is Lost or Won)
                throw new InvalidData("Selecione uma oportunidade em aberto deste cliente.");
        }
        var asset = await AssetAsync(input.ClientId, input.EquipmentId, ct);
        var place = await QuotePlaceAsync(input.ClientId, input.PlaceId, asset, ct);
        var stockedItems = await StockReferencesAsync(items, input.ClientId, asset?.EquipmentId, row, ct);
        var plannedItems = await ServiceReferencesAsync(stockedItems, row, ct);
        await work.ValidateAssignmentAsync(input.TechnicianId, ct);
        if (row is null)
        {
            row = new() { Id = key, CompanyId = Company, BranchId = Branch, ClientUnitId = input.ClientId, OpportunityId = input.OpportunityId,
                Number = Next(await Quotes.MaxAsync(row => (ushort?)row.Number, ct)), Created = DateTimeOffset.UtcNow, Status = Draft };
            db.ClimateQuotes.Add(row);
        }
        else row.Version++;
        row.Client = client;
        row.Title = title;
        row.Description = description;
        row.EquipmentId = input.EquipmentId;
        row.PlaceId = place?.Id;
        row.Equipment = asset is null ? "" : $"{asset.Code} · {asset.Model}";
        row.Site = place?.Name ?? "";
        row.Items = JsonSerializer.Serialize(plannedItems, QuoteJson);
        row.Discount = discount;
        row.Surcharge = surcharge;
        row.Total = total;
        row.ValidUntil = input.ValidUntil;
        row.Payment = input.Payment!;
        row.Terms = terms;
        row.PaymentTerms = paymentTerms;
        row.CustomerNotes = customerNotes;
        row.InternalNotes = notes;
        row.Warranty = warranty;
        row.Destination = input.Destination!;
        row.ExecutionDay = input.ExecutionDay;
        row.ExecutionTime = input.ExecutionTime;
        row.TechnicianId = input.TechnicianId;
        row.AutoOrder = input.AutoOrder;
        AddHistory(row, id.HasValue ? "Rascunho atualizado." : "Rascunho cadastrado.", id.HasValue ? "clima.orcamento_editar" : "clima.orcamento_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task<ClimateQuoteResult> DecideAsync(Guid id, ClimateQuoteDecision input, CancellationToken ct)
    {
        await LockAsync(true, ct);
        var row = await FindQuoteAsync(id, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        var allowed = (row.Status, input.Status) switch
        {
            (Draft, Presented or Cancelled) => true,
            (Presented, Draft or Approved or Rejected or Cancelled) => true,
            (Approved, Cancelled) => true,
            _ => false
        };
        if (!allowed) throw new InvalidData("Esta mudança de situação não está disponível para o orçamento.");
        var note = CompanyService.Text(input.Note, "Registro da decisão", 400, input.Status is Approved or Rejected or Cancelled);
        if (input.Status is Presented or Approved) await ValidateEligibilityAsync(row, ct);
        if (input.Status == Presented && payments is not null) row.PaymentSnapshot = await payments.FreezeAsync(row, ct);
        if (input.Status is Draft or Rejected or Cancelled) await RevokeQuoteLinksAsync(row.Id, ct);
        if (input.Status == Presented || row.Status == Draft && input.Status == Cancelled)
        {
            var presentation = await ClimateCompanyIdentity.QuotePresentationAsync(db, row.CompanyId, product.Color, ct);
            row.PresentationSnapshot = JsonSerializer.Serialize(presentation, QuoteJson);
        }
        if (input.Status == Draft)
        {
            row.PaymentSnapshot = null;
            row.PresentationSnapshot = null;
        }
        if (input.Status == Approved && row.AutoOrder)
        {
            await ValidateExecutionAsync(row.ExecutionDay ?? default, row.TechnicianId, ct);
            var created = await CreateOrderAsync(row, row.ExecutionDay!.Value, row.TechnicianId, ct);
            row.Version++;
            row.Status = Approved;
            AddHistory(row, note, "clima.orcamento_decidir");
            row.OrderId = created;
            row.ConversionOperation = id;
            row.Version++;
            row.Status = Converted;
            AddHistory(row, "Ordem gerada no registro do aceite.", "clima.orcamento_converter");
        }
        else
        {
            row.Status = input.Status;
            row.Version++;
            AddHistory(row, note, "clima.orcamento_decidir");
        }
        await db.SaveChangesAsync(ct);
        return new(row.OrderId, row.ContractId);
    }

    public async Task<ClimateQuoteResult> ConvertAsync(Guid id, ClimateQuoteConversion input, CancellationToken ct)
    {
        await LockAsync(true, ct);
        var operation = Operation(input.Operation);
        var row = await FindQuoteAsync(id, ct);
        if (row.Status == Converted && row.ConversionOperation == operation) return new(row.OrderId, row.ContractId);
        if (row.Version != input.Version || row.Status != Approved) throw new ConcurrentEdit();
        if (await Quotes.AnyAsync(other => other.ConversionOperation == operation && other.Id != id, ct)) throw new ConcurrentEdit("Identificador de conversão já utilizado.");
        await ValidateEligibilityAsync(row, ct);
        if (row.Destination == ContractDestination)
        {
            if (!MayCreateQuoteContract) throw new AccessDenied();
            if (!input.EndsOn.HasValue || !row.EquipmentId.HasValue || input.EndsOn.Value < input.StartsOrDue || input.StartsOrDue < Today)
                throw new InvalidData("Informe o equipamento e a vigência do contrato.");
            ValidateDate(input.EndsOn, "Informe uma data final válida.");
            var label = $"{RecordCode.Format(row.Number, QuotePrefix)} · {row.Title}";
            var scope = string.Join('\n', new[] { row.Title, row.Description, row.Terms }.Where(text => text.Length > 0));
            if (scope.Length > 2000) scope = row.Title + "\n" + row.Description;
            row.ContractId = await plans.SaveContractAsync(null, new(operation, row.ClientUnitId, label, scope, input.StartsOrDue,
                input.EndsOn.Value, input.Months, row.Total, [row.EquipmentId.Value]), ct);
        }
        else
        {
            await ValidateExecutionAsync(input.StartsOrDue, input.Technician, ct);
            row.OrderId = await CreateOrderAsync(row, input.StartsOrDue, input.Technician, ct);
        }
        row.ConversionOperation = operation;
        row.Status = Converted;
        row.Version++;
        AddHistory(row, row.OrderId.HasValue ? "Ordem gerada a partir do orçamento." : "Contrato gerado a partir do orçamento.", "clima.orcamento_converter");
        await db.SaveChangesAsync(ct);
        return new(row.OrderId, row.ContractId);
    }

    public async Task<(byte[] Content, string Name)> QuotePdfAsync(Guid id, CancellationToken ct)
    {
        var file = await QuotePdfWithPaymentAsync(id, ct);
        return (file.Content, file.Name);
    }

    internal async Task<ClimateQuoteFile> QuotePdfWithPaymentAsync(Guid id, CancellationToken ct)
    {
        var quote = await ReadQuoteAsync(id, ct);
        var row = quote.Record;
        var lines = new List<string> { access.Unit.Company + " · " + access.Unit.Branch, row.Title,
            $"Cliente: {row.Client}", $"Local: {(row.Site.Length == 0 ? "A definir" : row.Site)}",
            $"Equipamento: {(row.Equipment.Length == 0 ? "A definir" : row.Equipment)}",
            $"Situação: {row.Status} · Validade: {row.ValidUntil:dd/MM/yyyy}", row.Description, "", "Itens" };
        lines.AddRange(quote.Items.Select(item => $"{item.Kind} · {ItemDescription(item)} · {item.Quantity.ToString("0.###", Portuguese)} {item.PricingUnit} × {item.UnitPrice.ToString("C", Portuguese)} = {item.Total.ToString("C", Portuguese)}"));
        lines.AddRange(["", $"Desconto: {row.Discount.ToString("C", Portuguese)} · Acréscimo: {row.Surcharge.ToString("C", Portuguese)}",
            $"{(row.Destination == ContractDestination ? "Valor mensal" : "Valor total")}: {row.Total.ToString("C", Portuguese)} · {row.Payment}"]);
        if (row.ExecutionDay.HasValue) lines.Add("Previsão de execução: " + FormatExecution(row.ExecutionDay.Value, row.ExecutionTime));
        if (row.PaymentTerms.Length > 0) lines.Add("Condições de pagamento: " + row.PaymentTerms);
        if (row.Terms.Length > 0) lines.Add("Prazo e condições do serviço: " + row.Terms);
        if (row.CustomerNotes.Length > 0) lines.Add("Observações: " + row.CustomerNotes);
        if (row.Warranty.Length > 0) lines.Add("Garantia: " + row.Warranty);
        ReportFigure? figure = null;
        var terms = quote.Payment;
        if (terms?.Pix is { } pix)
        {
            lines.Add($"Pix de {pix.Amount.ToString("C", Portuguese)} para {pix.Receiver}. Confira o recebedor no seu banco.");
            figure = new("QR Pix para o valor do orçamento", QrReport.Render(pix.Payload), 162, 162);
        }
        if (terms is { Card.Count: > 0 })
        {
            lines.Add("Opções de parcelamento no cartão");
            lines.AddRange(terms.Card.Select(plan =>
                $"{plan.Display(Portuguese)} · Total {plan.Total.ToString("C", Portuguese)} · Acréscimo {plan.Rate.ToString("0.##", Portuguese)}%"));
        }
        audit.Log(id, "clima.orcamento_exportar");
        await db.SaveChangesAsync(ct);
        var identity = await ClimateCompanyIdentity.ForDocumentAsync(db, row.CompanyId, ct);
        var presentation = row.Status == Draft
            ? await ClimateCompanyIdentity.QuotePresentationAsync(db, row.CompanyId, product.Color, ct)
            : ReadPresentation(row);
        var brand = identity.Brand;
        if (presentation is not null)
        {
            var accent = presentation.Accent;
            brand ??= new(access.Unit.Company, accent, "", null);
            brand = brand with { Color = presentation.Background, Accent = accent };
        }
        if (row.Status != Draft && brand is not null)
            brand = brand with { Identification = presentation?.ProviderIdentification };
        return new(PdfReport.Create($"Orçamento de climatização · {quote.Code}", lines, figure: figure, brand: brand), $"{quote.Code}.pdf", terms);
    }

    internal static ClimateQuotePresentation? ReadPresentation(ClimateQuote quote) => quote.PresentationSnapshot is { } snapshot
        ? JsonSerializer.Deserialize<ClimateQuotePresentation>(snapshot, QuoteJson) : null;

    internal static async Task<ClimateQuoteOrigin?> ForOrderAsync(TonniDb db, WorkOrder order, bool finance, CancellationToken ct)
    {
        var quote = await db.ClimateQuotes.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id)
            .Select(row => new { row.Id, row.Number, row.Title, row.Description, row.Items, row.PlaceId, row.Site, row.ExecutionDay,
                row.ExecutionTime, Amount = finance ? (decimal?)row.Total : null }).SingleOrDefaultAsync(ct);
        if (quote is null) return null;
        var items = (JsonSerializer.Deserialize<ClimateQuoteItem[]>(quote.Items, QuoteJson) ?? [])
            .Select(item => new ClimateQuotePlannedItem(item.Kind, item.Description, item.Quantity, item.StockCode, item.StockUnit, item.ServiceUnit)).ToArray();
        return new(quote.Id, RecordCode.Format(quote.Number, QuotePrefix), quote.Title, quote.Amount, quote.Description, items,
            quote.PlaceId is Guid place ? new ClimateOrderLocation(place, quote.Site, null, null) : null, quote.ExecutionDay, quote.ExecutionTime);
    }

    internal static Task<ClimateOrderLocation?> QuoteLocationForOrderAsync(TonniDb db, WorkOrder order, CancellationToken ct) =>
        db.ClimateQuotes.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id && row.PlaceId != null)
            .Select(row => new ClimateOrderLocation(row.PlaceId!.Value, row.Site, null, null)).SingleOrDefaultAsync(ct);

    internal static async Task<Dictionary<Guid, decimal>> ServiceSharesAsync(TonniDb db, Guid company, Guid branch, Guid[] orders, CancellationToken ct)
    {
        if (orders.Length == 0) return [];
        var quotes = await db.ClimateQuotes.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch
            && row.OrderId.HasValue && orders.Contains(row.OrderId.Value)).ToArrayAsync(ct);
        return quotes.ToDictionary(row => row.OrderId!.Value, row =>
        {
            var items = ReadItems(row);
            var subtotal = items.Sum(item => item.Total);
            return subtotal > 0 ? items.Where(item => item.Kind == "Serviço").Sum(item => item.Total) / subtotal : 0m;
        });
    }

    internal static async Task<ClimateQuoteOrigin?> ForContractAsync(TonniDb db, Guid company, Guid branch, Guid id, bool finance, CancellationToken ct)
    {
        var quote = await db.ClimateQuotes.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.ContractId == id)
            .Select(row => new { row.Id, row.Number, row.Title, Amount = finance ? (decimal?)row.Total : null }).SingleOrDefaultAsync(ct);
        return quote is null ? null : new(quote.Id, RecordCode.Format(quote.Number, QuotePrefix), quote.Title, quote.Amount);
    }

    private async Task ValidateEligibilityAsync(ClimateQuote row, CancellationToken ct)
    {
        if (row.ValidUntil < Today) throw new InvalidData("A validade deste orçamento terminou.");
        await ActiveClientAsync(row.ClientUnitId, ct);
        var asset = await AssetAsync(row.ClientUnitId, row.EquipmentId, ct);
        await QuotePlaceAsync(row.ClientUnitId, row.PlaceId, asset, ct);
        if (row.OpportunityId is Guid key && (await OpportunityAsync(key, ct)).Status is Lost or Won)
            throw new InvalidData("A oportunidade já foi encerrada.");
        if (row.OpportunityId is Guid source && await Quotes.AnyAsync(other => other.Id != row.Id && other.OpportunityId == source && other.Status == Approved, ct))
            throw new InvalidData("A oportunidade já possui um orçamento aprovado.");
    }

    private async Task ValidateExecutionAsync(DateOnly day, Guid? technician, CancellationToken ct)
    {
        if (day < Today) throw new InvalidData("Informe um prazo de atendimento de hoje em diante.");
        ValidateDate(day, "Informe um prazo de atendimento válido.");
        await work.ValidateAssignmentAsync(technician, ct);
    }

    private Task<Guid> CreateOrderAsync(ClimateQuote row, DateOnly day, Guid? technician, CancellationToken ct) =>
        work.CreateAsync(new($"{RecordCode.Format(row.Number, QuotePrefix)} · {row.Title}", row.ClientUnitId, technician, day, row.EquipmentId), ct);

    public static string FormatExecution(DateOnly day, TimeOnly? time) =>
        time.HasValue ? $"{day:dd/MM/yyyy} às {time:HH:mm}" : $"{day:dd/MM/yyyy}";

    public static string ItemDescription(ClimateQuoteItem item) =>
        item.StockCode is { } code ? code + " · " + item.Description : item.Description;

    private IQueryable<ClimatePlace> PlaceChoices() =>
        from place in Local(db.ClimatePlaces).AsNoTracking()
        join client in Local(db.ClientUnits) on place.ClientUnitId equals client.Id
        where place.Active && client.Active
        select place;

    private async Task<ClimatePlace?> QuotePlaceAsync(Guid client, Guid? selected, ClimateEquipmentSnapshot? asset, CancellationToken ct)
    {
        if (asset is not null && selected.HasValue && asset.PlaceId != selected)
            throw new InvalidData("O equipamento deve pertencer ao local informado no orçamento.");
        if ((selected ?? asset?.PlaceId) is not Guid id) return null;
        return await PlaceChoices().SingleOrDefaultAsync(row => row.Id == id && row.ClientUnitId == client, ct)
            ?? throw new InvalidData("Selecione um local ativo do cliente nesta filial.");
    }

    private async Task<ClimateQuoteItem[]> StockReferencesAsync(ClimateQuoteItem[] items, Guid client, Guid? equipment, ClimateQuote? previous, CancellationToken ct)
    {
        var ids = items.Where(item => item.StockPartId.HasValue).Select(item => item.StockPartId!.Value).Distinct().ToArray();
        if (ids.Length == 0) return items;
        if (!MayLookupStock) return RetainStockReferences(items, previous, equipment);
        var model = equipment.HasValue ? await Local(db.ClimateEquipment).Where(row => row.Id == equipment)
            .Select(row => (Guid?)row.ModelId).SingleAsync(ct) : null;
        var parts = await Local(db.ClimateParts).AsNoTracking().Where(row => ids.Contains(row.Id) && row.Active
            && (row.ClientUnitId == null || row.ClientUnitId == client) && (row.ModelId == null || row.ModelId == model))
            .ToDictionaryAsync(row => row.Id, ct);
        var result = new ClimateQuoteItem[items.Length];
        for (var index = 0; index < items.Length; index++)
        {
            var item = items[index];
            if (item.StockPartId is not Guid partId) result[index] = item;
            else
            {
                if (!parts.TryGetValue(partId, out var part))
                    throw new InvalidData($"Item {index + 1}: escolha uma peça ativa compatível com o cliente e o equipamento.");
                ClimateInventory.ValidateQuantity(item.Quantity, part.Unit, 0.001m);
                result[index] = item with { StockCode = RecordCode.Format(part.SequenceNumber, ClimateInventory.Prefix), StockUnit = part.Unit };
            }
        }
        return result;
    }

    private static ClimateQuoteItem[] RetainStockReferences(ClimateQuoteItem[] items, ClimateQuote? previous, Guid? equipment)
    {
        var saved = previous is not null && previous.EquipmentId == equipment ? ReadItems(previous) : [];
        return items.Select(item =>
        {
            if (item.StockPartId is not Guid id) return item;
            var reference = saved.FirstOrDefault(old => old.StockPartId == id) ?? throw new AccessDenied();
            if (reference.StockUnit is { } unit) ClimateInventory.ValidateQuantity(item.Quantity, unit, 0.001m);
            return item with { StockCode = reference.StockCode, StockUnit = reference.StockUnit };
        }).ToArray();
    }

    private async Task<ClimateQuoteItem[]> ServiceReferencesAsync(ClimateQuoteItem[] items, ClimateQuote? previous, CancellationToken ct)
    {
        var ids = items.Where(item => item.ServiceId.HasValue).Select(item => item.ServiceId!.Value).Distinct().ToArray();
        if (ids.Length == 0) return items;
        var retained = (previous is null ? [] : ReadItems(previous)).Where(item => item.ServiceId.HasValue && item.ServiceUnit is not null)
            .DistinctBy(item => item.ServiceId).ToDictionary(item => item.ServiceId!.Value, item => item.ServiceUnit!);
        var active = await ClimateServiceCatalog.InBranch(db, Company, Branch).AsNoTracking()
            .Where(row => row.Active && ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.Unit, ct);
        return items.Select((item, index) => item.ServiceId is Guid id
            ? item with { ServiceUnit = retained.GetValueOrDefault(id) ?? active.GetValueOrDefault(id)
                ?? throw new InvalidData($"Item {index + 1}: escolha um serviço ativo desta filial.") }
            : item).ToArray();
    }

    private async Task RevokeQuoteLinksAsync(Guid quote, CancellationToken ct)
    {
        var links = await Local(db.ClimatePortalLinks).Where(row => row.QuoteId == quote && row.RevokedAt == null).ToListAsync(ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var link in links)
        {
            link.RevokedAt = now;
            link.Version++;
            audit.Log(link.Id, "clima.portal_revogar_orcamento");
        }
    }

    private async Task<ClimateEquipmentSnapshot?> AssetAsync(Guid client, Guid? asset, CancellationToken ct)
    {
        if (asset is not Guid id) return null;
        var snapshot = await ClimateAssets.FindSnapshotAsync(db, Company, Branch, id, ct);
        if (snapshot.ClientUnitId != client) throw new InvalidData("O equipamento deve pertencer ao cliente do orçamento.");
        return snapshot;
    }

    private async Task<ClimateQuote> FindQuoteAsync(Guid id, CancellationToken ct, bool tracking = true) =>
        await (tracking ? Quotes : Quotes.AsNoTracking()).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private void AddHistory(ClimateQuote row, string note, string action)
    {
        db.ClimateQuoteEvents.Add(new() { CompanyId = Company, BranchId = Branch, QuoteId = row.Id, Status = row.Status, Note = note,
            Version = row.Version, Author = access.User.Name, Created = DateTimeOffset.UtcNow });
        audit.Log(row.Id, action, detail: row.Status);
    }

    private static ClimateQuoteItem[] ReadItems(ClimateQuote row) => JsonSerializer.Deserialize<ClimateQuoteItem[]>(row.Items, QuoteJson) ?? [];

    private static ClimateQuoteItem ItemInput(ClimateQuoteItem item) => item with { StockCode = null, StockUnit = null, ServiceUnit = null };

    private static ClimateQuoteItem ValidateItem(ClimateQuoteItem item)
    {
        if (item is null || !ItemKinds.Contains(item.Kind)) throw new InvalidData("Selecione a categoria de cada item.");
        if (item.StockPartId.HasValue && (item.StockPartId == Guid.Empty || item.Kind != "Peça"))
            throw new InvalidData("Vincule um item de estoque apenas à categoria Peça.");
        if (item.ServiceId.HasValue && (item.ServiceId == Guid.Empty || item.Kind != "Serviço"))
            throw new InvalidData("Vincule um serviço do catálogo apenas à categoria Serviço.");
        var precision = item.StockPartId.HasValue ? 3 : 2;
        if (item.Quantity is <= 0 or > 100000 || item.Quantity != decimal.Round(item.Quantity, precision))
            throw new InvalidData(item.StockPartId.HasValue ? "Confira a quantidade da peça."
                : "Informe quantidades maiores que zero com até duas casas decimais.");
        var description = CompanyService.Text(item.Description, "Descrição do item", 240);
        CheckMoney(item.UnitPrice, "Preço unitário");
        CheckMoney(item.Total, "Total do item");
        return ItemInput(item with { Description = description });
    }
}
