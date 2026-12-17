using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarProposalItemInput(Guid Item, decimal Quantity, decimal? UnitCost);
public sealed record SolarProposalInput(Guid Operation, Guid Order, Guid? BasedOn, string? Title, decimal Margin, DateOnly? ValidUntil,
    string? Payment, Guid? Template, SolarProposalItemInput[]? Items, int Version = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CommercialNotes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Terms = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? Seller = null);
public sealed record SolarProposalEquipment(Guid Id, string Code, int Revision, string Name, string Manufacturer, string Model);
public sealed record SolarProposalBasis(Guid Order, string OrderCode, string OrderTitle, string Client, string Unit,
    SolarStageSizing Sizing, SolarStageLayout Layout, SolarStageComparison? Comparison, SolarProposalEquipment ModuleSpec,
    SolarProposalEquipment InverterSpec, Guid? DefaultTemplate)
{
    public Guid Module => ModuleSpec.Id;
    public Guid Inverter => InverterSpec.Id;
}
public sealed record SolarProposalTemplate(Guid Id, string Name, int Number, string Heading, string Body, bool Commercial = false);
public sealed record SolarProposalLine(Guid Item, string Code, int Revision, string Category, string Name, string Manufacturer, string Model,
    decimal Quantity, decimal UnitCost, decimal SellingTotal);
public sealed record SolarProposalSnapshot(SolarProposalBasis Basis, decimal Margin, string Payment, SolarProposalTemplate? Template,
    IReadOnlyList<SolarProposalLine> Items, decimal SubtotalCost, decimal Total, DateOnly? ValidUntil = null,
    string? CommercialNotes = null, string? Terms = null, bool MarkExpired = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SolarProposalSeller? Seller = null);
public sealed record SolarStageProposal(Guid Id, string Code, int Revision, string Title, DateOnly ValidUntil, decimal Total, bool Registered, bool Accepted);
public sealed record SolarProposalHistory(Guid Id, int Number, string Title, decimal Total, DateOnly ValidUntil, DateTimeOffset? Published,
    Guid? Registered, Guid? Accepted, bool Active, bool Expired = false);
public sealed record SolarProposalView(Guid Id, Guid Proposal, Guid Order, ushort Sequence, int Number, int Version, string Title,
    DateOnly ValidUntil, decimal Total, DateTimeOffset? Published, Guid? Registered, Guid? Accepted, bool Active, SolarProposalSnapshot Snapshot,
    bool Current, IReadOnlyList<SolarProposalHistory> History)
{
    public string Code => RecordCode.Format(Sequence, "PS");
    public string Status => !Active ? "Arquivada" : Accepted.HasValue ? "Aceita" : Published is null ? "Rascunho"
        : !Current ? "Substituída" : Snapshot.MarkExpired && ValidUntil < SolarEngineering.Today ? "Expirada"
        : Registered.HasValue ? "Registrada na operação" : "Publicada";
}

public sealed partial class SolarEngineering
{
    public const int ProposalItemsLimit = 20;
    private static readonly CultureInfo ProposalCulture = CultureInfo.GetCultureInfo("pt-BR");
    private IQueryable<SolarProposal> Proposals => Within(db.SolarProposals);
    private IQueryable<SolarProposalRevision> ProposalRevisions => Within(db.SolarProposalRevisions);

    internal static IQueryable<SolarProposalRevision> PublishedProposals(TonniDb db, WorkOrder order) =>
        db.SolarProposalRevisions.Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id && row.Active && row.PublishedAt != null);

    internal static SolarProposalSnapshot ReadProposalSnapshot(string json) => JsonSerializer.Deserialize<SolarProposalSnapshot>(json)!;

    private async Task<WorkView?> ProposalPreparationAsync(Guid order, CancellationToken ct)
    {
        var view = await work.GetAsync(order, false, ct);
        if (view.Order.Archived || view.Order.Closed.HasValue || view.SolarSource?.Layout is null || view.SolarSource.Sizing is null
            || !view.History.Any(eventRow => eventRow.Stage == "dimensionamento" && !eventRow.Held)
            || view.Approvals?.Any(item => item.Pending) == true || view.Next?.Key is not ("propostas" or "aceite")
            || view.History.Any(item => item.Stage == "aceite" && !item.Held))
            return null;
        return view;
    }

    public async Task<bool> CanPrepareProposalAsync(Guid order, CancellationToken ct)
    {
        RequireComparison();
        return await ProposalPreparationAsync(order, ct) is not null;
    }

    public async Task<IReadOnlyList<SolarEngineeringOption>> ProposalOrdersAsync(CancellationToken ct)
    {
        RequireComparison();
        var eligible = await (from order in VisibleOrders
                              join layout in Within(db.SolarLayouts).AsNoTracking() on order.Id equals layout.OrderId
                              where !order.Archived && order.Closed == null && layout.Active && layout.Selected && layout.ApprovedAt != null
                                && !Proposals.Any(row => row.OrderId == order.Id)
                                && !db.WorkEvents.Any(row => row.OrderId == order.Id && row.CompanyId == Company && row.BranchId == Branch
                                    && row.Stage == "aceite" && !row.Held)
                              orderby order.Created descending
                              select new { order.Id, order.Title, order.SequenceNumber }).ToListAsync(ct);
        return eligible.Select(row => new SolarEngineeringOption(row.Id, $"{RecordCode.Format(row.SequenceNumber, "OP")} · {row.Title}")).ToArray();
    }

    public async Task<SolarProposalBasis> ProposalBasisAsync(Guid order, CancellationToken ct)
    {
        RequireComparison();
        var view = await ProposalPreparationAsync(order, ct) ??
            throw new InvalidData("Use uma operação em proposta ou aceite, com dimensionamento registrado e arranjo aprovado.");
        var source = view.SolarSource!;
        var sizing = source.Sizing!;
        var layout = source.Layout!;
        var designJson = await Within(db.SolarSizingScenarios).AsNoTracking().Where(row => row.Id == sizing.Id && row.OrderId == order)
            .Select(row => row.Snapshot).SingleAsync(ct);
        var arrangementJson = await Within(db.SolarLayouts).AsNoTracking().Where(row => row.Id == layout.Id && row.OrderId == order)
            .Select(row => row.Snapshot).SingleAsync(ct);
        var module = JsonSerializer.Deserialize<SolarSizingSnapshot>(designJson)!.Module;
        var arrangement = JsonSerializer.Deserialize<SolarLayoutSnapshot>(arrangementJson)!;
        var configured = view.StageDocumentRevisions?.GetValueOrDefault("propostas") ?? Guid.Empty;
        return new(order, view.Order.Number, view.Order.Title, view.Client, source.Snapshot.Code, sizing, layout, source.Comparison,
            new(module.Id, module.Code, module.Version, module.Name, module.Manufacturer, module.Model),
            new(arrangement.Inverter, arrangement.InverterCode, arrangement.InverterRevision, arrangement.InverterName, arrangement.Manufacturer, arrangement.Model),
            configured == Guid.Empty ? null : configured);
    }

    private IQueryable<DocumentRevision> ProposalTemplates(bool choices, Guid? current = null) =>
        from revision in db.DocumentRevisions.AsNoTracking()
        join template in db.DocumentTemplates.AsNoTracking() on revision.TemplateId equals template.Id
        where revision.CompanyId == Company && template.CompanyId == Company && template.Kind == "Proposta"
            && (!choices || revision.Id == current || template.Active && revision.Number == template.Published)
        select revision;

    public async Task<IReadOnlyList<SolarEngineeringOption>> ProposalTemplatesAsync(Guid? current, CancellationToken ct)
    {
        RequireComparison();
        var rows = await ProposalTemplates(choices: true, current).OrderBy(row => row.Name).ThenBy(row => row.Number)
            .Select(row => new { row.Id, row.Name, row.Number }).ToListAsync(ct);
        var commercial = await PublishedCommercial(db, Company, Branch, ProposalModel, current).OrderBy(row => row.Name).ThenBy(row => row.Number)
            .Select(row => new { row.Id, row.Name, row.Number }).ToListAsync(ct);
        return rows.Concat(commercial).Select(row => new SolarEngineeringOption(row.Id, $"{row.Name} · revisão {row.Number}")).ToArray();
    }

    public async Task<IReadOnlyList<SolarCatalogView>> ProposalItemsAsync(SolarProposalBasis basis, CancellationToken ct)
    {
        RequireComparison();
        return await Items().Where(row => row.Id == basis.Module || row.Id == basis.Inverter || row.Active && (row.Category == Structure || row.Category == Service))
            .OrderBy(row => row.Category).ThenBy(row => row.Name).ToListAsync(ct);
    }

    private sealed class ProposalRow
    {
        public required SolarProposalRevision Revision { get; init; }
        public ushort Sequence { get; init; }
        public required string OrderTitle { get; init; }
        public bool Current { get; init; }
    }

    private IQueryable<ProposalRow> ProposalRows() =>
        from revision in ProposalRevisions.AsNoTracking()
        join proposal in Proposals.AsNoTracking() on revision.ProposalId equals proposal.Id
        join order in VisibleOrders on revision.OrderId equals order.Id
        select new ProposalRow { Revision = revision, Sequence = proposal.Number, OrderTitle = order.Title,
            Current = !ProposalRevisions.Any(row => row.OrderId == revision.OrderId && row.Active && row.PublishedAt != null && row.Number > revision.Number) };

    private static SolarProposalView View(ProposalRow found, IReadOnlyList<SolarProposalHistory>? history = null)
    {
        var row = found.Revision;
        return new(row.Id, row.ProposalId, row.OrderId, found.Sequence, row.Number, row.Version, row.Title, row.ValidUntil, row.Total,
            row.PublishedAt, row.RegisteredEventId, row.AcceptedEventId, row.Active, ReadProposalSnapshot(row.Snapshot), found.Current, history ?? []);
    }

    public async Task<SolarProposalView> ReadProposalAsync(Guid id, CancellationToken ct)
    {
        RequireComparison();
        var row = await ProposalRows().SingleOrDefaultAsync(item => item.Revision.Id == id, ct) ?? throw new MissingRecord();
        var revisions = await ProposalRevisions.AsNoTracking().Where(item => item.ProposalId == row.Revision.ProposalId)
            .OrderByDescending(item => item.Number).ToArrayAsync(ct);
        var current = revisions.FirstOrDefault(item => item.Active && item.PublishedAt.HasValue);
        var history = revisions.Select(item => new SolarProposalHistory(item.Id, item.Number, item.Title, item.Total, item.ValidUntil,
            item.PublishedAt, item.RegisteredEventId, item.AcceptedEventId, item.Active,
            current?.Id == item.Id && item.AcceptedEventId is null && item.ValidUntil < Today && ReadProposalSnapshot(item.Snapshot).MarkExpired)).ToArray();
        return View(row, history);
    }

    public async Task<SolarPage<SolarProposalView>> ListProposalsAsync(Guid? order, string? search, bool archived, int page, CancellationToken ct)
    {
        RequireComparison();
        if (order.HasValue && !await VisibleOrders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
        var rows = ProposalRows().Where(row => row.Revision.Active != archived);
        if (order.HasValue) rows = rows.Where(row => row.Revision.OrderId == order);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, "PS");
            rows = rows.Where(row => row.Sequence == number || row.Revision.Title.Contains(term) || row.OrderTitle.Contains(term));
        }
        var result = await PageAsync(rows.OrderByDescending(row => row.Sequence).ThenByDescending(row => row.Revision.Number), page, ct);
        return new(result.Rows.Select(row => View(row)).ToArray(), result.More);
    }

    private static SolarProposalInput ProposalInputs(Guid? id, SolarProposalInput input)
    {
        if (input.ValidUntil is { Year: < 2000 or > 2100 }) throw new InvalidData("Informe uma data de validade válida.");
        if (input.Items is not { Length: >= 2 and <= ProposalItemsLimit } || input.Items.Any(line => line is null || line.Item == Guid.Empty)
            || input.Items.Select(line => line.Item).Distinct().Count() != input.Items.Length)
            throw new InvalidData("Informe os equipamentos e até 20 itens diferentes do catálogo.");
        return input with
        {
            Operation = Key(id ?? input.Operation),
            Title = CompanyService.Text(input.Title, "Título da proposta", 120),
            Payment = CompanyService.Text(input.Payment, "Condições de pagamento", 2000),
            CommercialNotes = input.CommercialNotes is null ? null : CompanyService.Text(input.CommercialNotes, "Observações e condições comerciais", 2000, false),
            Terms = input.Terms is null ? null : CompanyService.Text(input.Terms, "Termos", 3000, false),
            Margin = Measure(input.Margin, 0, 90, 2, "a margem"),
            Items = input.Items.Select(line => line with
            {
                Quantity = Measure(line.Quantity, .001m, 1_000_000m, 3, "a quantidade"),
                UnitCost = line.UnitCost.HasValue ? Measure(line.UnitCost, 0, 999_999_999m, 2, "o custo unitário") : null
            }).ToArray()
        };
    }

    private async Task<SolarProposalSnapshot> PriceProposalAsync(SolarProposalBasis basis, SolarProposalInput input,
        SolarProposalRevision? retained, CancellationToken ct)
    {
        var defaults = await ReadProposalDefaultsAsync(ct);
        var prior = retained is null ? null : ReadProposalSnapshot(retained.Snapshot);
        var validUntil = input.ValidUntil ?? (retained is not null && retained.ValidUntil >= Today
            ? retained.ValidUntil : defaults.SuggestedValidity());
        if (validUntil < Today || validUntil.Year > 2100) throw new InvalidData("Informe validade a partir de hoje, até 2100.");
        if (input.Items!.SingleOrDefault(item => item.Item == basis.Module)?.Quantity != basis.Layout.Modules
            || input.Items!.SingleOrDefault(item => item.Item == basis.Inverter)?.Quantity != basis.Layout.InverterCount)
            throw new InvalidData("Use o módulo e o inversor nas quantidades do arranjo técnico aprovado.");
        var ids = input.Items!.Select(row => row.Item).ToArray();
        var catalog = await Items().Where(row => ids.Contains(row.Id) && (row.Active || row.Id == basis.Module || row.Id == basis.Inverter))
            .ToDictionaryAsync(row => row.Id, ct);
        var result = new List<SolarProposalLine>(ids.Length);
        foreach (var data in input.Items!)
        {
            if (!catalog.TryGetValue(data.Item, out var item) || item.Id != basis.Module && item.Id != basis.Inverter
                && item.Category is not (Structure or Service))
                throw new InvalidData("Selecione os equipamentos do arranjo, estruturas ou serviços ativos no catálogo da filial.");
            var cost = data.UnitCost ?? item.Price ?? throw new InvalidData($"Informe o custo unitário de {item.Name}.");
            var value = decimal.Round(data.Quantity * cost / (1 - input.Margin / 100), 2, MidpointRounding.AwayFromZero);
            var fixedEquipment = item.Id == basis.Module ? basis.ModuleSpec : item.Id == basis.Inverter ? basis.InverterSpec : null;
            var category = item.Id == basis.Module ? Module : item.Id == basis.Inverter ? Inverter : item.Category;
            result.Add(new(item.Id, item.Code, fixedEquipment?.Revision ?? item.Version, category, fixedEquipment?.Name ?? item.Name,
                fixedEquipment?.Manufacturer ?? item.Manufacturer, fixedEquipment?.Model ?? item.Model, data.Quantity, cost, value));
        }
        var total = result.Sum(row => row.SellingTotal);
        if (total is <= 0 or > 999_999_999_999m) throw new InvalidData("O total da proposta deve ser positivo e de até R$ 999.999.999.999,00.");
        SolarProposalTemplate? template = null;
        var defaultTemplate = prior is not null ? prior.Template?.Id : defaults.Template ?? basis.DefaultTemplate;
        if ((input.Template ?? defaultTemplate) is Guid picked && picked != Guid.Empty)
            template = await PublishedCommercial(db, Company, Branch, ProposalModel, defaultTemplate).Where(row => row.Id == picked)
                .Select(row => new SolarProposalTemplate(row.Id, row.Name, row.Number, row.Name, row.Body, true)).SingleOrDefaultAsync(ct)
                ?? await ProposalTemplates(choices: false).Where(row => row.Id == picked)
                    .Select(row => new SolarProposalTemplate(row.Id, row.Name, row.Number, row.Heading, row.Body, false)).SingleOrDefaultAsync(ct)
                ?? throw new InvalidData("Escolha uma revisão publicada de um modelo de proposta da empresa.");
        var seller = await ProposalSellerAsync(input, prior, ct);
        return new(basis, input.Margin, input.Payment!, template, result,
            decimal.Round(result.Sum(row => row.Quantity * row.UnitCost), 2, MidpointRounding.AwayFromZero), total, validUntil,
            input.CommercialNotes ?? (prior is null ? defaults.CommercialNotes : prior.CommercialNotes),
            input.Terms ?? (prior is null ? defaults.Terms : prior.Terms), prior?.MarkExpired ?? defaults.MarkExpired, seller);
    }

    private static void CheckProposalDraft(SolarProposalRevision row, SolarProposalInput input)
    {
        CheckVersion(row.Version, input.Version);
        if (!row.Active || row.PublishedAt.HasValue || row.OrderId != input.Order)
            throw new InvalidData("Edite uma revisão em rascunho mantendo a operação de origem.");
    }

    public async Task<SolarProposalSnapshot> PreviewProposalAsync(Guid? id, SolarProposalInput input, CancellationToken ct)
    {
        RequireComparison();
        var clean = ProposalInputs(id, input);
        SolarProposalRevision? existing = null;
        if (id.HasValue)
        {
            var current = await ProposalRows().SingleOrDefaultAsync(row => row.Revision.Id == id.Value, ct) ?? throw new MissingRecord();
            CheckProposalDraft(current.Revision, clean);
            existing = current.Revision;
        }
        var prior = existing ?? await PriorProposalAsync(clean, ct);
        return await PriceProposalAsync(await ProposalBasisAsync(clean.Order, ct), clean, prior, ct);
    }

    private Task<SolarProposalRevision?> PriorProposalAsync(SolarProposalInput input, CancellationToken ct) =>
        input.BasedOn is Guid source
            ? ProposalRevisions.AsNoTracking().SingleOrDefaultAsync(row => row.Id == source && row.OrderId == input.Order && row.PublishedAt != null, ct)
            : Task.FromResult<SolarProposalRevision?>(null);

    public async Task<Guid> SaveProposalAsync(Guid? id, SolarProposalInput input, CancellationToken ct)
    {
        RequireComparison();
        await LockAsync(ct);
        if (!await VisibleOrders.AnyAsync(row => row.Id == input.Order, ct)) throw new MissingRecord();
        var key = Key(id ?? input.Operation);
        var existing = await ProposalRows().SingleOrDefaultAsync(row => row.Revision.Id == key, ct);
        if (id.HasValue && existing is null) throw new MissingRecord();
        var clean = ProposalInputs(id, input);
        var hash = Fingerprint(clean);
        if (existing is not null && !id.HasValue) return Replay(key, hash, existing.Revision.CreateHash);
        if (existing is not null) CheckProposalDraft(existing.Revision, clean);
        var proposal = await Proposals.SingleOrDefaultAsync(row => row.OrderId == clean.Order, ct);
        if (existing is null && proposal is not null)
        {
            var latest = await ProposalRevisions.AsNoTracking().Where(row => row.ProposalId == proposal.Id && row.PublishedAt != null)
                .OrderByDescending(row => row.Number).Select(row => (Guid?)row.Id).FirstOrDefaultAsync(ct);
            if (await ProposalRevisions.AnyAsync(row => row.ProposalId == proposal.Id && row.Active && row.PublishedAt == null, ct))
                throw new InvalidData("Conclua ou arquive o rascunho atual antes de criar uma nova revisão.");
            if (latest != clean.BasedOn) throw new ConcurrentEdit("Abra a revisão publicada mais recente para preparar uma nova versão.");
        }
        else if (proposal is null && clean.BasedOn.HasValue) throw new MissingRecord();
        var prior = existing?.Revision ?? await PriorProposalAsync(clean, ct);
        var snapshot = await PriceProposalAsync(await ProposalBasisAsync(clean.Order, ct), clean, prior, ct);
        if (proposal is null)
        {
            proposal = new() { Id = key, CompanyId = Company, BranchId = Branch, OrderId = clean.Order };
            db.SolarProposals.Add(proposal);
        }
        SolarProposalRevision revision;
        if (existing is null)
        {
            var next = (await ProposalRevisions.Where(row => row.ProposalId == proposal.Id).MaxAsync(row => (int?)row.Number, ct) ?? 0) + 1;
            revision = new() { Id = key, CompanyId = Company, BranchId = Branch, ProposalId = proposal.Id, OrderId = clean.Order,
                Number = next, CreateHash = hash };
            db.SolarProposalRevisions.Add(revision);
        }
        else
        {
            revision = await ProposalRevisions.SingleAsync(row => row.Id == key, ct);
            revision.Version++;
        }
        revision.Title = clean.Title!;
        revision.ValidUntil = snapshot.ValidUntil!.Value;
        revision.Total = snapshot.Total;
        revision.Snapshot = JsonSerializer.Serialize(snapshot);
        audit.Log(key, id.HasValue ? "solar.proposta_editar" : "solar.proposta_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task UpdateProposalAsync(Guid id, int version, string action, CancellationToken ct)
    {
        RequireComparison();
        await LockAsync(ct);
        var current = await ReadProposalAsync(id, ct);
        var revision = await ProposalRevisions.SingleAsync(row => row.Id == id, ct);
        if (action == "publicar" && revision.PublishedAt.HasValue && revision.Version >= version) return;
        CheckVersion(revision.Version, version);
        if (revision.PublishedAt.HasValue) throw new InvalidData("Crie uma nova revisão para alterar uma proposta publicada.");
        switch (action)
        {
            case "publicar" when revision.Active:
                if (!current.Current) throw new InvalidData("Crie uma revisão a partir da proposta publicada mais recente.");
                if (revision.ValidUntil < Today) throw new InvalidData("Atualize a validade antes de publicar.");
                var basis = await ProposalBasisAsync(revision.OrderId, ct);
                if (basis != current.Snapshot.Basis) throw new ConcurrentEdit("A origem técnica ou comercial mudou. Edite e revise a proposta.");
                await work.PrepareSolarProposalRegistrationAsync(revision.OrderId, ct);
                revision.PublishedAt = DateTimeOffset.UtcNow;
                break;
            case "arquivar" when revision.Active: revision.Active = false; break;
            case "restaurar" when !revision.Active:
                if (!current.Current || await ProposalRevisions.AnyAsync(row => row.ProposalId == revision.ProposalId && row.Active && row.PublishedAt == null, ct))
                    throw new InvalidData("Restaure somente um rascunho da revisão atual.");
                revision.Active = true;
                break;
            default: throw new InvalidData("A ação não está disponível para esta revisão.");
        }
        revision.Version++;
        audit.Log(id, "solar.proposta_" + action);
        await db.SaveChangesAsync(ct);
    }

    public async Task<SolarProposalView> CompareProposalAsync(Guid id, Guid target, CancellationToken ct)
    {
        var selected = await ReadProposalAsync(id, ct);
        var other = await ReadProposalAsync(target, ct);
        if (selected.Proposal != other.Proposal || id == target) throw new MissingRecord();
        return other;
    }

    internal static IEnumerable<string> PublicProposalLines(string code, int revision, string title, DateOnly validUntil, SolarProposalSnapshot snapshot)
    {
        yield return $"{code} · revisão {revision} · {title}";
        yield return $"Aceite até {validUntil:dd/MM/yyyy}";
        yield return $"Cliente: {snapshot.Basis.Client} · Unidade: {snapshot.Basis.Unit}";
        if (snapshot.Seller is { } seller)
            yield return "Responsável comercial: " + seller.Name + (seller.JobTitle is null ? "" : " · " + seller.JobTitle);
        yield return $"Cenário {snapshot.Basis.Sizing.Code} · revisão {snapshot.Basis.Sizing.Version} · {snapshot.Basis.Sizing.PowerKwp.ToString("0.###", ProposalCulture)} kWp";
        yield return $"Arranjo {snapshot.Basis.Layout.Reference}";
        if (snapshot.Basis.Comparison is { } comparison)
            yield return $"Comparativo {comparison.Code} · revisão {comparison.Version} · cenário {comparison.Scenario} · horizonte {comparison.Years} anos";
        yield return "";
        foreach (var item in snapshot.Items)
        {
            var description = string.Join(" · ", new[] { item.Name, item.Manufacturer, item.Model }.Where(text => text.Length > 0));
            yield return $"{item.Code} · {description} × {item.Quantity.ToString("0.###", ProposalCulture)} · {item.SellingTotal.ToString("C", ProposalCulture)}";
        }
        yield return $"Investimento total: {snapshot.Total.ToString("C", ProposalCulture)}";
        yield return "Condições de pagamento";
        yield return snapshot.Payment;
        if (!string.IsNullOrWhiteSpace(snapshot.CommercialNotes))
        {
            yield return "Observações e condições comerciais";
            yield return snapshot.CommercialNotes;
        }
        if (!string.IsNullOrWhiteSpace(snapshot.Terms))
        {
            yield return "Termos da proposta";
            yield return snapshot.Terms;
        }
    }

    public async Task<SolarFile> ProposalPreviewPdfAsync(Guid id, CancellationToken ct)
    {
        var row = await ReadProposalAsync(id, ct);
        var data = row.Snapshot;
        var title = "Proposta fotovoltaica";
        var lines = new List<string> { "Prévia para conferência", $"{access.Unit.Company} · {access.Unit.Branch}" };
        if (data.Template is { } model)
        {
            var fields = new Dictionary<string, string>
            {
                ["segmento"] = product.Name, ["empresa"] = access.Unit.Company, ["filial"] = access.Unit.Branch, ["cliente"] = data.Basis.Client,
                ["ordem"] = data.Basis.OrderTitle, ["protocolo"] = data.Basis.OrderCode, ["etapa"] = "Proposta"
            };
            AddProposalSellerFields(fields, data.Seller);
            var text = DocumentTemplates.Render(new(model.Name, model.Heading, model.Body), fields);
            title = text.Heading;
            lines.Add($"{model.Name} · revisão {model.Number}");
            lines.Add(text.Body);
        }
        lines.AddRange(PublicProposalLines(row.Code, row.Number, row.Title, row.ValidUntil, data));
        audit.Log(id, "solar.proposta_previa_pdf");
        await db.SaveChangesAsync(ct);
        return new($"{row.Code}-rev{row.Number}-previa.pdf", "application/pdf", PdfReport.Create(title, lines));
    }
}
