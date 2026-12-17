using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopQuoteLineInput(Guid? Asset, string? Service, string? Description, string? Amount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CatalogServiceId = null);
public sealed record WorkshopQuoteInput(Guid Operation, Guid Order, DateOnly? ValidUntil, IReadOnlyList<WorkshopQuoteLineInput>? Items, int Version = 0);
public sealed record WorkshopQuoteDecision(int Version, bool Approved, string? Respondent, string? Method, string? Note);
public sealed record WorkshopQuoteRow(Guid Id, string Code, Guid Order, string OrderCode, string Client, string Batch, int Revision,
    DateOnly ValidUntil, decimal Total, string Status, int Version, bool Applied);
public sealed record WorkshopQuoteItemRow(Guid? Asset, string Serial, string Inspection, string Service, string Description, decimal Amount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorkshopCatalogSnapshot? Catalog = null);
public sealed record WorkshopQuoteDetail(WorkshopQuoteRow Quote, IReadOnlyList<WorkshopQuoteItemRow> Items, DateTimeOffset Created, string CreatedBy,
    DateTimeOffset? Presented, string Presenter, DateTimeOffset? Decided, string Reviewer, string Respondent, string Method, string Note,
    IReadOnlyList<WorkshopQuoteRow> History, string? ContactEmail = null);
public sealed record WorkshopQuoteSource(Guid Order, string Code, string Client, string Batch, IReadOnlyList<WorkshopItem> Items, decimal? SuggestedPrice);
public sealed record WorkshopQuotePage(IReadOnlyList<WorkshopQuoteRow> Rows, bool More);

public sealed partial class WorkshopQuotes(TonniDb db, Access access, AccessService audit, Product product, WorkService work)
{
    public const string Title = "Orçamentos e aprovações";
    public const string Stage = "orcamentos";
    public const string Draft = "Rascunho";
    public const string Waiting = "Aguardando";
    public const string Approved = "Aprovado";
    public const string Rejected = "Reprovado";
    public const string Maintenance = "Manutenção";
    public const string Recharge = "Recarga";
    public const string NoIntervention = "Sem intervenção";
    private const string Prefix = "OR";
    private const int PageSize = 25;
    private const decimal Maximum = 999_999_999_999m;
    public static IReadOnlyList<string> States { get; } = [Draft, Waiting, Approved, Rejected];
    public static IReadOnlyList<string> Methods { get; } = ["Presencial", "E-mail", "WhatsApp", "Telefone"];
    public static IReadOnlyList<string> Services { get; } = [Maintenance, Recharge, NoIntervention];

    public static bool CanRead(AllowedUnit unit) => unit.Can(Permission.Operations) && unit.Can(Permission.Finance);
    public bool MayManage => CanRead(access.Unit) && access.Unit.Administrator;

    private IQueryable<WorkshopQuote> Scoped => db.WorkshopQuotes.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<WorkshopQuote> Visible => access.Unit.Administrator ? Scoped : Scoped.Where(row => db.Orders.Any(order =>
        order.CompanyId == row.CompanyId && order.BranchId == row.BranchId && order.Id == row.OrderId && order.AssignedId == access.User.Id));
    private IQueryable<WorkshopQuoteLine> ScopedLines => db.WorkshopQuoteLines.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public void Require(bool manage = false)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        if (!CanRead(access.Unit) || manage && !access.Unit.Administrator) throw new AccessDenied();
    }

    public async Task<WorkshopQuotePage> ListAsync(string? search, string? status, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var rows = ListScope(term, status);
        var pageRows = await rows.OrderByDescending(row => row.SequenceNumber).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize)
            .Take(PageSize + 1).ToArrayAsync(ct);
        await AuditAsync(Guid.Empty, "listar", ct);
        return new(pageRows.Take(PageSize).Select(View).ToArray(), pageRows.Length > PageSize);
    }

    private IQueryable<WorkshopQuote> ListScope(string term, string? status)
    {
        var rows = Visible.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!States.Contains(status)) throw new InvalidData("Selecione uma situação de orçamento.");
            rows = rows.Where(row => row.Status == status);
        }
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, Prefix).GetValueOrDefault();
            rows = rows.Where(row => row.SequenceNumber == number || row.OrderCode.Contains(term) || row.BatchCode.Contains(term) || row.Client.Contains(term));
        }
        return rows;
    }

    public async Task<WorkshopQuoteDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var quote = await Visible.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var items = await ScopedLines.AsNoTracking().Where(row => row.QuoteId == id).OrderBy(row => row.Number).ToArrayAsync(ct);
        var history = await Visible.AsNoTracking().Where(row => row.OrderId == quote.OrderId).OrderByDescending(row => row.Revision).ToArrayAsync(ct);
        await AuditAsync(id, "consultar", ct);
        return new(View(quote), items.Select(row => new WorkshopQuoteItemRow(row.AssetId, row.Serial, row.InspectionResult, row.Service,
            row.Description, row.Amount, row.CatalogServiceId is Guid service ?
                new(service, row.CatalogName!, row.CatalogTaxCode, row.CatalogIssRate) : null)).ToArray(),
            quote.Created, quote.CreatedBy, quote.Presented, quote.Presenter, quote.Decided,
            quote.Reviewer, quote.Respondent, quote.Method, quote.Note, history.Select(View).ToArray(), quote.ContactEmail);
    }

    public async Task<IReadOnlyList<WorkSummary>> ChoicesAsync(string? search, CancellationToken ct)
    {
        Require(true);
        return await work.WorkshopQuoteChoicesAsync(search, ct);
    }

    public async Task<WorkshopQuoteSource> SourceAsync(Guid id, CancellationToken ct)
    {
        Require(true);
        var view = await work.GetAsync(id, false, ct);
        if (view.Order.Archived || view.Next?.Key != Stage || !view.History.Any(row => row.Stage == "inspecoes" && !row.Held))
            throw new InvalidData("Selecione uma ordem inspecionada que esteja na etapa de orçamento.");
        var collected = await work.WorkshopAsync(id, ct);
        if (collected is not null && (collected.BatchedOn is null || collected.Items.Count == 0 || collected.Items.Any(item => item.Inspection is null)))
            throw new InvalidData("Registre o lote e a inspeção dos extintores antes de preparar o orçamento.");
        return new(id, view.Order.Number, view.Client, collected?.BatchNumber ?? "", collected?.Items ?? [],
            await work.ScheduledRechargePriceAsync(id, ct) ?? view.WorkshopOpening?.EstimatedAmount);
    }

    public async Task<WorkshopQuoteRow?> ForOrderAsync(Guid id, CancellationToken ct)
    {
        Require();
        var quote = await Visible.AsNoTracking().Where(row => row.OrderId == id).OrderByDescending(row => row.Revision).FirstOrDefaultAsync(ct);
        return quote is null ? null : View(quote);
    }

    public async Task<DateOnly> SuggestedValidityAsync(CancellationToken ct)
    {
        Require(manage: true);
        var defaults = await WorkshopCommercialSettings.ReadAsync(db, access, ct);
        return WorkshopPayables.Today.AddDays(defaults.ValidityDays);
    }

    public async Task<Guid> SaveAsync(Guid? id, WorkshopQuoteInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (!id.HasValue && input.Operation == Guid.Empty) throw new InvalidData("Identifique o envio do orçamento.");
        var stamp = AccessService.Hash(JsonSerializer.Serialize(input));
        if (!id.HasValue && await Scoped.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct) is { } replay)
        {
            if (replay.Submission != stamp || replay.CreatedActorId != access.User.Id)
                throw new ConcurrentEdit("Este envio já criou outro orçamento.");
            return replay.Id;
        }
        var source = await SourceAsync(input.Order, ct);
        var latest = await Scoped.AsNoTracking().Where(row => row.OrderId == source.Order).OrderByDescending(row => row.Revision).FirstOrDefaultAsync(ct);
        if (!id.HasValue && latest is not null && latest.Status != Rejected)
            throw new InvalidData("Abra o orçamento atual desta ordem para continuar.");
        var quote = id.HasValue ? await FindAsync(id.Value, input.Version, Draft, ct) : new WorkshopQuote
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, OrderId = input.Order, OperationId = input.Operation,
            Submission = stamp, Revision = (latest?.Revision ?? 0) + 1, Created = DateTimeOffset.UtcNow, CreatedActorId = access.User.Id,
            CreatedBy = access.User.Name
        };
        if (quote.OrderId != input.Order) throw new InvalidData("Mantenha a ordem de origem do orçamento.");
        var today = WorkshopPayables.Today;
        var validity = input.ValidUntil;
        if (!id.HasValue)
        {
            var defaults = await WorkshopCommercialSettings.ReadAsync(db, access, ct);
            quote.ContactEmail = defaults.Contacts?.QuoteEmail;
            validity ??= today.AddDays(defaults.ValidityDays);
        }
        if (validity is not DateOnly day || day < today || day.Year >= 9999)
            throw new InvalidData("Informe uma validade a partir de hoje.");
        var origin = id ?? latest?.Id;
        var priorLines = ScopedLines.Where(row => row.QuoteId == origin);
        if (!id.HasValue) priorLines = priorLines.AsNoTracking();
        var previous = origin.HasValue ? await priorLines.ToArrayAsync(ct) : [];
        var items = await PrepareItemsAsync(quote, source, input.Items, previous, ct);
        if (id.HasValue)
        {
            db.WorkshopQuoteLines.RemoveRange(previous);
            await db.SaveChangesAsync(ct);
            quote.Version++;
        }
        else db.WorkshopQuotes.Add(quote);
        quote.ValidUntil = day;
        quote.Client = source.Client;
        quote.OrderCode = source.Code;
        quote.BatchCode = source.Batch;
        quote.Total = items.Sum(row => row.Amount);
        db.WorkshopQuoteLines.AddRange(items);
        await AuditAsync(quote.Id, id.HasValue ? "editar" : "criar", ct);
        return quote.Id;
    }

    public async Task PresentAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var quote = await FindAsync(id, version, Draft, ct);
        await ValidateSourceAsync(quote, true, ct);
        quote.Status = Waiting;
        quote.Presented = DateTimeOffset.UtcNow;
        quote.Presenter = access.User.Name;
        quote.Version++;
        await AuditAsync(id, "apresentar", ct);
    }

    public async Task DecideAsync(Guid id, WorkshopQuoteDecision input, CancellationToken ct)
    {
        await LockAsync(ct);
        var quote = await FindAsync(id, input.Version, Waiting, ct);
        var name = CompanyService.Text(input.Respondent, "Pessoa que respondeu", 150);
        var method = CompanyService.Text(input.Method, "Forma de aprovação", 25);
        if (!Methods.Contains(method)) throw new InvalidData("Selecione como a resposta foi recebida.");
        var note = CompanyService.Text(input.Note, "Observação ou motivo", 500, !input.Approved);
        await ValidateSourceAsync(quote, input.Approved, ct);
        quote.Status = input.Approved ? Approved : Rejected;
        quote.Decided = DateTimeOffset.UtcNow;
        quote.Reviewer = access.User.Name;
        quote.Respondent = name;
        quote.Method = method;
        quote.Note = note;
        quote.Version++;
        await AuditAsync(id, input.Approved ? "aprovar" : "reprovar", ct);
    }

    public async Task<(byte[] Content, string Name)> DocumentAsync(Guid id, CancellationToken ct)
    {
        var detail = await DetailAsync(id, ct);
        var quote = detail.Quote;
        var br = CultureInfo.GetCultureInfo("pt-BR");
        var lines = new List<string> { $"{access.Unit.Company} · {access.Unit.Branch}", $"{quote.Code} · Revisão {quote.Revision} · {quote.Status}",
            $"Ordem {quote.OrderCode} · Cliente {quote.Client}", $"Validade {quote.ValidUntil:dd/MM/yyyy}" };
        if (quote.Batch.Length > 0) lines.Add($"Lote {quote.Batch}");
        if (detail.ContactEmail is { } email) lines.Add($"E-mail para orçamentos: {email}");
        lines.AddRange(detail.Items.Select(row => $"{row.Serial} {row.Service} · {row.Description} · {row.Amount.ToString("C", br)}"));
        lines.Add($"Total: {quote.Total.ToString("C", br)}");
        if (detail.Decided.HasValue)
        {
            lines.Add($"Resposta registrada por {detail.Reviewer} · {detail.Respondent} · {detail.Method}");
            if (detail.Note.Length > 0) lines.Add(detail.Note);
        }
        await AuditAsync(id, "pdf", ct);
        var brand = await WorkshopCompanyAccount.DocumentBrandAsync(db, access.CompanyId, access.Unit.Company, ct);
        return (PdfReport.Create("Orçamento de oficina", lines, brand: brand), $"{quote.Code}.pdf");
    }

    private async Task ValidateSourceAsync(WorkshopQuote quote, bool checkExpiry, CancellationToken ct)
    {
        var source = await SourceAsync(quote.OrderId, ct);
        if (checkExpiry && quote.ValidUntil < WorkshopPayables.Today)
            throw new InvalidData("A validade do orçamento expirou.");
        var lines = await ScopedLines.AsNoTracking().Where(row => row.QuoteId == quote.Id && row.AssetId != null).ToDictionaryAsync(row => row.AssetId!.Value, ct);
        if (source.Items.Count != lines.Count || source.Items.Any(item => !lines.TryGetValue(item.AssetId, out var line)
            || line.InspectionEventId != item.Inspection!.EventId))
            throw new InvalidData("A inspeção da ordem mudou. Revise os itens antes de prosseguir.");
    }

    private async Task<WorkshopQuoteLine[]> PrepareItemsAsync(WorkshopQuote quote, WorkshopQuoteSource source, IReadOnlyList<WorkshopQuoteLineInput>? input,
        WorkshopQuoteLine[] previous, CancellationToken ct)
    {
        if (input is not { Count: >= 1 and <= 60 } || input.Any(row => row is null))
            throw new InvalidData("Informe de um a 60 itens do orçamento.");
        if (source.Items.Count == 0 && (input.Count != 1 || input[0].Asset.HasValue))
            throw new InvalidData("Informe o serviço da ordem em um item sem número de série.");
        var listed = input.Select(row => row.Asset).ToArray();
        if (source.Items.Count > 0 && (listed.Length != source.Items.Count || listed.Distinct().Count() != listed.Length
            || source.Items.Any(item => !listed.Contains(item.AssetId))))
            throw new InvalidData("Informe o serviço de cada extintor inspecionado do lote, uma única vez.");
        var inventory = source.Items.ToDictionary(row => row.AssetId);
        var catalog = await WorkshopServiceCatalog.SelectedAsync(db, access.CompanyId, access.BranchId, input.Select(row => row.CatalogServiceId), ct);
        var rows = input.Select((item, index) =>
        {
            var equipment = item.Asset is Guid asset ? inventory[asset] : null;
            var service = CompanyService.Text(item.Service, "Tipo de serviço", 25, false);
            var description = item.Description;
            WorkshopCatalogSnapshot? snapshot = null;
            decimal? defaultPrice = null;
            if (item.CatalogServiceId is Guid serviceId)
            {
                var printed = previous.SingleOrDefault(row => row.AssetId == item.Asset && row.CatalogServiceId == serviceId);
                string kind;
                if (printed is not null)
                {
                    kind = printed.Service;
                    snapshot = new(serviceId, printed.CatalogName!, printed.CatalogTaxCode, printed.CatalogIssRate);
                    defaultPrice = printed.Amount;
                }
                else
                {
                    if (!catalog.TryGetValue(serviceId, out var registered))
                        throw new InvalidData($"Item {index + 1}. Escolha um serviço ativo da filial.");
                    kind = registered.Kind;
                    snapshot = new(serviceId, registered.Name, registered.TaxCode, registered.IssRate);
                    defaultPrice = registered.DefaultPrice;
                }
                if (service.Length > 0 && service != kind)
                    throw new InvalidData($"Item {index + 1}. Selecione um tipo compatível com o serviço do catálogo.");
                service = kind;
                if (string.IsNullOrWhiteSpace(description)) description = snapshot.Name;
            }
            if (equipment is not null && (!Services.Contains(service) || service == NoIntervention && equipment.Inspection!.Result != "Aprovado"))
                throw new InvalidData($"Confira o serviço e o resultado da inspeção do extintor {equipment.Serial}.");
            var amount = string.IsNullOrWhiteSpace(item.Amount) && defaultPrice.HasValue ? defaultPrice.Value
                : WaterPricing.Money(item.Amount, $"Valor do item {index + 1}");
            return new WorkshopQuoteLine
            {
                CompanyId = quote.CompanyId, BranchId = quote.BranchId, QuoteId = quote.Id, OrderId = source.Order, Number = index + 1,
                AssetId = equipment?.AssetId, InspectionEventId = equipment?.Inspection?.EventId, Serial = equipment?.Serial ?? "",
                InspectionResult = equipment?.Inspection?.Result ?? "", Service = service,
                Description = CompanyService.Text(description, $"Serviço ou item {index + 1}", 500), Amount = amount,
                CatalogServiceId = snapshot?.Id, CatalogName = snapshot?.Name, CatalogTaxCode = snapshot?.TaxCode, CatalogIssRate = snapshot?.IssRate
            };
        }).ToArray();
        if (rows.Sum(row => row.Amount) > Maximum) throw new InvalidData("O valor total está acima do limite do orçamento.");
        return rows;
    }

    private async Task<WorkshopQuote> FindAsync(Guid id, int version, string status, CancellationToken ct)
    {
        var quote = await Scoped.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (quote.Version != version) throw new ConcurrentEdit();
        if (quote.Status != status) throw new InvalidData($"O orçamento precisa estar na situação {status}.");
        return quote;
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, "oficina.orcamento_" + action);
        await db.SaveChangesAsync(ct);
    }

    internal static string Code(ushort sequence) => RecordCode.Format(sequence, Prefix);
    private static WorkshopQuoteRow View(WorkshopQuote row) => new(row.Id, Code(row.SequenceNumber), row.OrderId, row.OrderCode, row.Client,
        row.BatchCode, row.Revision, row.ValidUntil, row.Total, row.Status, row.Version, row.AppliedEventId.HasValue);
}
