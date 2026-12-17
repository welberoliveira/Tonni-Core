using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalQuoteInput(Guid Operation, Guid Client, Guid? Order, string? Title, string? Site, DateOnly? From,
    DateOnly? Until, Guid[]? Assets, string? Freight, string? DiscountMode, string? Discount, bool Invoice, string? Notes, int Version = 0,
    string? PricingProof = null);
public sealed record RentalQuoteLine(Guid Asset, string Code, string Name, Guid Rate, string RateCode, int RateVersion, DateOnly RateStarts, RentalRateTotal Price);
public sealed record RentalQuoteSnapshot(IReadOnlyList<RentalQuoteLine> Lines, decimal Subtotal, decimal SuggestedFreight, decimal? FreightOverride,
    decimal Freight, string DiscountMode, decimal DiscountValue, decimal Discount, decimal Total)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RentalOpeningTerms? Opening { get; init; }
}
public sealed record RentalQuotePreview(RentalQuoteSnapshot Snapshot, string PricingProof, IReadOnlyList<string> Conflicts);
public sealed record RentalQuoteOrigin(Guid Order, string Code, string Title, Guid Client, string ClientName, Guid[] Assets);
public sealed record RentalQuoteConversion(Guid Order, string Code, string? NextStage, bool Pending, bool Reserved);
public sealed record RentalQuoteDecision(int Version, string Action, string? Respondent = null, string? Note = null);
public sealed class RentalQuoteView
{
    public RentalQuote Record { get; init; } = null!;
    public string Client { get; init; } = "";
    public ushort? OrderNumber { get; init; }
    public bool Reserved { get; init; }
    public Guid? Booking { get; init; }
    public bool BookingCancelled { get; init; }
    internal bool Pending { get; init; }
    public string Code => RecordCode.Format(Record.Number, "OR");
    public string Status => Record.Archived ? "Arquivado" : BookingCancelled ? "Reserva cancelada" : Reserved ? "Reservado" : Record.State;
    public string? OrderCode => OrderNumber.HasValue ? RecordCode.Format(OrderNumber.Value, RecordCode.OrderPrefix) : null;
    public RentalQuoteSnapshot Scope => RentalQuotes.ReadSnapshot(Record.Snapshot);
}
public sealed record RentalQuoteCounts(int Pending, int Finished);
public sealed record RentalQuotePage(IReadOnlyList<RentalQuoteView> Rows, int Page, bool More)
{
    public RentalQuoteCounts Counts { get; init; } = new(0, 0);
}

public sealed class RentalQuotes(TonniDb db, Access access, AccessService audit, WorkService work, CompanyService company, RentalPricing pricing)
{
    public const string Title = "Orçamentos de locação";
    public const string Draft = "Rascunho";
    public const string Presented = "Apresentado";
    public const string Approved = "Aprovado";
    public const string Declined = "Recusado";
    public const string PendingFilter = "Pendentes";
    public const string FinishedFilter = "Finalizados";
    public const string FixedDiscount = "Valor em reais";
    public const string PercentDiscount = "Percentual";
    public static IReadOnlyList<string> States { get; } = [Draft, Presented, Approved, Declined, "Reservado", "Reserva cancelada", "Arquivado"];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;
    public bool Manage => pricing.Manage;
    public bool ClientsPermission => access.Unit.Can(Permission.Clients);
    public void Require(bool manage = false) => pricing.Require(manage);

    private IQueryable<WorkOrder> Orders => db.Orders.Where(row => row.CompanyId == Company && row.BranchId == Branch
        && (access.Unit.Administrator || row.AssignedId == Actor));
    private IQueryable<RentalQuote> Visible => db.RentalQuotes.Where(row => row.CompanyId == Company && row.BranchId == Branch
        && (access.Unit.Administrator || (row.OrderId == null ? row.OwnerId == Actor : Orders.Any(order => order.Id == row.OrderId))));
    private IQueryable<CatalogItem> Assets => db.Catalog.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);

    internal IQueryable<RentalQuote> DirectoryQuotes()
    {
        Require();
        return Visible.AsNoTracking();
    }

    public Task<IReadOnlyList<ClientOption>> ClientsAsync(CancellationToken ct) => company.OperationClientsAsync(ct);
    public Task<IReadOnlyList<RentalOption>> AssetOptionsAsync(CancellationToken ct) => pricing.AssetsAsync(null, ct);

    internal static IQueryable<RentalQuote> ForOrder(TonniDb db, WorkOrder order) => db.RentalQuotes.Where(row => row.CompanyId == order.CompanyId
        && row.BranchId == order.BranchId && row.OrderId == order.Id);
    internal static RentalQuoteSnapshot ReadSnapshot(string json) => JsonSerializer.Deserialize<RentalQuoteSnapshot>(json)
        ?? throw new InvalidOperationException("O orçamento não contém os valores preservados.");
    internal static string[] AssetCodes(string? value) => (value ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(value => value.ToUpperInvariant()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

    private IQueryable<RentalQuoteView> Views() => from row in Visible.AsNoTracking()
        join unit in db.ClientUnits.AsNoTracking() on row.ClientUnitId equals unit.Id
        join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
        join order in Orders.AsNoTracking() on row.OrderId equals (Guid?)order.Id into orders
        from order in orders.DefaultIfEmpty()
        join booking in RentalBookings.Within(db, Company, Branch).AsNoTracking() on row.Id equals booking.QuoteId into bookings
        from booking in bookings.DefaultIfEmpty()
        let bookingCancelled = booking != null && booking.Cancelled != null
        let reserved = row.OrderId != null && !bookingCancelled && db.WorkEvents.Any(ev => ev.CompanyId == row.CompanyId
            && ev.BranchId == row.BranchId && ev.OrderId == row.OrderId && ev.Stage == "reservas" && !ev.Held)
        select new RentalQuoteView
        {
            Record = row, Client = client.Name, OrderNumber = order == null ? null : (ushort?)order.SequenceNumber,
            Booking = booking == null ? (Guid?)null : booking.Id, BookingCancelled = bookingCancelled, Reserved = reserved,
            Pending = !reserved && !bookingCancelled && (row.State == Draft || row.State == Presented)
        };

    public async Task<RentalQuotePage> ListAsync(string? search, string? status, int page, CancellationToken ct)
    {
        Require();
        var rows = Views();
        if (status is not (null or "" or PendingFilter or FinishedFilter) && !States.Contains(status))
            throw new InvalidData("Selecione uma situação disponível.");
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var sequence = RecordCode.Parse(term, "OR");
            var pattern = "%" + term.Replace("!", "!!", StringComparison.Ordinal)
                .Replace("%", "!%", StringComparison.Ordinal).Replace("_", "!_", StringComparison.Ordinal) + "%";
            rows = rows.Where(row => row.Record.Number == sequence || row.Record.Title.Contains(term) || row.Client.Contains(term)
                || row.Record.Site.Contains(term) || TonniDb.JsonSearch(row.Record.Snapshot, "one",
                    EF.Functions.Collate(pattern, "utf8mb4_0900_ai_ci"), "!", "$.Lines[*].Name", "$.Lines[*].Code") != null);
        }

        var active = rows.Where(row => !row.Record.Archived);
        var counts = await active.GroupBy(_ => 1).Select(group =>
            new RentalQuoteCounts(group.Count(row => row.Pending), group.Count(row => !row.Pending))).SingleOrDefaultAsync(ct);
        var filtered = status switch
        {
            "Arquivado" => rows.Where(row => row.Record.Archived),
            "Reservado" => active.Where(row => row.Reserved),
            "Reserva cancelada" => active.Where(row => row.BookingCancelled),
            PendingFilter => active.Where(row => row.Pending),
            FinishedFilter => active.Where(row => !row.Pending),
            null or "" => active,
            _ => active.Where(row => !row.Reserved && !row.BookingCancelled && row.Record.State == status)
        };
        page = Math.Clamp(page, 1, 2200);
        var result = await filtered.OrderByDescending(row => row.Record.Number).Skip((page - 1) * RentalAvailability.PageSize)
            .Take(RentalAvailability.PageSize + 1).ToListAsync(ct);
        audit.Log(Branch, "locacao.orcamentos_consultar");
        await db.SaveChangesAsync(ct);
        return new(result.Take(RentalAvailability.PageSize).ToArray(), page, result.Count > RentalAvailability.PageSize)
        { Counts = counts ?? new(0, 0) };
    }
    public async Task<RentalQuoteView> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Views().SingleOrDefaultAsync(row => row.Record.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<RentalQuoteOrigin> OriginAsync(Guid id, CancellationToken ct)
    {
        Require();
        var order = await work.GetAsync(id, false, ct);
        if (order.Next?.Key != "orcamentos" || order.Order.Archived) throw new InvalidData("Abra uma locação na etapa de orçamento.");
        var actual = order.History.LastOrDefault(row => row.Stage == "acervo" && !row.Held);
        var codes = AssetCodes(actual is null ? null : WorkService.Parse(actual.Values).GetValueOrDefault("equipamento"));
        var assets = await Assets.Where(row => row.Active && codes.Contains(row.Code)).OrderBy(row => row.Code).Select(row => row.Id).ToArrayAsync(ct);
        if (assets.Length == 0 || assets.Length != codes.Length)
            throw new InvalidData("Vincule os códigos ativos do acervo antes de preparar o orçamento da locação.");
        return new(order.Order.Id, order.Order.Number, order.Order.Title, order.Order.ClientUnitId, order.Client, assets);
    }

    internal static RentalQuoteInput Normalize(RentalQuoteInput input)
    {
        if (input.From is not DateOnly start || input.Until is not DateOnly end || start.Year is < 2000 or > 2100 || end.Year is < 2000 or > 2100
            || end <= start || end.DayNumber - start.DayNumber > 365)
            throw new InvalidData("Informe o início e a devolução de um período de 1 a 365 dias.");
        if (input.Assets is not { Length: > 0 and <= 20 } assets || assets.Contains(Guid.Empty) || assets.Distinct().Count() != assets.Length)
            throw new InvalidData("Selecione de 1 a 20 códigos individuais diferentes do acervo.");
        return input with { Title = CompanyService.Text(input.Title, "Título", 150), Site = CompanyService.Text(input.Site, "Local da obra", 300),
            Notes = CompanyService.Text(input.Notes, "Observações", 1000, false), Assets = assets.Order().ToArray() };
    }

    private async Task<RentalQuoteSnapshot> PriceAsync(RentalQuoteInput input, CancellationToken ct, RentalOpeningTerms? opening = null)
    {
        if (!await db.ClientUnits.AnyAsync(row => row.CompanyId == Company && row.BranchId == Branch && row.Id == input.Client && row.Active, ct))
            throw new InvalidData("Selecione um cliente ativo da filial.");
        var ids = input.Assets!;
        var assets = await Assets.Where(row => row.Active && ids.Contains(row.Id)).OrderBy(row => row.Code).ToListAsync(ct);
        if (assets.Count != ids.Length) throw new InvalidData("Selecione apenas equipamentos ativos da filial.");
        if (string.Join(", ", assets.Select(row => row.Code)).Length > 300)
            throw new InvalidData("Os códigos escolhidos excedem o limite do acervo da ordem. Divida os equipamentos em dois orçamentos.");
        var first = input.From!.Value;
        var days = input.Until!.Value.DayNumber - first.DayNumber;
        var prices = await RentalPricing.EffectiveRates(db, Company, Branch, first, ids).ToDictionaryAsync(row => row.AssetId, ct);
        var calculated = assets.Select(asset => prices.TryGetValue(asset.Id, out var rate) ? RentalPricing.Calculate(rate, days) : null).ToArray();
        RentalQuoteLine[] lines;
        if (opening?.AgreedSubtotal is decimal agreed)
        {
            var useWeights = calculated.All(price => price?.Subtotal > 0);
            var weights = useWeights ? calculated.Select(price => price!.Subtotal).ToArray() : assets.Select(_ => 1m).ToArray();
            var totalWeight = weights.Sum();
            var remaining = agreed;
            lines = assets.Select((asset, index) =>
            {
                var amount = index == assets.Count - 1 ? remaining : decimal.Floor(agreed * weights[index] * 100 / totalWeight) / 100;
                remaining -= amount;
                var price = new RentalRateTotal(days, days, [new(days, "Valor combinado", 1, amount)], amount, calculated[index]?.Freight ?? 0);
                return new RentalQuoteLine(asset.Id, asset.Code, asset.Name, Guid.Empty, "Valor combinado", 0, first, price);
            }).ToArray();
        }
        else
            lines = assets.Select((asset, index) =>
            {
                if (!prices.TryGetValue(asset.Id, out var tariff)) throw new InvalidData($"Cadastre uma tarifa vigente para {asset.Code} na data inicial.");
                return new RentalQuoteLine(asset.Id, asset.Code, asset.Name, tariff.Id, RecordCode.Format(tariff.Number, "TP"), tariff.Version,
                    tariff.StartsOn, calculated[index]!);
            }).ToArray();
        var subtotal = lines.Sum(row => row.Price.Subtotal);
        var suggested = lines.Max(row => row.Price.Freight);
        var requestedFreight = RentalPricing.OptionalMoney(input.Freight, "Frete");
        var freight = requestedFreight ?? suggested;
        var mode = string.IsNullOrWhiteSpace(input.DiscountMode) ? FixedDiscount : input.DiscountMode;
        var value = RentalPricing.OptionalMoney(input.Discount, "Desconto") ?? 0;
        var discount = mode switch
        {
            FixedDiscount => value,
            PercentDiscount when value <= 100 => decimal.Round(subtotal * value / 100, 2, MidpointRounding.AwayFromZero),
            _ => throw new InvalidData("Selecione um tipo de desconto e informe até 100% para desconto percentual.")
        };
        if (discount > subtotal) throw new InvalidData("O desconto deve caber no valor de locação dos equipamentos.");
        var total = subtotal - discount + freight;
        if (total is <= 0 or > RentalPricing.Maximum) throw new InvalidData("Informe um orçamento com total positivo dentro do limite de valores.");
        return new(lines, subtotal, suggested, requestedFreight, freight, mode, value, discount, total) { Opening = opening };
    }

    private async Task CheckOrderAsync(RentalQuoteInput input, CancellationToken ct)
    {
        if (input.Order is not Guid order) return;
        var source = await OriginAsync(order, ct);
        if (source.Client != input.Client || !source.Assets.Order().SequenceEqual(input.Assets!))
            throw new InvalidData("O cliente e os equipamentos devem corresponder à locação de origem.");
        if (await RentalBookings.Within(db, Company, Branch).AnyAsync(row => row.OrderId == order, ct))
            throw new InvalidData("A operação já foi vinculada a uma reserva. Use os dados preservados na reserva.");
    }

    private async Task<IReadOnlyList<string>> ConflictsAsync(RentalQuoteSnapshot price, DateOnly first, DateOnly end, CancellationToken ct, Guid? booking = null)
    {
        var conflicts = new List<string>();
        var scope = new WorkOrder { CompanyId = Company, BranchId = Branch };
        foreach (var line in price.Lines)
        {
            if (!await Assets.AnyAsync(asset => asset.Active && asset.Id == line.Asset && asset.Code == line.Code, ct))
            { conflicts.Add($"{line.Code} · equipamento indisponível no acervo."); continue; }
            try { await RentalAvailability.CheckReservationAsync(db, scope, line.Code, first, end, ct, booking); }
            catch (ConcurrentEdit error) { conflicts.Add($"{line.Code} · {error.Message}"); }
        }
        return conflicts;
    }

    public async Task<RentalQuotePreview> PreviewAsync(Guid? id, RentalQuoteInput input, CancellationToken ct)
    {
        Require();
        var clean = Normalize(input);
        if (id.HasValue) ConfirmEditable((await ReadAsync(id.Value, ct)).Record, clean);
        await CheckOrderAsync(clean, ct);
        var price = await PriceAsync(clean, ct);
        return new(price, RentalPricing.Hash(price), await ConflictsAsync(price, clean.From!.Value, clean.Until!.Value, ct));
    }

    internal async Task<RentalQuotePreview> PreviewOpeningAsync(RentalQuoteInput clean, RentalOpeningTerms opening, CancellationToken ct)
    {
        Require(manage: true);
        var price = await PriceAsync(clean, ct, opening);
        return new(price, RentalPricing.Hash(price), await ConflictsAsync(price, clean.From!.Value, clean.Until!.Value, ct));
    }

    private async Task LockAsync(CancellationToken ct, bool manage = false)
    {
        Require(manage);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private static void ConfirmEditable(RentalQuote row, RentalQuoteInput input)
    {
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Archived || row.State != Draft || row.OrderId != input.Order) throw new InvalidData("Edite um rascunho ativo mantendo a origem do orçamento.");
    }

    public Task<Guid> SaveAsync(Guid? id, RentalQuoteInput input, CancellationToken ct) => SaveAsync(id, input, null, ct);

    internal Task<Guid> SaveOpeningAsync(RentalQuoteInput input, RentalOpeningTerms opening, CancellationToken ct) =>
        SaveAsync(null, input, opening, ct);

    private async Task<Guid> SaveAsync(Guid? id, RentalQuoteInput input, RentalOpeningTerms? opening, CancellationToken ct)
    {
        await LockAsync(ct, manage: opening is not null);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique a operação de gravação.");
        var clean = Normalize(input);
        var request = clean with { Version = 0, PricingProof = null };
        var hash = opening is null ? RentalPricing.Hash(request) : RentalPricing.Hash(new { request, opening });
        var row = await Visible.SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id is null && row is not null) return row.CreateHash == hash ? key : throw new ConcurrentEdit("O identificador já foi usado.");
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null) ConfirmEditable(row, clean);
        await CheckOrderAsync(clean, ct);
        if (clean.Order.HasValue && await db.RentalQuotes.AnyAsync(item => item.CompanyId == Company && item.BranchId == Branch
            && item.OrderId == clean.Order && item.Id != key, ct)) throw new ConcurrentEdit("Já existe um orçamento para esta locação.");
        var snapshot = await PriceAsync(clean, ct, opening);
        if (clean.PricingProof is { Length: > 0 } proof && !string.Equals(proof, RentalPricing.Hash(snapshot), StringComparison.Ordinal))
            throw new ConcurrentEdit("As condições da prévia mudaram. Confira uma nova prévia antes de salvar.");
        if (row is null)
        {
            row = new() { Id = key, CompanyId = Company, BranchId = Branch, OwnerId = Actor, OrderId = clean.Order,
                State = Draft, Created = DateTimeOffset.UtcNow, CreateHash = hash };
            db.RentalQuotes.Add(row);
        }
        else row.Version++;
        row.ClientUnitId = clean.Client;
        row.Title = clean.Title!;
        row.Site = clean.Site!;
        row.Starts = clean.From!.Value;
        row.Ends = clean.Until!.Value;
        row.Notes = clean.Notes!;
        row.Invoice = clean.Invoice;
        row.Total = snapshot.Total;
        row.Snapshot = JsonSerializer.Serialize(snapshot);
        audit.Log(key, id.HasValue ? "locacao.orcamento_editar" : "locacao.orcamento_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task ChangeAsync(Guid id, RentalQuoteDecision input, CancellationToken ct)
    {
        await LockAsync(ct, manage: true);
        var row = await Visible.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (input.Action == "restaurar" && row.Archived) row.Archived = false;
        else
        {
            if (row.Archived) throw new InvalidData("Restaure o orçamento para alterar a situação.");
            switch (input.Action)
            {
                case "arquivar" when row.State is Draft or Declined:
                    row.Archived = true;
                    break;
                case "reabrir" when row.State == Declined:
                    row.State = Draft;
                    row.Decided = null;
                    row.Respondent = null;
                    row.DecisionNote = null;
                    break;
                case "apresentar" when row.State == Draft:
                    row.State = Presented;
                    break;
                case "aprovar" or "recusar" when row.State is Draft or Presented:
                    var respondent = CompanyService.Text(input.Respondent, "Responsável pela resposta", 150);
                    var note = CompanyService.Text(input.Note, "Registro da resposta", 500, input.Action == "recusar");
                    row.Decided = DateTimeOffset.UtcNow;
                    row.Respondent = respondent;
                    row.DecisionNote = note;
                    row.State = input.Action == "aprovar" ? Approved : Declined;
                    break;
                default:
                    throw new InvalidData("Selecione uma ação disponível para a situação do orçamento.");
            }
        }
        row.Version++;
        audit.Log(id, "locacao.orcamento_" + input.Action, detail: input.Action is "aprovar" or "recusar" ? row.DecisionNote : null);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<string>> PreviewConversionAsync(Guid id, CancellationToken ct)
    {
        var view = await ReadAsync(id, ct);
        if (view.Record.Archived || view.Record.State != Approved || view.Reserved || view.BookingCancelled)
            throw new InvalidData("Selecione um orçamento aprovado que aguarde reserva.");
        return await ConflictsAsync(view.Scope, view.Record.Starts, view.Record.Ends, ct, view.Booking);
    }

    public async Task<RentalQuoteConversion> ConvertAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Visible.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Archived || row.State != Approved) throw new InvalidData("Registre a aprovação do cliente antes de converter.");
        var booking = await RentalBookings.Within(db, Company, Branch).SingleOrDefaultAsync(item => item.QuoteId == id, ct);
        if (booking?.Cancelled is not null) throw new InvalidData("A reserva deste orçamento foi cancelada. Cadastre outro orçamento para retomar.");
        var current = row.OrderId.HasValue ? await work.GetAsync(row.OrderId.Value, false, ct) : null;
        if (current is not null && current.History.Any(ev => ev.Stage == "reservas" && !ev.Held))
            return RentalBookings.Outcome(current);
        if (current?.Approvals?.Any(approval => approval.Pending) == true) return RentalBookings.Outcome(current);
        if (row.Version != version) throw new ConcurrentEdit();
        var price = ReadSnapshot(row.Snapshot);
        var conflicts = await ConflictsAsync(price, row.Starts, row.Ends, ct, booking?.Id);
        if (conflicts.Count > 0) throw new ConcurrentEdit(conflicts[0]);
        if (current is null)
        {
            var order = await work.CreateAsync(new(row.Title, row.ClientUnitId, Actor, row.Starts), ct);
            row.OrderId = order;
            row.Version++;
            audit.Log(id, "locacao.orcamento_converter");
            await db.SaveChangesAsync(ct);
            current = await work.GetAsync(order, false, ct);
        }
        if (current.Order.ClientUnitId != row.ClientUnitId || current.Order.Archived) throw new InvalidData("Confira o cliente e a situação da locação vinculada.");
        if (booking is not null && booking.OrderId != current.Order.Id)
        {
            if (booking.OrderId.HasValue) throw new InvalidData("A reserva está vinculada a outra locação.");
            booking.OrderId = current.Order.Id;
            booking.Version++;
            await db.SaveChangesAsync(ct);
        }
        return await RentalBookings.ProgressAsync(work, current, stage => Fields(row, stage), ct);
    }

    internal static IReadOnlyDictionary<string, string> Fields(RentalQuote row, string stage)
    {
        var scope = ReadSnapshot(row.Snapshot);
        return stage switch
        {
            "acervo" => new Dictionary<string, string> { ["equipamento"] = string.Join(", ", scope.Lines.Select(line => line.Code).Order(StringComparer.Ordinal)) },
            "orcamentos" => new Dictionary<string, string> { ["valor"] = row.Total.ToString("0.00", CultureInfo.InvariantCulture), ["aceito"] = "true" },
            "reservas" => new Dictionary<string, string> { ["inicio"] = row.Starts.ToString("yyyy-MM-dd"), ["fim"] = row.Ends.ToString("yyyy-MM-dd"),
                ["quantidade"] = scope.Lines.Count.ToString(CultureInfo.InvariantCulture) },
            "receber" => new Dictionary<string, string> { ["valor"] = row.Total.ToString("0.00", CultureInfo.InvariantCulture) },
            _ => new Dictionary<string, string>()
        };
    }

    public async Task<byte[]> PdfAsync(Guid id, CancellationToken ct)
    {
        var view = await ReadAsync(id, ct);
        var data = view.Scope;
        var brazil = CultureInfo.GetCultureInfo("pt-BR");
        string Money(decimal value) => value.ToString("C", brazil);
        var lines = new List<string> { $"{access.Unit.Company} · {access.Unit.Branch}", $"{view.Code} · {view.Record.Title} · {view.Status}",
            $"Cliente: {view.Client}", $"Local da obra: {view.Record.Site}", $"Período: {view.Record.Starts:dd/MM/yyyy} a {view.Record.Ends:dd/MM/yyyy}",
            $"Quantidade: {data.Lines.Count}", view.Record.Invoice ? "Nota fiscal solicitada" : "Nota fiscal não solicitada", "" };
        foreach (var item in data.Lines)
        {
            lines.Add(item.RateVersion == 0 ? $"{item.Code} · {item.Name} · {item.RateCode}"
                : $"{item.Code} · {item.Name} · {item.RateCode} revisão {item.RateVersion}");
            lines.Add(string.Join(" + ", item.Price.Packages.Select(pack => $"{pack.Count} × {pack.Label} de {Money(pack.Price)}")) + $" = {Money(item.Price.Subtotal)}");
        }
        lines.AddRange([$"Locação: {Money(data.Subtotal)}", $"Frete: {Money(data.Freight)}", $"Desconto: {Money(data.Discount)}", $"Total: {Money(data.Total)}"]);
        if (data.Opening is { } opening)
        {
            lines.Add($"Vencimento informado: {opening.DueOn:dd/MM/yyyy}");
            if (opening.DeliveryDay is { } day && opening.DeliveryTime is { } time) lines.Add($"Entrega informada: {day:dd/MM/yyyy} às {time:HH\\:mm}");
        }
        if (view.Record.Notes.Length > 0) lines.Add(view.Record.Notes);
        audit.Log(id, "locacao.orcamento_pdf");
        await db.SaveChangesAsync(ct);
        return PdfReport.Create("Orçamento de locação", lines);
    }
}
