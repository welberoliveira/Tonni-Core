using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterAppointmentInput(DateOnly? Day, TimeOnly? Time);
public sealed record WaterAgendaFilter(string? Search, string? State, DateOnly? Start, DateOnly? End, bool Archived, int Page = 1, bool AwaitingDelivery = false);
public sealed record WaterAgendaRow(Guid Id, string Code, string Title, string Client, DateOnly Due,
    DateTimeOffset? ScheduledAt, string State, int Version, bool Editable, bool FiscalAvailable);
public sealed record WaterAgendaResult(WaterAgendaFilter Filter, int Total, IReadOnlyList<WaterAgendaRow> Rows);

public sealed class WaterOrderAgenda(TonniDb db, Access access, AccessService audit, Product product, WorkService work)
{
    public const int PageSize = 25;
    public const string Title = "Agenda e ordens de serviço";
    public const string DocumentTitle = "Ordem de serviço";
    public const string Unscheduled = "a-agendar";
    public const string Scheduled = "agendada";
    public const string InProgress = "em-execucao";
    public const string Closed = "concluida";
    public const string Archived = "arquivada";
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static IReadOnlyDictionary<string, string> States { get; } = new Dictionary<string, string>
    {
        [Unscheduled] = "A agendar", [Scheduled] = "Agendada", [InProgress] = "Em execução",
        [Closed] = "Concluída", [Archived] = "Arquivada"
    };

    public async Task<WaterAgendaResult> ReadAsync(WaterAgendaFilter filter, CancellationToken ct, bool export = false)
    {
        EnsureWater(product);
        filter = filter with { Search = filter.Search?.Trim(), State = filter.State?.Trim() };
        if (filter.Search is { Length: > 180 } || filter.Page is < 1 or > 10000 ||
            !string.IsNullOrEmpty(filter.State) && (!States.ContainsKey(filter.State) || filter.State == Archived))
            throw new InvalidData("Confira os filtros da agenda.");
        if (filter.Start > filter.End || filter.Start is { } start && !ValidDay(start) || filter.End is { } end && !ValidDay(end))
            throw new InvalidData("Confira o período do agendamento.");

        var orders = work.Visible().AsNoTracking().Where(row => row.Archived == filter.Archived);
        if (filter.AwaitingDelivery) orders = WithoutDelivery(orders);
        if (filter.Start is { } first) orders = orders.Where(row => row.WaterScheduledAt >= DayStarts(first));
        if (filter.End is { } last) orders = orders.Where(row => row.WaterScheduledAt < DayStarts(last.AddDays(1)));
        orders = filter.State switch
        {
            Unscheduled => orders.Where(row => row.Closed == null && row.Step == 0 && row.WaterScheduledAt == null),
            Scheduled => orders.Where(row => row.Closed == null && row.Step == 0 && row.WaterScheduledAt != null),
            InProgress => orders.Where(row => row.Closed == null && row.Step > 0),
            Closed => orders.Where(row => row.Closed != null),
            _ => orders
        };
        var query = from order in orders
                    join unit in db.ClientUnits.AsNoTracking() on order.ClientUnitId equals unit.Id
                    join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                    select new { Order = order, client.Name };
        if (filter.Search is { Length: > 0 } search)
        {
            var sequence = RecordCode.Parse(search, RecordCode.OrderPrefix);
            query = query.Where(row => row.Order.SequenceNumber == sequence ||
                row.Order.Title.Contains(search) || row.Name.Contains(search));
        }
        var total = await query.CountAsync(ct);
        WaterOperationalReports.CheckSize(total, export);
        var mayPrepareFiscal = !export && FiscalDocuments.CanManage(access.Unit) && !filter.Archived;
        var ordered = query.OrderByDescending(row => row.Order.WaterScheduledAt ?? row.Order.Due).ThenBy(row => row.Order.Id);
        var page = export ? ordered.Take(WaterOperationalReports.ExportLimit + 1) : ordered.Skip((filter.Page - 1) * PageSize).Take(PageSize);
        var rows = await page.Select(row => new
            {
                row.Order, row.Name,
                FiscalAvailable = mayPrepareFiscal && db.WorkEvents.Any(entry => entry.CompanyId == row.Order.CompanyId
                    && entry.BranchId == row.Order.BranchId && entry.OrderId == row.Order.Id && entry.Stage == "entregas" && !entry.Held)
            }).ToListAsync(ct);
        var result = rows.Select(row => new WaterAgendaRow(row.Order.Id, row.Order.Number, row.Order.Title, row.Name,
            WorkService.DueDay(row.Order.Due), row.Order.WaterScheduledAt, State(row.Order), row.Order.Version,
            !row.Order.Archived && !row.Order.Closed.HasValue, row.FiscalAvailable)).ToArray();
        return new(filter, total, result);
    }

    internal IQueryable<WorkOrder> PendingDeliveries()
    {
        EnsureWater(product);
        return WithoutDelivery(work.Visible().AsNoTracking());
    }

    private IQueryable<WorkOrder> WithoutDelivery(IQueryable<WorkOrder> orders) =>
        orders.Where(row => !row.Archived && row.Closed == null && !db.WorkEvents.Any(entry => entry.CompanyId == row.CompanyId
            && entry.BranchId == row.BranchId && entry.OrderId == row.Id && entry.Stage == "entregas" && !entry.Held));

    public async Task<(byte[] Content, string Name)> DocumentAsync(Guid id, CancellationToken ct)
    {
        EnsureWater(product);
        var order = await work.Visible().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var result = await RenderAsync(db, access.Unit, order, ct);
        audit.Log(id, "agua.ordem_pdf");
        await db.SaveChangesAsync(ct);
        return result;
    }

    internal static async Task<(byte[] Content, string Name)> RenderAsync(TonniDb db, AllowedUnit unit, WorkOrder order, CancellationToken ct)
    {
        var client = await (from link in db.ClientUnits.AsNoTracking()
                            join person in db.Clients.AsNoTracking() on link.ClientId equals person.Id
                            where link.Id == order.ClientUnitId && link.CompanyId == order.CompanyId && link.BranchId == order.BranchId
                            select person.Name).SingleAsync(ct);
        var brand = order.Closed.HasValue
            ? await WaterDocumentBrand.ForVersionAsync(db, order.CompanyId, order.WaterBrandVersion, unit.Company, ct)
            : await WaterDocumentBrand.CurrentAsync(db, order.CompanyId, unit.Company, ct);
        var appointment = order.WaterScheduledAt is { } scheduled
            ? LocalTime(scheduled).ToString("dd/MM/yyyy 'às' HH:mm", Portuguese) + " (Brasília)" : "A agendar";
        var pdf = PdfReport.Create(DocumentTitle + " " + order.Number,
            [$"Empresa: {unit.Company} · Filial: {unit.Branch}", $"Cliente: {client}", $"Assunto: {order.Title}",
             $"Agendamento: {appointment}", $"Prazo: {WorkService.DueDay(order.Due):dd/MM/yyyy}", $"Situação: {States[State(order)]}"], brand: brand);
        return (pdf, order.Number + ".pdf");
    }

    public static DateTimeOffset LocalTime(DateTimeOffset timestamp) => TimeZoneInfo.ConvertTime(timestamp, SaoPaulo);

    internal static DateTimeOffset? ResolveAppointment(Product product, WaterAppointmentInput input)
    {
        EnsureWater(product);
        if (input.Day is null && input.Time is null) return null;
        if (input.Day is not { } day || input.Time is not { } time || !ValidDay(day))
            throw new InvalidData("Informe a data e o horário do agendamento ou deixe os dois campos vazios.");
        var local = day.ToDateTime(time);
        if (SaoPaulo.IsInvalidTime(local) || SaoPaulo.IsAmbiguousTime(local))
            throw new InvalidData("Escolha um horário válido em Brasília para esta data.");
        return new DateTimeOffset(local, SaoPaulo.GetUtcOffset(local)).ToUniversalTime();
    }

    private static DateTimeOffset DayStarts(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        if (SaoPaulo.IsInvalidTime(local)) local = local.AddHours(1);
        return new DateTimeOffset(local, SaoPaulo.GetUtcOffset(local)).ToUniversalTime();
    }

    private static bool ValidDay(DateOnly day) => day.Year is >= 1001 and <= 9998;

    private static string State(WorkOrder order) => order.Archived ? Archived : order.Closed.HasValue ? Closed
        : order.Step > 0 ? InProgress : order.WaterScheduledAt.HasValue ? Scheduled : Unscheduled;

    private static void EnsureWater(Product product)
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
    }
}
