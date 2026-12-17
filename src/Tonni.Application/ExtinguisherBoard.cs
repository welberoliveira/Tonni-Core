using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExtinguisherBoardFilter(string? View, string? Search, Guid? Technician, DateOnly? From, DateOnly? To,
    string? Column = null, int Page = 1);
public sealed record ExtinguisherBoardState(string Key, string Label);
public sealed record ExtinguisherBoardCard(Guid Id, ushort Number, string Title, string Client, Guid? TechnicianId, string? Technician,
    DateTimeOffset Due, DateTimeOffset? Closed, bool Received, Guid? Appointment, DateOnly? AppointmentDay, int? StartMinute,
    string? AppointmentKind, decimal? Amount, string State, int? PromisedMinute = null, decimal? EstimatedAmount = null)
{
    public string Code => RecordCode.Format(Number, RecordCode.OrderPrefix);
}
public sealed record ExtinguisherBoardColumn(ExtinguisherBoardState State, int Count, int Page, int Pages, IReadOnlyList<ExtinguisherBoardCard> Cards);
public sealed record ExtinguisherBoardResult(ExtinguisherBoardFilter Filter, IReadOnlyList<ExtinguisherBoardColumn> Columns, decimal? OpenPrincipal);
public sealed record ExtinguisherAttemptInput(Guid Operation, string? Outcome, string? Channel, string? Note);
public sealed record ExtinguisherAttemptRow(Guid Id, DateTimeOffset Created, string Actor, string Outcome, string Channel, string Note);
public sealed record ExtinguisherAttemptHistory(Guid Order, string Number, string Title, bool MayAdd, IReadOnlyList<ExtinguisherAttemptRow> Rows);

public sealed class ExtinguisherBoard(TonniDb db, Access access, AccessService audit, WorkService work, Product product)
{
    public const string Path = "/ordens/quadro";
    public const string Title = "Quadro de ordens de Extintores";
    public const string Workshop = "oficina";
    public const string Booking = "agenda";
    public const string Finished = "concluido";
    public const string Scheduled = "agendado";
    public const string Pending = "tentando-agendar";
    public const string Todo = "a-fazer";
    public const string Intake = "recebimento";
    public const string InService = "em-servico";
    public const string Ready = "pronto";
    public const string Delivered = "entregue";
    public const string ClosedAttempt = "Encerrada";
    private const int PageSize = 10;

    private static readonly ExtinguisherBoardState[] WorkshopStates =
        [new(Intake, "Recebimento"), new(InService, "Em manutenção ou recarga"), new(Ready, "Pronto"), new(Delivered, "Entregue")];
    private static readonly ExtinguisherBoardState[] BookingStates =
        [new(Todo, "A fazer"), new(Pending, "Tentando agendar"), new(Scheduled, "Agendado"), new(Finished, "Concluído")];
    public static IReadOnlyList<string> Channels { get; } = ["Telefone", "WhatsApp", "E-mail", "Presencial"];
    public static IReadOnlyList<string> Outcomes { get; } = ["Aguardando retorno", "Sem retorno", "Reagendar", ClosedAttempt];
    public bool MayManage => access.Unit.Administrator;
    public static DateOnly Today => WorkService.DueDay(DateTimeOffset.UtcNow);

    private IQueryable<ExtinguisherBookingAttempt> Attempts => db.ExtinguisherBookingAttempts.Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private IQueryable<WorkEvent> ConfirmedEvents => db.WorkEvents.AsNoTracking().Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && !row.Held);
    private IQueryable<ExtinguisherReceipt> Receipts => db.ExtinguisherReceipts.AsNoTracking().Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<Guid> SealedOrders => ConfirmedEvents.Where(row => row.Stage == "selos").Select(row => row.OrderId);
    private IQueryable<Guid> DeliveredOrders => ConfirmedEvents.Where(row => row.Stage == "expedicao").Select(row => row.OrderId)
        .Concat(Receipts.Where(row => row.ReleasedOn.HasValue).Select(row => row.OrderId));

    internal IQueryable<WorkOrder> ReadyOrders()
    {
        var delivered = DeliveredOrders;
        var sealedOrders = SealedOrders;
        return work.Visible().AsNoTracking().Where(row => !row.Archived && row.Closed == null
            && sealedOrders.Contains(row.Id) && !delivered.Contains(row.Id));
    }

    internal IQueryable<ExtinguisherAppointment> LinkedAppointments() => db.ExtinguisherAppointments.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.Cancelled == null && row.OrderId != null);

    internal IQueryable<ExtinguisherAppointment> ActiveAppointments()
    {
        var events = ConfirmedEvents;
        return LinkedAppointments().Where(row => !events.Any(entry => entry.OrderId == row.OrderId && entry.Stage ==
                (row.Kind == "Coleta" ? "recebimentos" : row.Kind == "Recarga" ? "recargas" : "expedicao")));
    }

    internal IQueryable<Guid> ClientsWaitingForBooking()
    {
        Require();
        var appointments = ActiveAppointments();
        var attempts = Attempts.AsNoTracking();
        return from order in work.Visible().AsNoTracking()
               where !order.Archived && order.Closed == null && !appointments.Any(row => row.OrderId == order.Id)
               let outcome = attempts.Where(row => row.OrderId == order.Id).OrderByDescending(row => row.Created).ThenByDescending(row => row.Id)
                   .Select(row => row.Outcome).FirstOrDefault()
               where outcome != null && outcome != ClosedAttempt
               select order.ClientUnitId;
    }

    public void Require(bool manage = false)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    public async Task<ExtinguisherBoardResult> ReadAsync(ExtinguisherBoardFilter input, CancellationToken ct)
    {
        Require();
        var view = string.IsNullOrEmpty(input.View) ? Workshop : input.View;
        var states = view switch { Workshop => WorkshopStates, Booking => BookingStates, _ => throw new InvalidData("Escolha uma visão do quadro.") };
        if (input.Column is { Length: > 0 } column && !states.Any(state => state.Key == column))
            throw new InvalidData("Selecione uma coluna do quadro.");
        var from = input.From;
        var to = input.To;
        if (view == Booking && from is null && to is null)
        {
            var today = Today;
            from = today.AddDays(-15);
            to = today.AddDays(15);
        }
        if (from is { Year: < 1000 } || to is { Year: < 1000 } || from > to || to == DateOnly.MaxValue)
            throw new InvalidData("Confira as datas de prazo.");
        if (!MayManage && input.Technician is Guid technician && technician != access.User.Id) throw new AccessDenied();
        var term = CompanyService.Text(input.Search, "Busca", 150, false);
        var orders = work.Visible().AsNoTracking().Where(row => !row.Archived);
        if (input.Technician is Guid selected) orders = orders.Where(row => row.AssignedId == selected);
        if (from is DateOnly start) orders = orders.Where(row => row.Due >= WorkService.StartOfDueDay(start));
        if (to is DateOnly end) orders = orders.Where(row => row.Due < WorkService.StartOfDueDay(end.AddDays(1)));

        var finance = access.Unit.Can(Permission.Finance);
        var local = db.ClientUnits.AsNoTracking();
        var matching = from order in orders
                       join unit in local on new { order.CompanyId, order.BranchId, Id = order.ClientUnitId }
                           equals new { unit.CompanyId, unit.BranchId, unit.Id }
                       join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                       select new { Order = order, Client = client.Name };
        if (term.Length > 0)
        {
            var sequence = RecordCode.Parse(term, RecordCode.OrderPrefix);
            var legacyPattern = RecordCode.LegacyIdPrefix(term, RecordCode.OrderPrefix) is { } fragment ? fragment + "%" : null;
            matching = matching.Where(row => row.Order.SequenceNumber == sequence
                || legacyPattern != null && EF.Functions.Like(row.Order.Id.ToString().Replace("-", ""), legacyPattern)
                || row.Order.Title.Contains(term) || row.Client.Contains(term));
        }
        decimal? openPrincipal = null;
        if (finance)
        {
            var ids = matching.Select(row => (Guid?)row.Order.Id);
            openPrincipal = await db.WorkshopReceivables.AsNoTracking().Where(row => row.CompanyId == access.CompanyId
                && row.BranchId == access.BranchId && row.OrderId.HasValue && row.CancelledAt == null && ids.Contains(row.OrderId)
                && row.Amount > row.Received).SumAsync(row => (decimal?)(row.Amount - row.Received), ct) ?? 0m;
        }

        var events = ConfirmedEvents;
        var receipts = Receipts;
        var sealedOrders = SealedOrders;
        var deliveredOrders = DeliveredOrders;
        var activeAppointments = ActiveAppointments();
        var cards = from row in matching
                    let order = row.Order
                    join person in db.Accounts.AsNoTracking() on order.AssignedId equals (Guid?)person.Id into people
                    from person in people.DefaultIfEmpty()
                    let appointment = activeAppointments.Where(item => item.OrderId == order.Id)
                        .OrderBy(item => item.Day).ThenBy(item => item.StartMinute).ThenBy(item => item.Id)
                        .Select(item => (Guid?)item.Id).FirstOrDefault()
                    let delivered = order.Closed != null || deliveredOrders.Contains(order.Id)
                    let received = receipts.Any(item => item.OrderId == order.Id)
                        || events.Any(item => item.OrderId == order.Id && item.Stage == "recebimentos")
                    let trying = Attempts.AsNoTracking().Where(item => item.OrderId == order.Id)
                        .OrderByDescending(item => item.Created).ThenByDescending(item => item.Id).Select(item => item.Outcome)
                        .FirstOrDefault()
                    let state = view == Booking
                        ? order.Closed != null ? Finished : appointment != null ? Scheduled : trying != null && trying != ClosedAttempt ? Pending : Todo
                        : delivered ? Delivered : sealedOrders.Contains(order.Id) ? Ready
                        : receipts.Any(item => item.OrderId == order.Id && item.BatchedOn != null)
                            || events.Any(item => item.OrderId == order.Id && (item.Stage == "lotes" || item.Stage == "inspecoes" || item.Stage == "recargas"))
                            ? InService : Intake
                    select new { Order = order, row.Client, Technician = person == null ? null : person.Name,
                        Appointment = appointment, Received = received, State = state };
        var results = new List<ExtinguisherBoardColumn>(states.Length);
        foreach (var state in states)
        {
            var columnRows = cards.Where(item => item.State == state.Key);
            var total = await columnRows.CountAsync(ct);
            var pages = Math.Max(1, (total + PageSize - 1) / PageSize);
            var page = state.Key == input.Column ? Math.Clamp(input.Page, 1, pages) : 1;
            var visible = await columnRows.OrderBy(item => item.Order.Due).ThenBy(item => item.Order.SequenceNumber).ThenBy(item => item.Order.Id)
                .Skip((page - 1) * PageSize).Take(PageSize).Select(item => new
                {
                    item.Order.Id, item.Order.SequenceNumber, item.Order.Title, item.Client, item.Order.AssignedId,
                    item.Technician, item.Order.Due, item.Order.Closed, item.Received, item.Appointment,
                    Amount = finance ? (decimal?)item.Order.Amount : null
                }).ToArrayAsync(ct);
            var appointmentIds = visible.Where(item => item.Appointment.HasValue).Select(item => item.Appointment!.Value).ToArray();
            var scheduled = await activeAppointments.Where(item => appointmentIds.Contains(item.Id))
                .Select(item => new { item.Id, item.Day, item.StartMinute, item.Kind }).ToDictionaryAsync(item => item.Id, ct);
            var visibleIds = visible.Select(item => item.Id).ToArray();
            var openings = await db.ExtinguisherOrderOpenings.AsNoTracking()
                .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && visibleIds.Contains(row.OrderId))
                .Select(row => new { row.OrderId, row.PromisedMinute, Estimate = finance ? row.EstimatedAmount : null })
                .ToDictionaryAsync(row => row.OrderId, ct);
            var entries = visible.Select(item =>
            {
                var booking = item.Appointment is Guid id ? scheduled.GetValueOrDefault(id) : null;
                var opening = openings.GetValueOrDefault(item.Id);
                return new ExtinguisherBoardCard(item.Id, item.SequenceNumber, item.Title, item.Client, item.AssignedId, item.Technician,
                    item.Due, item.Closed, item.Received, booking?.Id, booking?.Day, booking?.StartMinute, booking?.Kind, item.Amount, state.Key,
                    opening?.PromisedMinute, opening?.Estimate);
            }).ToArray();
            results.Add(new(state, total, page, pages, entries));
        }
        return new(input with { View = view, Search = term, From = from, To = to }, results, openPrincipal);
    }

    public async Task<ExtinguisherAttemptHistory> HistoryAsync(Guid order, CancellationToken ct)
    {
        Require();
        var row = await work.Visible().AsNoTracking().SingleOrDefaultAsync(item => item.Id == order, ct) ?? throw new MissingRecord();
        var rows = await (from attempt in Attempts.AsNoTracking()
                          join actor in db.Accounts.AsNoTracking() on attempt.ActorId equals actor.Id into people
                          from actor in people.DefaultIfEmpty()
                          where attempt.OrderId == order
                          orderby attempt.Created descending, attempt.Id descending
                          select new ExtinguisherAttemptRow(attempt.Id, attempt.Created, actor == null ? "Usuário da filial" : actor.Name,
                              attempt.Outcome, attempt.Channel, attempt.Note)).Take(100).ToArrayAsync(ct);
        return new(order, row.Number, row.Title, MayManage && row.Closed is null && !row.Archived, rows);
    }

    public async Task<Guid> AddAttemptAsync(Guid orderId, ExtinguisherAttemptInput input, CancellationToken ct)
    {
        Require(manage: true);
        if (input.Operation == Guid.Empty || !Outcomes.Contains(input.Outcome) || !Channels.Contains(input.Channel))
            throw new InvalidData("Informe o canal e o resultado da tentativa.");
        var note = CompanyService.Text(input.Note, "Observações", 500, false);
        var company = access.CompanyId;
        var branch = access.BranchId;
        if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct)
            || !await DbScope.BranchAdministratorAsync(db, company, branch, access.User.Id, ct))
            throw new AccessDenied();
        var current = await db.Memberships.AsNoTracking().SingleAsync(row => row.CompanyId == company && row.BranchId == branch
            && row.AccountId == access.User.Id, ct);
        if (!current.Permissions.Contains(Permission.Operations)) throw new AccessDenied();
        var order = await work.Visible().AsNoTracking().SingleOrDefaultAsync(row => row.Id == orderId, ct) ?? throw new MissingRecord();
        var previous = await Attempts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (previous is not null)
        {
            if (previous.OrderId != orderId || previous.ActorId != access.User.Id || previous.Outcome != input.Outcome
                || previous.Channel != input.Channel || previous.Note != note) throw new ConcurrentEdit();
            return previous.Id;
        }
        if (order.Archived || order.Closed != null) throw new InvalidData("Selecione uma ordem aberta para registrar a tentativa.");
        db.ExtinguisherBookingAttempts.Add(new() { Id = input.Operation, CompanyId = company, BranchId = branch,
            OrderId = orderId, ActorId = access.User.Id, Created = DateTimeOffset.UtcNow, Outcome = input.Outcome!, Channel = input.Channel!, Note = note });
        audit.Log(orderId, "oficina.agendar_tentativa");
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException error) when (error.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        { throw new ConcurrentEdit(); }
        return input.Operation;
    }
}
