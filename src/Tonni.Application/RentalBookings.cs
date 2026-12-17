using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalBookingInput(Guid Operation, Guid Client, Guid? Quote, Guid[]? Assets, DateOnly? Starts, DateOnly? Ends,
    DateOnly? ValidUntil, string? AgreedAmount, int Version = 0);
public sealed record RentalBookingAsset(Guid? Id, string Code, string Name);
public sealed record RentalBookingConflict(string Asset, string Status, Guid? Booking, Guid? Order, DateOnly Starts, DateOnly? Ends);
public sealed record RentalBookingAvailability(int Quantity, IReadOnlyList<RentalBookingConflict> Conflicts);
public sealed record RentalBookingPage(IReadOnlyList<RentalBookingSummary> Rows, int Page, bool More);
public sealed record RentalBookingCancellation(int Released, string? Problem);
public sealed record RentalBookingSummary(Guid Id, string Code, string Client, DateOnly Starts, DateOnly Ends, DateOnly? ValidUntil,
    string Status, int Quantity, string Equipment, Guid? Order);
public sealed record RentalBookingView(RentalBookingSummary Summary, int Version, Guid Client, Guid? Quote, string? QuoteCode, decimal? AgreedAmount,
    IReadOnlyList<RentalBookingAsset> Assets, DateTimeOffset Created, DateTimeOffset? HeldSince, DateTimeOffset? Confirmed,
    DateTimeOffset? Cancelled, string? Reason, string? CancelledBy, bool Pending, bool HasContract);

public sealed partial class RentalBookings(TonniDb db, Access access, AccessService audit, Product product, WorkService work,
    CompanyService company, RentalQuotes quotes, RentalPricing pricing)
{
    public const string Title = "Reservas de equipamentos";
    public const string Draft = "Rascunho";
    public const string Held = "Bloqueio provisório";
    public const string Expired = "Validade vencida";
    public const string Confirmed = "Confirmada";
    public const string Closed = "Encerrada";
    public const string Cancelled = "Cancelada";
    public const string Pending = "Em aprovação";
    public const string Preparing = "Em preparação";
    public static IReadOnlyList<string> States { get; } = [Draft, Held, Expired, Pending, Preparing, Confirmed, Closed, Cancelled];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;
    private bool Admin => access.Unit.Administrator;
    private bool Finance => access.Unit.Can(Permission.Finance);
    public bool CanPrepare => access.Unit.Can(Permission.Operations) && Finance;
    public bool CanCancel => Admin && access.Unit.Can(Permission.Operations);

    internal static IQueryable<RentalBooking> Within(TonniDb db, Guid company, Guid branch) => db.RentalBookings
        .Where(row => row.CompanyId == company && row.BranchId == branch);
    internal static IQueryable<RentalBookingItem> Items(TonniDb db, Guid company, Guid branch) => db.RentalBookingItems
        .Where(row => row.CompanyId == company && row.BranchId == branch);
    internal static IQueryable<RentalBooking> ForOrder(TonniDb db, WorkOrder order) => Within(db, order.CompanyId, order.BranchId)
        .Where(row => row.OrderId == order.Id);
    private IQueryable<RentalBooking> Local => Within(db, Company, Branch);
    private IQueryable<WorkOrder> Orders => db.Orders.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<RentalBooking> Visible => Local.Where(row => Admin || (row.OrderId == null ? row.OwnerId == Actor
        : Orders.Any(order => order.Id == row.OrderId && order.AssignedId == Actor)));
    private IQueryable<CatalogItem> Catalog => db.Catalog.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public void Require(bool finance = false)
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (finance) access.Require(Permission.Finance);
    }

    private async Task LockAsync(CancellationToken ct, bool finance = false)
    {
        Require(finance);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    public Task<IReadOnlyList<ClientOption>> ClientsAsync(CancellationToken ct) => company.OperationClientsAsync(ct);
    public Task<IReadOnlyList<RentalOption>> AssetsAsync(CancellationToken ct) => pricing.AssetsAsync(null, ct);

    private IQueryable<BookingRow> Rows()
    {
        var today = RentalAvailability.Today;
        var lines = Items(db, Company, Branch).AsNoTracking();
        var reservations = db.Reservations.AsNoTracking().Where(item => item.CompanyId == Company && item.BranchId == Branch && item.Active);
        var approved = db.WorkEvents.AsNoTracking().Where(item => item.CompanyId == Company && item.BranchId == Branch && !item.Held);
        return from row in Visible.AsNoTracking()
               join unit in db.ClientUnits.AsNoTracking() on row.ClientUnitId equals unit.Id
               join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
               join quote in db.RentalQuotes.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch)
                   on row.QuoteId equals (Guid?)quote.Id into quotes
               from quote in quotes.DefaultIfEmpty()
               select new BookingRow
               {
                   Booking = row, Client = client.Name, QuoteNumber = quote == null ? null : (ushort?)quote.Number,
                   Pending = row.OrderId != null && db.WorkApprovals.Any(approval => approval.CompanyId == Company && approval.BranchId == Branch
                       && approval.OrderId == row.OrderId && approval.Approved == null),
                   HasContract = row.OrderId != null && approved.Any(item => item.OrderId == row.OrderId && (item.Stage == "contratos" || item.Stage == "saidas")),
                   Status = row.Cancelled != null ? Cancelled : row.Confirmed != null
                       ? reservations.Any(reservation => reservation.OrderId == row.OrderId) ? Confirmed : Closed
                       : row.HeldSince != null && row.ValidUntil < today ? Expired
                       : row.OrderId != null ? db.WorkApprovals.Any(approval => approval.CompanyId == Company && approval.BranchId == Branch
                           && approval.OrderId == row.OrderId && approval.Approved == null) ? Pending : Preparing
                       : row.HeldSince != null ? Held : Draft,
                   Quantity = lines.Count(item => item.BookingId == row.Id),
                   Example = lines.Where(item => item.BookingId == row.Id).OrderBy(item => item.Code).Select(item => item.Code).FirstOrDefault()
               };
    }

    private sealed class BookingRow
    {
        public RentalBooking Booking { get; init; } = null!;
        public string Client { get; init; } = "";
        public string Status { get; init; } = "";
        public bool Pending { get; init; }
        public bool HasContract { get; init; }
        public int Quantity { get; init; }
        public string? Example { get; init; }
        public ushort? QuoteNumber { get; init; }
    }

    private static RentalBookingSummary Summarize(BookingRow row) => new(row.Booking.Id, Code(row.Booking.Number), row.Client, row.Booking.Starts,
        row.Booking.Ends, row.Booking.ValidUntil, row.Status, row.Quantity, row.Example ?? "", row.Booking.OrderId);
    internal static string Code(ushort number) => RecordCode.Format(number, "RE");

    public async Task<RentalBookingPage> ListAsync(string? search, string? status, int page, CancellationToken ct)
    {
        Require();
        var rows = Rows();
        if (!string.IsNullOrEmpty(status))
        {
            if (!States.Contains(status)) throw new InvalidData("Selecione uma situação disponível.");
            rows = rows.Where(row => row.Status == status);
        }
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, "RE");
            var scopedItems = Items(db, Company, Branch);
            rows = rows.Where(row => row.Client.Contains(term) || row.Booking.Number == number || scopedItems
                .Any(item => item.BookingId == row.Booking.Id && (item.Code.Contains(term) || item.Name.Contains(term))));
        }
        page = Math.Clamp(page, 1, 2200);
        var result = await rows.OrderByDescending(row => row.Booking.Number).Skip((page - 1) * RentalAvailability.PageSize)
            .Take(RentalAvailability.PageSize + 1).ToListAsync(ct);
        return new(result.Take(RentalAvailability.PageSize).Select(Summarize).ToArray(), page, result.Count > RentalAvailability.PageSize);
    }

    public async Task<RentalBookingView> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Rows().SingleOrDefaultAsync(row => row.Booking.Id == id, ct) ?? throw new MissingRecord();
        var data = row.Booking;
        var assets = await Items(db, Company, Branch).AsNoTracking().Where(item => item.BookingId == id).OrderBy(item => item.Code)
            .Select(item => new RentalBookingAsset(item.AssetId, item.Code, item.Name)).ToListAsync(ct);
        return new(Summarize(row), data.Version, data.ClientUnitId, Finance ? data.QuoteId : null,
            Finance && row.QuoteNumber.HasValue ? RecordCode.Format(row.QuoteNumber.Value, "OR") : null,
            Finance ? data.AgreedAmount : null, assets, data.Created, data.HeldSince, data.Confirmed, data.Cancelled, data.Reason,
            data.CancelledBy, row.Pending, row.HasContract);
    }

    public async Task<Guid?> FindByOrderAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Visible.AsNoTracking().Where(row => row.OrderId == id).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
    }

    public async Task<RentalQuoteView> QuoteSourceAsync(Guid quote, CancellationToken ct)
    {
        Require(finance: true);
        var row = await quotes.ReadAsync(quote, ct);
        if (row.Record.Archived || row.Record.State != RentalQuotes.Approved || row.Reserved || row.BookingCancelled)
            throw new InvalidData("Selecione um orçamento aprovado que ainda aguarde reserva.");
        return row;
    }

    public async Task<Guid?> FindByQuoteAsync(Guid id, CancellationToken ct)
    {
        Require(finance: true);
        return await Visible.AsNoTracking().Where(row => row.QuoteId == id).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
    }

    private async Task<(RentalBookingAsset[] Assets, decimal? Amount)> PrepareAsync(RentalBookingInput input, CancellationToken ct)
    {
        if (input.Starts is not DateOnly start || input.Ends is not DateOnly end || start.Year is < 2000 or > 2100 || end.Year is < 2000 or > 2100
            || start >= end || end.DayNumber - start.DayNumber > 365)
            throw new InvalidData("Informe um período de locação entre 1 e 365 dias.");
        var today = RentalAvailability.Today;
        if (input.ValidUntil is DateOnly limit && (limit < today || limit > start))
            throw new InvalidData("A validade deve ficar entre hoje e o início da locação.");
        if (!await db.ClientUnits.AnyAsync(row => row.CompanyId == Company && row.BranchId == Branch && row.Id == input.Client && row.Active, ct))
            throw new InvalidData("Selecione um cliente ativo da filial.");
        if (input.Assets is not { Length: > 0 and <= 20 } ids || ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Length)
            throw new InvalidData("Selecione de 1 a 20 equipamentos individuais diferentes.");
        var assets = await Catalog.Where(item => item.Active && ids.Contains(item.Id)).OrderBy(item => item.Code)
            .Select(item => new RentalBookingAsset(item.Id, item.Code, item.Name)).ToArrayAsync(ct);
        if (assets.Length != ids.Length || string.Join(", ", assets.Select(item => item.Code)).Length > 300)
            throw new InvalidData("Use códigos ativos da filial que caibam no acervo da ordem.");
        decimal? amount = RentalPricing.OptionalMoney(input.AgreedAmount, "Valor acordado");
        if (input.Quote is Guid quote)
        {
            var source = await QuoteSourceAsync(quote, ct);
            if (source.Record.ClientUnitId != input.Client || source.Record.Starts != start || source.Record.Ends != end
                || !source.Scope.Lines.Select(row => row.Asset).Order().SequenceEqual(ids.Order()))
                throw new InvalidData("Mantenha o cliente, o período e os equipamentos do orçamento aprovado.");
            amount = null;
        }
        else if (amount is not > 0) throw new InvalidData("Informe um valor acordado maior que zero.");
        return (assets, amount);
    }

    public async Task<Guid> SaveAsync(Guid? id, RentalBookingInput input, CancellationToken ct)
    {
        await LockAsync(ct, finance: true);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique a operação de gravação.");
        var hash = RentalPricing.Hash(new { input.Client, input.Quote, Assets = input.Assets?.Order().ToArray(), input.Starts, input.Ends, input.ValidUntil, input.AgreedAmount });
        var row = await Visible.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id is null && row is not null) return row.CreateHash == hash ? key : throw new ConcurrentEdit("O identificador já foi usado.");
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null)
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (row.OrderId.HasValue || row.Confirmed.HasValue || row.Cancelled.HasValue || row.QuoteId != input.Quote
                || row.HeldSince.HasValue && row.ValidUntil >= RentalAvailability.Today)
                throw new InvalidData("Edite um rascunho ou bloqueio vencido mantendo o orçamento original.");
        }
        if (input.Quote.HasValue && await Local.AnyAsync(item => item.QuoteId == input.Quote && item.Id != key, ct))
            throw new ConcurrentEdit("Já existe uma reserva vinculada a este orçamento.");
        var (chosen, amount) = await PrepareAsync(input, ct);
        if (row is null)
        {
            row = new() { Id = key, CompanyId = Company, BranchId = Branch, OwnerId = Actor, QuoteId = input.Quote,
                Created = DateTimeOffset.UtcNow, CreateHash = hash };
            db.RentalBookings.Add(row);
        }
        else { row.Version++; row.HeldSince = null; }
        row.ClientUnitId = input.Client;
        row.Starts = input.Starts!.Value;
        row.Ends = input.Ends!.Value;
        row.ValidUntil = input.ValidUntil;
        row.AgreedAmount = amount;
        var before = id.HasValue ? await Items(db, Company, Branch).Where(item => item.BookingId == key).ToListAsync(ct) : [];
        db.RentalBookingItems.RemoveRange(before.Where(item => chosen.All(asset => asset.Id != item.AssetId)));
        db.RentalBookingItems.AddRange(chosen.Where(asset => before.All(item => item.AssetId != asset.Id))
            .Select(asset => new RentalBookingItem { CompanyId = Company, BranchId = Branch, BookingId = key,
                AssetId = asset.Id, Code = asset.Code, Name = asset.Name }));
        audit.Log(key, id.HasValue ? "locacao.reserva_editar" : "locacao.reserva_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }
}
