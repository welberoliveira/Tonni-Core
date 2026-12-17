using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateCostInput(Guid Operation, Guid? Order, DateOnly Day, string Category, string Description, string? Center,
    string? Beneficiary, decimal? Hours, decimal? Distance, decimal? Rate, decimal? Amount, int Version = 0, int? RatesVersion = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CostCenterId = null);
public sealed record ClimateRatesView(decimal? Hourly, decimal? Kilometer, int Version);
public sealed record ClimateCostCalculation(decimal? Rate, decimal Amount, int? RatesVersion);
public sealed record ClimateCostFilter(DateOnly From, DateOnly To, string? Category, Guid? Order, string Center, string Search, bool Archived);
public sealed record ClimateCostLine(Guid Id, string Code, DateOnly Day, string Category, string Description, string Center, string Beneficiary,
    Guid? Order, string? OrderNumber, Guid? Part, decimal? Quantity, string? Unit, decimal? Rate, decimal? Amount,
    bool Archived, string Author, bool CanOpenOrder, Guid? CommissionRule = null, string? CommissionMode = null, decimal? CommissionBasis = null,
    Guid? CostCenterId = null);
public sealed record ClimateCostDetail(ClimateCostLine Line, decimal? Hours, decimal? Distance, int Version, string? ArchiveReason,
    ClimateCommissionPayment? Payment = null);
public sealed record ClimateCostTotal(string Category, decimal Amount, int Count, int Missing);
public sealed record ClimateCostReport(IReadOnlyList<ClimateCostLine> Lines, IReadOnlyList<ClimateCostTotal> Categories, int Count, int Missing, decimal Total);

public sealed partial class ClimateCosts(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Prefix = "CT";
    public const string Labor = "Mão de obra";
    public const string Travel = "Deslocamento";
    public const string Commission = "Comissão";
    public const string CostCenter = "Centro de custo";
    public const string Materials = "Peças";
    public const int PageSize = 25;
    private const int MaxRows = 10000;
    private const decimal MaxAmount = 999_999_999_999.99m;
    private const decimal MaxRate = 9_999_999_999.99m;
    public static IReadOnlyList<string> ManualCategories { get; } = [Labor, Travel, Commission, CostCenter];
    public bool Manage => ClimatePermissions.CanManageFinance(access.Unit);
    public bool MayLinkOrders => access.Unit.Administrator && access.Unit.Can(Permission.Operations);
    public static DateOnly Today => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);

    public void Require(bool manage = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manage && !Manage) throw new AccessDenied();
    }

    public static ClimateCostFilter Filter(DateOnly? from, DateOnly? to, string? category, Guid? order, string? center, string? search, bool archived)
    {
        var today = Today;
        var first = from ?? new DateOnly(today.Year, today.Month, 1);
        var last = to ?? (first.Year is >= 2000 and <= 2100 ? first.AddMonths(1).AddDays(-1) : first);
        if (first.Year is < 2000 or > 2100 || last.Year > 2100 || first > last || last.DayNumber - first.DayNumber > 365)
            throw new InvalidData("Selecione um período válido de até 366 dias.");
        if (!string.IsNullOrEmpty(category) && category != Materials && !ManualCategories.Contains(category))
            throw new InvalidData("Selecione uma categoria de custo válida.");
        return new(first, last, category, order, CompanyService.Text(center, "Centro de custo", 120, false),
            CompanyService.Text(search, "Busca", 150, false), archived);
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId);

    private Task<ClimateCostRates?> RatesAsync(bool tracked, CancellationToken ct)
    {
        var rows = Local(db.ClimateRates);
        return (tracked ? rows : rows.AsNoTracking()).SingleOrDefaultAsync(ct);
    }

    public async Task<ClimateRatesView> RatesAsync(CancellationToken ct)
    {
        Require();
        var row = await RatesAsync(false, ct);
        audit.Log(access.BranchId, "clima.tarifas_consultar");
        await db.SaveChangesAsync(ct);
        return new(row?.Hourly, row?.Kilometer, row?.Version ?? 0);
    }

    public async Task SetRatesAsync(ClimateRatesView input, CancellationToken ct)
    {
        Require(true);
        ValidateMoney(input.Hourly, MaxRate, "Valor por hora");
        ValidateMoney(input.Kilometer, MaxRate, "Valor por quilômetro");
        await LockAsync(ct);
        var rates = await RatesAsync(true, ct);
        if ((rates?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (rates is null)
        {
            rates = new() { CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.ClimateRates.Add(rates);
        }
        else rates.Version++;
        rates.Hourly = input.Hourly;
        rates.Kilometer = input.Kilometer;
        audit.Log(access.BranchId, "clima.tarifas_custo");
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ClimateChoice>> OrdersAsync(Guid? current, CancellationToken ct)
    {
        Require(true);
        if (!MayLinkOrders) return [];
        var rows = await Local(db.Orders).AsNoTracking().Where(row => !row.Archived || row.Id == current)
            .OrderByDescending(row => row.Id == current).ThenByDescending(row => row.Created).Take(250).ToListAsync(ct);
        return rows.Select(row => new ClimateChoice(row.Id, row.Number + " · " + row.Title)).ToArray();
    }

    private async Task CheckOrderAsync(Guid? id, bool forLink, Guid? previous, CancellationToken ct)
    {
        if (!id.HasValue) return;
        if (forLink && id != previous && !MayLinkOrders) throw new AccessDenied();
        if (!await Local(db.Orders).AnyAsync(row => row.Id == id && (!forLink || !row.Archived || id == previous), ct))
            throw new MissingRecord();
    }

    public async Task<ClimateCostCalculation> PreviewAsync(ClimateCostInput input, CancellationToken ct, Guid? entry = null)
    {
        Require(true);
        _ = Description(input);
        var previous = entry.HasValue ? await Local(db.ClimateCostEntries).AsNoTracking().SingleOrDefaultAsync(row => row.Id == entry, ct)
            ?? throw new MissingRecord() : null;
        if (previous?.CommissionRuleId is not null) throw new InvalidData("A comissão automática conserva o cálculo original.");
        await CheckOrderAsync(input.Order, true, previous?.OrderId, ct);
        _ = await ResolveCenterAsync(input, previous, ct);
        return await CalculateAsync(input, ct);
    }

    private async Task<ClimateCostCalculation> CalculateAsync(ClimateCostInput input, CancellationToken ct)
    {
        if (!ManualCategories.Contains(input.Category)) throw new InvalidData("Selecione uma categoria de lançamento.");
        if (input.Day.Year is < 2000 or > 2100) throw new InvalidData("Informe a data do custo.");
        if (input.Hours.HasValue && input.Category != Labor || input.Distance.HasValue && input.Category != Travel)
            throw new InvalidData("Informe horas para mão de obra e quilometragem para deslocamento.");
        if (input.Hours is decimal hours && (hours <= 0 || hours > 100_000 || hours != decimal.Round(hours, 2))
            || input.Distance is decimal km && (km <= 0 || km > 1_000_000 || km != decimal.Round(km, 2)))
            throw new InvalidData("Informe horas ou quilometragem a partir de zero, com até duas casas decimais.");
        ValidateMoney(input.Amount, MaxAmount, "Valor");
        ValidateMoney(input.Rate, MaxRate, "Tarifa");
        var measured = input.Hours ?? input.Distance;
        if (input.Rate.HasValue && !measured.HasValue) throw new InvalidData("Informe horas ou quilometragem para aplicar a tarifa.");
        if (input.Rate is null && input.Amount is decimal fixedAmount) return new(null, fixedAmount, null);
        if (!measured.HasValue) throw new InvalidData("Informe o valor ou a quantidade para aplicar a tarifa.");
        var rates = input.Rate is null ? await RatesAsync(false, ct) : null;
        if (input.RatesVersion.HasValue && input.Rate is null && input.RatesVersion.Value != (rates?.Version ?? 0))
            throw new ConcurrentEdit("A tarifa padrão mudou. Gere uma nova prévia.");
        var rate = input.Rate ?? (input.Category == Labor ? rates?.Hourly : rates?.Kilometer);
        if (rate is null) throw new InvalidData("Informe uma tarifa ou configure o valor padrão da filial.");
        var total = decimal.Round(measured.Value * rate.Value, 2, MidpointRounding.AwayFromZero);
        ValidateMoney(total, MaxAmount, "Valor calculado");
        if (input.Amount.HasValue && input.Amount != total) throw new InvalidData("O valor informado difere da quantidade multiplicada pela tarifa.");
        return new(rate.Value, total, rates?.Version);
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateCostInput input, CancellationToken ct)
    {
        Require(true);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o lançamento.");
        var (description, beneficiary) = Description(input);
        await LockAsync(ct);
        var key = id ?? input.Operation;
        var row = await Local(db.ClimateCostEntries).SingleOrDefaultAsync(item => item.Id == key, ct);
        var signature = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
        if (id.HasValue && row is null) throw new MissingRecord();
        if (id is null && row is not null)
        {
            if (row.AuthorId == access.User.Id && row.Submission == signature) return key;
            throw new ConcurrentEdit("O identificador já foi utilizado em outro lançamento.");
        }
        if (row?.CommissionRuleId is not null) throw new InvalidData("A comissão automática conserva o cálculo original.");
        if (input.Category == Commission && input.Order is Guid order && await Local(db.ClimateCostEntries)
            .AnyAsync(item => item.OrderId == order && item.CommissionRuleId != null, ct))
            throw new InvalidData("A ordem já tem uma comissão calculada por regra.");
        await CheckOrderAsync(input.Order, true, row?.OrderId, ct);
        var center = await ResolveCenterAsync(input, row, ct);
        var calculated = await CalculateAsync(input, ct);
        if (row is null)
        {
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId, AuthorId = access.User.Id, Submission = signature };
            db.ClimateCostEntries.Add(row);
        }
        else
        {
            if (row.Version != input.Version || row.Archived.HasValue) throw new ConcurrentEdit();
            row.Version++;
        }
        row.OrderId = input.Order;
        row.OccurredOn = input.Day;
        row.Category = input.Category;
        row.Description = description;
        row.CostCenterId = center.Id;
        row.Center = center.Name;
        row.Beneficiary = beneficiary;
        row.Hours = input.Hours;
        row.Distance = input.Distance;
        row.UnitRate = calculated.Rate;
        row.Amount = calculated.Amount;
        audit.Log(key, id.HasValue ? "clima.custo_editar" : "clima.custo_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task ArchiveAsync(Guid id, int version, bool archive, string? reason, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var row = await Local(db.ClimateCostEntries).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Archived.HasValue == archive) return;
        if (archive && row.CommissionRuleId.HasValue && await Local(db.ClimateBills)
            .AnyAsync(item => item.CommissionCostId == row.Id && item.Cancelled == null, ct))
            throw new InvalidData("Cancele o repasse no financeiro antes de arquivar a comissão.");
        var note = archive ? CompanyService.Text(reason, "Motivo do arquivamento", 350) : row.ArchiveReason;
        row.Archived = archive ? DateTimeOffset.UtcNow : null;
        row.ArchiveReason = note;
        row.Version++;
        audit.Log(id, archive ? "clima.custo_arquivar" : "clima.custo_restaurar", detail: note);
        await db.SaveChangesAsync(ct);
    }

    private sealed record ManualRow
    {
        public required ClimateCostEntry Entry { get; init; }
        public ushort? OrderNumber { get; init; }
        public bool CanOpen { get; init; }
        public string Author { get; init; } = "";
    }

    private IQueryable<ManualRow> Manual(IQueryable<ClimateCostEntry> entries)
    {
        var operation = access.Unit.Can(Permission.Operations);
        var manager = access.Unit.Administrator;
        var user = access.User.Id;
        return from entry in entries.AsNoTracking()
               join order in Local(db.Orders) on entry.OrderId equals order.Id into orders
               from order in orders.DefaultIfEmpty()
               join actor in db.Accounts on entry.AuthorId equals actor.Id
               select new ManualRow { Entry = entry, Author = actor.Name, OrderNumber = order == null ? null : order.SequenceNumber,
                   CanOpen = operation && order != null && (manager || order.AssignedId == user) };
    }

    private static ClimateCostLine Line(ManualRow row)
    {
        var entry = row.Entry;
        return new(entry.Id, RecordCode.Format(entry.SequenceNumber, Prefix), entry.OccurredOn, entry.Category, entry.Description,
            entry.Center, entry.Beneficiary, entry.OrderId, OrderNumber(row.OrderNumber), null, entry.Hours ?? entry.Distance,
            entry.Hours.HasValue ? "h" : entry.Distance.HasValue ? "km" : null, entry.UnitRate ?? entry.CommissionRate, entry.Amount,
            entry.Archived.HasValue, row.Author, row.CanOpen, entry.CommissionRuleId, entry.CommissionMode, entry.CommissionBasis, entry.CostCenterId);
    }

    public async Task<ClimateCostDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Manual(Local(db.ClimateCostEntries).Where(item => item.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(id, "clima.custo_consultar");
        await db.SaveChangesAsync(ct);
        var payment = row.Entry.CommissionRuleId.HasValue ? await CommissionPaymentAsync(row.Entry, ct) : null;
        return new(Line(row), row.Entry.Hours, row.Entry.Distance, row.Entry.Version, row.Entry.ArchiveReason, payment);
    }

    public async Task<ClimateCostReport> ReportAsync(ClimateCostFilter filter, int? page, bool export, CancellationToken ct)
    {
        Require();
        await CheckOrderAsync(filter.Order, false, null, ct);
        var lines = new List<ClimateCostLine>();
        if (filter.Category != Materials)
        {
            var entries = Local(db.ClimateCostEntries).Where(item => item.OccurredOn >= filter.From && item.OccurredOn <= filter.To
                && (item.Archived != null) == filter.Archived);
            if (filter.Order.HasValue) entries = entries.Where(item => item.OrderId == filter.Order);
            if (!string.IsNullOrEmpty(filter.Category)) entries = entries.Where(item => item.Category == filter.Category);
            if (filter.Center.Length > 0) entries = entries.Where(item => item.Center.Contains(filter.Center));
            var rows = Manual(entries);
            if (filter.Search.Length > 0)
            {
                var number = RecordCode.Parse(filter.Search, Prefix);
                var orderNumber = RecordCode.Parse(filter.Search, RecordCode.OrderPrefix);
                rows = rows.Where(item => item.Entry.SequenceNumber == number || item.OrderNumber == orderNumber ||
                    item.Entry.Description.Contains(filter.Search) || item.Entry.Beneficiary.Contains(filter.Search) || item.Entry.Center.Contains(filter.Search));
            }
            lines.AddRange((await rows.Take(MaxRows + 1).ToListAsync(ct)).Select(Line));
        }
        if (!filter.Archived && filter.Center.Length == 0 && filter.Category is (null or "" or Materials) && lines.Count <= MaxRows)
            lines.AddRange(await MaterialsAsync(filter, MaxRows + 1 - lines.Count, ct));
        if (lines.Count > MaxRows) throw new InvalidData("Reduza o período ou filtre até 10.000 lançamentos.");
        var summary = lines.GroupBy(row => row.Category).OrderBy(group => group.Key)
            .Select(group => new ClimateCostTotal(group.Key, group.Sum(row => row.Amount ?? 0), group.Count(), group.Count(row => !row.Amount.HasValue))).ToArray();
        var sorted = lines.OrderByDescending(row => row.Day).ThenBy(row => row.Code).ThenBy(row => row.Id);
        var visible = page.HasValue ? sorted.Skip((Math.Clamp(page.Value, 1, 10000) - 1) * PageSize).Take(PageSize).ToArray() : sorted.ToArray();
        audit.Log(access.BranchId, export ? "clima.custo_exportar" : "clima.custo_consultar");
        await db.SaveChangesAsync(ct);
        return new(visible, summary, lines.Count, summary.Sum(row => row.Missing), summary.Sum(row => row.Amount));
    }

    private async Task<ClimateCostLine[]> MaterialsAsync(ClimateCostFilter filter, int limit, CancellationToken ct)
    {
        var first = ClimateAgenda.At(filter.From, TimeOnly.MinValue);
        var end = ClimateAgenda.At(filter.To.AddDays(1), TimeOnly.MinValue);
        var search = filter.Search;
        var partNumber = RecordCode.Parse(search, ClimateInventory.Prefix);
        var orderNumber = RecordCode.Parse(search, RecordCode.OrderPrefix);
        var operation = access.Unit.Can(Permission.Operations);
        var manager = access.Unit.Administrator;
        var user = access.User.Id;
        var moves = Local(db.ClimateStockMovements).AsNoTracking().Where(item => item.Created >= first && item.Created < end &&
            (item.Kind == ClimateInventory.Usage || item.Kind == ClimateInventory.ManualWithdrawal || item.ReturnOf != null));
        if (filter.Order.HasValue) moves = moves.Where(item => item.OrderId == filter.Order);
        var result = await (from move in moves
                            join catalog in Local(db.ClimateParts) on move.PartId equals catalog.Id
                            join order in Local(db.Orders) on move.OrderId equals order.Id into orders
                            from order in orders.DefaultIfEmpty()
                            join actor in db.Accounts on move.ActorId equals actor.Id
                            where search == "" || catalog.SequenceNumber == partNumber ||
                                  (order != null && order.SequenceNumber == orderNumber) || catalog.Name.Contains(search)
                            select new { move.Id, move.PartId, PartNumber = catalog.SequenceNumber, catalog.Name, catalog.Unit, move.Kind, move.Created,
                                move.Quantity, move.UnitCost, move.OrderId, OrderNumber = order == null ? (ushort?)null : order.SequenceNumber,
                                Actor = actor.Name, CanOpen = operation && order != null && (manager || order.AssignedId == user) })
            .Take(limit).ToListAsync(ct);
        return result.Select(row => new ClimateCostLine(row.Id, RecordCode.Format(row.PartNumber, ClimateInventory.Prefix),
            ClimateAgenda.LocalDay(row.Created), Materials, row.Kind + " · " + row.Name, "", "", row.OrderId,
            OrderNumber(row.OrderNumber), row.PartId, -row.Quantity, row.Unit, row.UnitCost,
            row.UnitCost.HasValue ? decimal.Round(-row.Quantity * row.UnitCost.Value, 2, MidpointRounding.AwayFromZero) : null,
            false, row.Actor, row.CanOpen)).ToArray();
    }

    private static string? OrderNumber(ushort? number) => number.HasValue ? RecordCode.Format(number.Value, RecordCode.OrderPrefix) : null;
    private static (string Description, string Beneficiary) Description(ClimateCostInput input)
    {
        var description = CompanyService.Text(input.Description, "Descrição", 250);
        var beneficiary = CompanyService.Text(input.Beneficiary, "Beneficiário", 150, input.Category == Commission);
        if (input.Category != Commission && beneficiary.Length > 0) throw new InvalidData("O beneficiário pertence aos lançamentos de comissão.");
        return (description, beneficiary);
    }

    private async Task<(Guid? Id, string Name)> ResolveCenterAsync(ClimateCostInput input, ClimateCostEntry? previous, CancellationToken ct)
    {
        var legacy = input.Center is null ? null : CompanyService.Text(input.Center, "Centro de custo", 120, false);
        var center = await ClimateCostCenters.ResolveAsync(db, access.CompanyId, access.BranchId, input.CostCenterId,
            previous?.CostCenterId, previous?.Center, legacy, ct);
        if (input.Category == CostCenter && center.Name.Length == 0) throw new InvalidData("Informe um centro de custo.");
        return center;
    }
    private static void ValidateMoney(decimal? value, decimal max, string label)
    {
        if (value is decimal amount && (amount < 0 || amount > max || amount != decimal.Round(amount, 2)))
            throw new InvalidData($"{label}. Informe um valor positivo ou zero com até duas casas decimais.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }
}
