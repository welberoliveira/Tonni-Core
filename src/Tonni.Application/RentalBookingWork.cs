using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalBookingStage(Guid Id, string Code, IReadOnlyDictionary<string, string> Fields, DateOnly Ends);

public sealed partial class WorkService
{
    private async Task<string[]> BookingCodesAsync(WorkOrder order, Guid booking, CancellationToken ct) =>
        await RentalBookings.Items(db, order.CompanyId, order.BranchId).Where(item => item.BookingId == booking)
            .OrderBy(item => item.Code).Select(item => item.Code).ToArrayAsync(ct);

    public async Task<RentalBookingStage?> BookingStageAsync(Guid id, string stage, CancellationToken ct)
    {
        if (product.Slug != "locacao" || stage is not ("acervo" or "orcamentos" or "reservas" or "contratos" or "saidas" or "devolucoes" or "vistorias" or "receber")) return null;
        var order = await Visible().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var booking = await RentalBookings.ResolveOrder(db, order).AsNoTracking().SingleOrDefaultAsync(ct);
        if (booking is null) return null;
        var mayViewValues = access.Unit.Can(Permission.Finance) || stage is not ("orcamentos" or "receber");
        var fields = mayViewValues ? await RentalBookingFieldsAsync(order, booking, stage, ct) : new Dictionary<string, string>();
        return new(booking.Id, RentalBookings.Code(booking.Number), fields, booking.Ends);
    }

    private async Task<IReadOnlyDictionary<string, string>> RentalBookingFieldsAsync(WorkOrder order, RentalBooking booking, string stage,
        CancellationToken ct)
    {
        var fields = RentalBookings.Fields(booking, stage, stage is "acervo" or "reservas" ? await BookingCodesAsync(order, booking.Id, ct) : []);
        if (stage == "receber" && await RentalAmendments.ExtraAsync(db, order, ct) is decimal extra)
        {
            var settlement = new Dictionary<string, string>(fields) { ["acrescimo"] = extra.ToString("0.00", CultureInfo.InvariantCulture) };
            if (!settlement.ContainsKey("valor") && await RentalAmendments.OriginalAmountAsync(db, order, ct) is { } recorded)
                settlement["valor"] = recorded;
            return settlement;
        }
        return fields;
    }

    private async Task SupplyRentalBookingAsync(WorkOrder order, string stage, Dictionary<string, string?> supplied, CancellationToken ct)
    {
        if (stage is not ("acervo" or "orcamentos" or "reservas" or "receber")) return;
        var booking = await RentalBookings.ResolveOrder(db, order).AsNoTracking().SingleOrDefaultAsync(ct);
        if (booking is null) return;
        EnsureBookingOrder(order, booking);
        foreach (var (key, value) in await RentalBookingFieldsAsync(order, booking, stage, ct))
        {
            if (supplied.GetValueOrDefault(key) is { Length: > 0 } entered && !MatchesRentalField(key, entered, value))
                throw new InvalidData("Confira os dados que vêm da reserva e das alterações contratuais vinculadas à locação.");
            supplied[key] = value;
        }
    }

    private async Task<RentalBooking?> ValidateRentalBookingStepAsync(WorkOrder order, Stage[] layout, Stage stage, int target,
        Dictionary<string, string> values, CancellationToken ct)
    {
        var booking = await RentalBookings.ResolveOrder(db, order).SingleOrDefaultAsync(ct);
        if (booking is null) return null;
        EnsureBookingOrder(order, booking);
        var reservation = Array.FindIndex(layout, step => step.Key == "reservas");
        if (reservation >= 0 && order.Step < reservation && target > reservation)
            throw new InvalidData("Confirme a reserva antes de avançar ao contrato ou à retirada.");
        var handoff = Array.FindIndex(layout, step => step.Key == RentalDeliveries.StageKey);
        if (handoff >= 0 && order.Step < handoff && target > handoff)
            throw new InvalidData("Registre a retirada ou entrega antes de avançar à devolução.");
        var inspection = Array.FindIndex(layout, step => step.Key == RentalInspectionStage);
        if (inspection >= 0 && order.Step < inspection && target > inspection)
            throw new InvalidData("Vistorie as unidades devolvidas antes de avançar ao acerto.");
        var settlement = Array.FindIndex(layout, stage => stage.Key == "receber");
        if (settlement >= 0 && order.Step < settlement && target > settlement)
            throw new InvalidData("Registre o acerto financeiro para concluir a locação.");
        if (stage.Key is "acervo" or "orcamentos" or "reservas" or "receber")
        {
            var binding = await RentalBookingFieldsAsync(order, booking, stage.Key, ct);
            if (binding.Any(item => !values.TryGetValue(item.Key, out var actual) || !MatchesRentalField(item.Key, actual, item.Value)))
                throw new ConcurrentEdit("Confira o período, os equipamentos e os valores da reserva atual.");
        }
        return booking;
    }

    private static void EnsureBookingOrder(WorkOrder order, RentalBooking booking)
    {
        if (booking.Cancelled.HasValue || booking.ClientUnitId != order.ClientUnitId || booking.OrderId.HasValue && booking.OrderId != order.Id)
            throw new InvalidData("A reserva foi cancelada ou pertence a outra locação.");
    }

    private async Task RecordRentalBookingAsync(WorkOrder order, RentalBooking? booking, DateOnly start, DateOnly end, string[] codes,
        Guid actor, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (booking is null)
        {
            var quote = await RentalQuotes.ForOrder(db, order).AsNoTracking().Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
            booking = new() { Id = Guid.NewGuid(), CompanyId = order.CompanyId, BranchId = order.BranchId, ClientUnitId = order.ClientUnitId,
                OrderId = order.Id, OwnerId = actor, QuoteId = quote, Starts = start, Ends = end, Created = now };
            db.RentalBookings.Add(booking);
            var catalog = await db.Catalog.AsNoTracking().Where(item => item.CompanyId == order.CompanyId && item.BranchId == order.BranchId
                && codes.Contains(item.Code)).ToListAsync(ct);
            var lookup = catalog.ToDictionary(item => item.Code, StringComparer.OrdinalIgnoreCase);
            db.RentalBookingItems.AddRange(codes.Select(code => new RentalBookingItem { CompanyId = order.CompanyId, BranchId = order.BranchId,
                BookingId = booking.Id, Code = code, AssetId = lookup.GetValueOrDefault(code)?.Id, Name = lookup.GetValueOrDefault(code)?.Name ?? "" }));
        }
        else
        {
            if (booking.Confirmed.HasValue) throw new ConcurrentEdit("A reserva desta locação já foi confirmada.");
            var assets = await BookingCodesAsync(order, booking.Id, ct);
            if (!codes.Order(StringComparer.Ordinal).SequenceEqual(assets.Order(StringComparer.Ordinal)))
                throw new InvalidData("A etapa de acervo deve conter os códigos da reserva vinculada.");
            booking.OrderId = order.Id;
            booking.Version++;
        }
        booking.Confirmed = now;
        await RentalCalendar.EnqueueAsync(db, order.CompanyId, order.BranchId, booking.Id, RentalCalendar.Booking, ct);
        security.Log(booking.Id, "locacao.reserva_confirmar");
    }
}
