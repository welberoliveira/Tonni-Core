using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class RentalBookings
{
    private static readonly string[] Steps = ["acervo", "orcamentos", "reservas"];

    internal static IQueryable<RentalBooking> ResolveOrder(TonniDb db, WorkOrder order)
    {
        var quotes = RentalQuotes.ForOrder(db, order);
        return Within(db, order.CompanyId, order.BranchId).Where(row => row.OrderId == order.Id || row.OrderId == null && row.QuoteId != null
            && quotes.Any(quote => quote.Id == row.QuoteId));
    }

    public async Task<RentalBookingAvailability> PreviewAsync(Guid id, CancellationToken ct)
    {
        var view = await ReadAsync(id, ct);
        return await PreviewAsync(view.Assets, view.Summary.Starts, view.Summary.Ends, id, view.Summary.Order, ct);
    }

    public async Task<RentalBookingAvailability> PreviewDraftAsync(RentalBookingInput data, Guid? id, CancellationToken ct)
    {
        Require(finance: true);
        var own = id.HasValue ? await ReadAsync(id.Value, ct) : null;
        var (assets, _) = await PrepareAsync(data, ct);
        return await PreviewAsync(assets, data.Starts!.Value, data.Ends!.Value, id, own?.Summary.Order, ct);
    }

    internal async Task<RentalBookingAvailability> PreviewAsync(IReadOnlyList<RentalBookingAsset> assets, DateOnly start, DateOnly end,
        Guid? booking, Guid? order, CancellationToken ct)
    {
        var today = RentalAvailability.Today;
        var codes = assets.Select(asset => asset.Code).ToArray();
        var active = await Catalog.Where(item => item.Active && codes.Contains(item.Code)).Select(item => item.Code).ToListAsync(ct);
        var comparer = StringComparer.OrdinalIgnoreCase;
        var blocks = new List<RentalBookingConflict>(assets.Where(asset => !active.Contains(asset.Code, comparer))
            .Select(asset => new RentalBookingConflict(asset.Code, "Indisponível no acervo", null, null, start, end)));
        var confirmed = await (from row in RentalAvailability.ReservationsDuring(db, Company, Branch, today, start, end)
                               join other in Orders.AsNoTracking() on row.OrderId equals other.Id
                               join source in Local.AsNoTracking() on row.OrderId equals source.OrderId into matches
                               from source in matches.DefaultIfEmpty()
                               where codes.Contains(row.Asset) && row.OrderId != order
                               select new { row.Asset, row.Overdue, row.Starts, row.Ends, row.OrderId, other.AssignedId,
                                   Booking = source == null ? (Guid?)null : source.Id }).ToListAsync(ct);
        blocks.AddRange(confirmed.Select(row =>
        {
            var visible = Admin || row.AssignedId == Actor;
            return new RentalBookingConflict(row.Asset, row.Overdue ? "Prazo vencido · liberação pendente" : "Reserva confirmada",
                visible ? row.Booking : null, visible ? row.OrderId : null, row.Starts, row.Overdue ? null : row.Ends);
        }));
        var held = await RentalAvailability.HoldsDuring(db, Company, Branch, today, start, end).Where(row => codes.Contains(row.Code)
            && row.Booking.Id != booking && (order == null || row.Booking.OrderId != order)).ToListAsync(ct);
        blocks.AddRange(held.Select(row => new RentalBookingConflict(row.Code, Held, Admin || row.Booking.OwnerId == Actor ? row.Booking.Id : null,
            null, row.Booking.Starts, row.Booking.Ends)));
        var maintenance = await (from row in RentalAvailability.MaintenanceDuring(db, Company, Branch, start, end)
                                 join asset in Catalog on row.AssetId equals asset.Id where codes.Contains(asset.Code)
                                 select new { asset.Code, row.Starts, row.ReleasedOn }).ToListAsync(ct);
        blocks.AddRange(maintenance.Select(row => new RentalBookingConflict(row.Code, "Manutenção", null, null, row.Starts, row.ReleasedOn)));
        return new(assets.Count - blocks.Select(row => row.Asset).Distinct(comparer).Count(), blocks.OrderBy(row => row.Asset).ThenBy(row => row.Starts).ToArray());
    }

    public async Task HoldAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct, finance: true);
        var row = await Visible.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (row.HeldSince.HasValue && row.Version == version + 1 && row.Cancelled is null && row.Confirmed is null) return;
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Confirmed.HasValue || row.Cancelled.HasValue || row.OrderId.HasValue || row.ValidUntil is null || row.ValidUntil < RentalAvailability.Today)
            throw new InvalidData("Informe uma validade vigente em um rascunho antes de bloquear o equipamento.");
        if (row.HeldSince.HasValue) return;
        var check = await PreviewAsync(id, ct);
        if (check.Conflicts.FirstOrDefault() is { } conflict) throw new ConcurrentEdit($"{conflict.Asset} · {conflict.Status}.");
        row.HeldSince = DateTimeOffset.UtcNow;
        row.Version++;
        audit.Log(id, "locacao.reserva_bloquear");
        await db.SaveChangesAsync(ct);
    }

    public async Task<RentalQuoteConversion> ConfirmAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct, finance: true);
        var row = await Visible.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Cancelled.HasValue) throw new InvalidData("A reserva foi cancelada.");
        var current = row.OrderId is Guid existing ? await work.GetAsync(existing, false, ct) : null;
        if (current is not null && (row.Confirmed.HasValue || current.Approvals?.Any(item => item.Pending) == true))
            return Outcome(current);
        if (row.Version != version) throw new ConcurrentEdit();
        var check = await PreviewAsync(id, ct);
        if (check.Conflicts.FirstOrDefault() is { } conflict) throw new ConcurrentEdit($"{conflict.Asset} · {conflict.Status}.");
        if (row.QuoteId is Guid quote)
            return await quotes.ConvertAsync(quote, (await QuoteSourceAsync(quote, ct)).Record.Version, ct);
        if (current is null)
        {
            var idOrder = await work.CreateAsync(new("Reserva " + Code(row.Number), row.ClientUnitId, Actor, row.Starts), ct);
            row.OrderId = idOrder;
            row.Version++;
            audit.Log(id, "locacao.reserva_vincular");
            await db.SaveChangesAsync(ct);
            current = await work.GetAsync(idOrder, false, ct);
        }
        var codes = await Items(db, Company, Branch).AsNoTracking().Where(item => item.BookingId == id).OrderBy(item => item.Code)
            .Select(item => item.Code).ToArrayAsync(ct);
        return await ProgressAsync(work, current, stage => Fields(row, stage, codes), ct);
    }

    internal static async Task<RentalQuoteConversion> ProgressAsync(WorkService work, WorkView current,
        Func<string, IReadOnlyDictionary<string, string>> provide, CancellationToken ct)
    {
        foreach (var stage in Steps)
        {
            if (current.Next?.Key != stage) continue;
            var values = provide(stage).ToDictionary(item => item.Key, item => (string?)item.Value);
            if (stage == "acervo") values["condicao"] = "Condição a conferir na retirada";
            if (current.Next.Fields.Any(field => field.Required && !values.ContainsKey(field.Key))) break;
            var progress = await work.AdvanceAsync(current.Order.Id, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
            current = await work.GetAsync(current.Order.Id, false, ct);
            if (progress.Held || progress.AwaitingApproval) break;
        }
        return Outcome(current);
    }

    internal static RentalQuoteConversion Outcome(WorkView current) => new(current.Order.Id, current.Order.Number, current.Next?.Key,
        current.Approvals?.Any(approval => approval.Pending) == true, current.History.Any(item => item.Stage == "reservas" && !item.Held));

    internal static IReadOnlyDictionary<string, string> Fields(RentalBooking row, string stage, string[] codes) => stage switch
    {
        "acervo" => new Dictionary<string, string> { ["equipamento"] = string.Join(", ", codes) },
        "orcamentos" when row.AgreedAmount is decimal amount => new Dictionary<string, string>
        { ["valor"] = amount.ToString("0.00", CultureInfo.InvariantCulture), ["aceito"] = "true" },
        "reservas" => new Dictionary<string, string> { ["inicio"] = row.Starts.ToString("yyyy-MM-dd"), ["fim"] = row.Ends.ToString("yyyy-MM-dd"),
            ["quantidade"] = codes.Length.ToString(CultureInfo.InvariantCulture) },
        "receber" when row.AgreedAmount is decimal amount => new Dictionary<string, string> { ["valor"] = amount.ToString("0.00", CultureInfo.InvariantCulture) },
        _ => new Dictionary<string, string>()
    };

    public async Task<RentalBookingCancellation> PreviewCancelAsync(Guid id, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        var record = await Visible.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        return await PreviewCancelAsync(record, await LinkedOrderAsync(record, ct), ct);
    }

    private async Task<Guid?> LinkedOrderAsync(RentalBooking booking, CancellationToken ct) => booking.OrderId
        ?? (booking.QuoteId is Guid quote ? await db.RentalQuotes.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch
            && row.Id == quote).Select(row => row.OrderId).SingleOrDefaultAsync(ct) : null);

    private async Task<RentalBookingCancellation> PreviewCancelAsync(RentalBooking record, Guid? linked, CancellationToken ct)
    {
        if (record.Cancelled.HasValue) return new(0, "A reserva já foi cancelada.");
        if (linked.HasValue && await db.WorkEvents.AnyAsync(entry => entry.CompanyId == Company && entry.BranchId == Branch && entry.OrderId == linked
            && !entry.Held && (entry.Stage == "contratos" || entry.Stage == "saidas"), ct))
            return new(0, "A locação já tem contrato registrado. Consulte o fluxo de alteração do contrato.");
        if (linked.HasValue && await db.WorkApprovals.AnyAsync(entry => entry.CompanyId == Company && entry.BranchId == Branch && entry.OrderId == linked
            && entry.Approved == null, ct)) return new(0, "Decida a aprovação pendente antes de cancelar.");
        var active = linked is Guid order
            ? await db.Reservations.CountAsync(row => row.CompanyId == Company && row.BranchId == Branch && row.OrderId == order && row.Active, ct) : 0;
        if (active == 0 && record.Confirmed is null && record.HeldSince.HasValue && record.ValidUntil >= RentalAvailability.Today)
            active = await Items(db, Company, Branch).CountAsync(row => row.BookingId == record.Id, ct);
        return new(active, null);
    }

    public async Task CancelAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        access.RequireAdmin();
        await LockAsync(ct);
        var row = await Visible.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var note = CompanyService.Text(reason, "Motivo do cancelamento", 500);
        if (row.Cancelled.HasValue && row.Version == version + 1 && row.Reason == note) return;
        if (row.Version != version) throw new ConcurrentEdit();
        var linked = await LinkedOrderAsync(row, ct);
        var preview = await PreviewCancelAsync(row, linked, ct);
        if (preview.Problem is not null) throw new InvalidData(preview.Problem);
        if (linked is Guid order)
        {
            var operation = await Orders.SingleAsync(item => item.Id == order, ct);
            var assets = await db.Reservations.Where(item => item.CompanyId == Company && item.BranchId == Branch && item.OrderId == order && item.Active)
                .ToListAsync(ct);
            foreach (var asset in assets) asset.Active = false;
            operation.Archived = true;
            operation.Version++;
            row.OrderId = order;
        }
        row.Cancelled = DateTimeOffset.UtcNow;
        row.Reason = note;
        row.CancelledBy = access.User.Name;
        row.Version++;
        await RentalCalendar.EnqueueAsync(db, Company, Branch, row.Id, RentalCalendar.Booking, ct);
        audit.Log(id, "locacao.reserva_cancelar", detail: note);
        await db.SaveChangesAsync(ct);
    }
}
