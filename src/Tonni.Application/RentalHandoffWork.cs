using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalHandoffContext(Guid? Delivery, string Type, string Equipment, int Quantity, string? Address, string? Scheduled,
    string? Responsible, DateOnly? ReportedDay = null, string? ReportedReceiver = null);
public sealed record RentalHandoffPreview(RentalHandoffContext Source, DateOnly Day, string Receiver, RentalLocationChoice? Location = null);

public sealed partial class WorkService
{
    public async Task<RentalHandoffPreview> PreviewRentalHandoffAsync(Guid id, int version, Dictionary<string, string?> fields, CancellationToken ct)
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        var current = await GetAsync(id, false, ct);
        if (current.Order.Version != version) throw new ConcurrentEdit();
        if (!current.CanAdvance || current.Next?.Key != RentalDeliveries.StageKey || current.RentalHandoff is not { } handoff)
            throw new InvalidData("A operação precisa aguardar a retirada ou entrega.");
        var uploadFields = current.Next.Fields.Where(field => field.Kind == "file").Select(field => field.Key).ToHashSet();
        var input = fields.Where(pair => !uploadFields.Contains(pair.Key)).ToDictionary();
        await BindRentalHandoffAsync(current.Order, input, ct);
        var location = await ReadRentalLocationAsync(current.Order, input, returns: false, handoff.Type == RentalDeliveries.StorePickup, ct);
        var stage = current.Next with { Fields = current.Next.Fields.Where(field => field.Kind != "file").ToArray() };
        var values = ValidateFields(stage, input);
        var booking = await RentalBookings.ResolveOrder(db, current.Order).AsNoTracking().SingleOrDefaultAsync(ct);
        await CheckRentalHandoffAsync(current.Order, booking, values, current.History.Where(row => !row.Held).ToArray(), ct);
        return new(handoff, DateOnly.ParseExact(values["data"], "yyyy-MM-dd", CultureInfo.InvariantCulture), values["recebedor"], location);
    }

    private async Task<RentalHandoffContext> RentalHandoffAsync(WorkOrder order, CancellationToken ct)
    {
        var delivery = await RentalDeliveries.ForOrder(db, order).AsNoTracking().SingleOrDefaultAsync(ct);
        var plan = delivery is { Cancelled: null, CompletedEventId: null } ? delivery : null;
        var reported = delivery is null || plan is not null ? await ReportedRentalDeliveryAsync(order, ct) : null;
        if (plan is not null && (reported is null || plan.Id != reported.Quote || plan.ScheduledAt != reported.Occurred
            || plan.Address != reported.Address || plan.ResponsibleId != reported.Account))
            reported = null;
        var assets = await RentalDeliveries.ActiveUnits(db, order).AsNoTracking().OrderBy(row => row.Asset).Select(row => row.Asset).ToArrayAsync(ct);
        var occurrence = plan?.ScheduledAt ?? reported?.Occurred;
        return new(plan?.Id, occurrence.HasValue ? RentalDeliveries.SiteDelivery : RentalDeliveries.StorePickup,
            string.Join(", ", assets), assets.Length, plan?.Address ?? reported?.Address,
            occurrence.HasValue ? RentalDeliveries.UiTime(occurrence.Value) : null, plan?.Responsible ?? reported?.Responsible,
            reported is null ? null : ClimateAgenda.LocalDay(reported.Occurred), reported?.Receiver);
    }

    private sealed record ReportedRentalDelivery(Guid Quote, Guid Account, string Responsible, string Address,
        DateTimeOffset Occurred, string Receiver);

    private async Task<ReportedRentalDelivery?> ReportedRentalDeliveryAsync(WorkOrder order, CancellationToken ct)
    {
        var quote = await RentalDeliveries.ReportedOpenings(db).SingleOrDefaultAsync(row => row.OrderId == order.Id
            && row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.ClientUnitId == order.ClientUnitId, ct);
        if (quote is null || RentalQuotes.ReadSnapshot(quote.Snapshot).Opening is not
            { DeliveryDay: DateOnly day, DeliveryTime: TimeOnly time, DeliveryResponsible: Guid account, Receiver: { Length: > 0 } receiver })
            return null;
        var name = await db.Accounts.AsNoTracking().Where(row => row.Id == account).Select(row => row.Name).SingleOrDefaultAsync(ct)
            ?? throw new InvalidData("O responsável informado na abertura da locação está indisponível.");
        return new(quote.Id, account, name, quote.Site, ClimateAgenda.At(day, time), receiver);
    }

    private static Dictionary<string, string> HandoffFields(RentalHandoffContext context)
    {
        var fields = new Dictionary<string, string> { ["tipo"] = context.Type, ["equipamentos"] = context.Equipment,
            ["quantidade"] = context.Quantity.ToString(CultureInfo.InvariantCulture) };
        if (context.Address is not null) fields["endereco_entrega"] = context.Address;
        if (context.Scheduled is not null) fields["horario_programado"] = context.Scheduled;
        if (context.ReportedDay is DateOnly day)
        {
            fields["data"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            fields["recebedor"] = context.ReportedReceiver!;
        }
        return fields;
    }

    private async Task BindRentalHandoffAsync(WorkOrder order, Dictionary<string, string?> supplied, CancellationToken ct)
    {
        var context = await RentalHandoffAsync(order, ct);
        if (context.Quantity == 0) throw new InvalidData("Confirme os equipamentos da reserva antes de registrar a saída.");
        var binding = HandoffFields(context);
        if (supplied.GetValueOrDefault("tipo") is { Length: > 0 } type && type != context.Type)
            throw new InvalidData(context.ReportedDay.HasValue ? "Confirme a entrega informada na abertura da locação."
                : context.Delivery.HasValue ? "Confirme a entrega que já está agendada."
                : "Agende a entrega na obra antes de confirmar esse tipo de saída.");
        if (context.ReportedDay.HasValue && new[] { "data", "recebedor" }.Any(key =>
            supplied.GetValueOrDefault(key)?.Trim() is { Length: > 0 } value && value != binding[key]))
            throw new InvalidData("Confira a data e o recebedor informados na abertura da locação.");
        foreach (var key in new[] { "equipamentos", "quantidade", "endereco_entrega", "horario_programado" })
            if (supplied.GetValueOrDefault(key) is { Length: > 0 } suppliedValue && suppliedValue != binding.GetValueOrDefault(key))
                throw new InvalidData("Confira os dados da reserva e da entrega vinculadas à saída.");
        foreach (var pair in binding) supplied[pair.Key] = pair.Value;
    }

    private async Task CheckRentalHandoffAsync(WorkOrder order, RentalBooking? booking, IReadOnlyDictionary<string, string> values,
        IReadOnlyList<WorkEvent> prior, CancellationToken ct)
    {
        if (booking is null || !prior.Any(row => row.Stage == "contratos"))
            throw new InvalidData("Registre o contrato e confirme a reserva antes de registrar a saída.");
        if (prior.Any(row => row.Stage == RentalDeliveries.StageKey))
            throw new ConcurrentEdit("A saída destes equipamentos já foi confirmada.");
        var context = await RentalHandoffAsync(order, ct);
        var expected = HandoffFields(context);
        if (context.Delivery.HasValue && !context.ReportedDay.HasValue) await ValidateAssignmentAsync(order.AssignedId, ct);
        // Aprovações abertas antes da configuração da agenda continuam válidas como retirada em loja.
        var legacy = !values.ContainsKey("tipo") && context.Type == RentalDeliveries.StorePickup;
        if (!legacy && expected.Any(pair => values.GetValueOrDefault(pair.Key) != pair.Value))
            throw new ConcurrentEdit("Reabra a etapa e confira os dados da reserva e da agenda.");
        var units = await RentalDeliveries.ActiveUnits(db, order).AsNoTracking().ToArrayAsync(ct);
        var day = DateOnly.ParseExact(values["data"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
        await RentalDeliveries.CheckUnitsAsync(db, order, booking, units, day, ct);
    }

    private async Task RecordRentalDeliveryAsync(WorkOrder order, WorkEvent entry, CancellationToken ct)
    {
        var plan = await RentalDeliveries.ForOrder(db, order).SingleOrDefaultAsync(ct);
        if (plan is { Cancelled: not null }) return;
        if (plan is null)
        {
            var reported = await ReportedRentalDeliveryAsync(order, ct);
            if (reported is null) return;
            var booking = await RentalBookings.ResolveOrder(db, order).AsNoTracking().SingleAsync(ct);
            plan = new()
            {
                Id = reported.Quote, CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id, BookingId = booking.Id,
                Address = reported.Address, ScheduledAt = reported.Occurred, Created = DateTimeOffset.UtcNow,
                ResponsibleId = reported.Account, Responsible = reported.Responsible
            };
            db.RentalDeliveries.Add(plan);
            if (order.AssignedId is null && await AllowsAssignmentAsync(reported.Account, ct))
                order.AssignedId = reported.Account;
        }
        else plan.Version++;
        plan.CompletedEventId = entry.Id;
        await RentalCalendar.EnqueueAsync(db, order.CompanyId, order.BranchId, plan.Id, RentalCalendar.Delivery, ct);
        security.Log(plan.Id, "locacao.entrega_confirmar");
    }

    private static void CheckReplayedRentalHandoff(WorkEvent entry, WorkAction action) =>
        CheckReplayedRentalHandoff(Parse(entry.Values), action);

    private static void CheckReplayedRentalHandoff(IReadOnlyDictionary<string, string> recorded, WorkAction action)
    {
        foreach (var key in new[] { "tipo", "data", "recebedor" })
            if (action.Values?.GetValueOrDefault(key)?.Trim() is { Length: > 0 } requested && recorded.GetValueOrDefault(key) != requested)
                throw new ConcurrentEdit("O identificador já foi usado para outra saída.");
    }
}
