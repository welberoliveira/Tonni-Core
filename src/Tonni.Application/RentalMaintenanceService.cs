using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalOption(Guid Id, string Label);
public sealed record RentalMaintenanceInput(Guid Operation, Guid Asset, Guid? Inspection, string? Reason, DateOnly? Starts,
    DateOnly? Expected, Guid Responsible, string? Notes, int Version = 0);
public sealed class RentalMaintenanceView
{
    public RentalMaintenance Record { get; init; } = null!;
    public string AssetName { get; init; } = "";
    public string AssetCode { get; init; } = "";
    public string Responsible { get; init; } = "";
    public ushort? OrderNumber { get; init; }
    public bool CanReadOrder { get; init; }
    public string Code => RecordCode.Format(Record.Number, "MA");
    public string Status { get; init; } = "";
}
public sealed record RentalMaintenanceFilter(Guid? Asset, string? Search, string? Status, int Page = 1,
    Guid? Inspection = null, DateOnly? From = null, DateOnly? To = null);
public sealed record RentalMaintenancePage(IReadOnlyList<RentalMaintenanceView> Rows, int Page, bool More);
public sealed record RentalMaintenanceCounts(int Total, int Planned, int InProgress, int Released);
public sealed record RentalMaintenanceDirectory(IReadOnlyList<RentalMaintenanceView> Rows, int Page, bool More, RentalMaintenanceCounts Counts);

public sealed class RentalMaintenanceService(TonniDb db, Access access, AccessService audit, WorkService work, Product product)
{
    public const string Title = "Manutenção de equipamentos";
    public const string Planned = "Agendada";
    public const string InProgress = "Em manutenção";
    public const string Released = "Liberada";
    public const string Cancelled = "Cancelada";
    public static IReadOnlyList<string> Statuses { get; } = [Planned, InProgress, Released, Cancelled];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public bool Manage => access.Unit.Administrator && access.Unit.Can(Permission.Operations);
    public Guid Actor => access.User.Id;
    private IQueryable<RentalMaintenance> Local => db.RentalMaintenance.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<CatalogItem> Assets => db.Catalog.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public void Require(bool manage = false)
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    public async Task<IReadOnlyList<RentalOption>> AssetOptionsAsync(Guid? retained, CancellationToken ct)
    {
        Require(manage: true);
        return await Assets.Where(row => row.Active || row.Id == retained).OrderBy(row => row.Name).ThenBy(row => row.Code)
            .Select(row => new RentalOption(row.Id, row.Code + " · " + row.Name)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<RentalOption>> PeopleAsync(CancellationToken ct)
    {
        Require(manage: true);
        var users = await (from membership in db.Memberships.AsNoTracking()
                           join account in db.Accounts.AsNoTracking() on membership.AccountId equals account.Id
                           where membership.CompanyId == Company && membership.BranchId == Branch && membership.Active && account.Active
                           orderby account.Name select new { account.Id, account.Name, membership.Permissions }).ToListAsync(ct);
        return users.Where(row => row.Permissions.Contains(Permission.Operations)).Select(row => new RentalOption(row.Id, row.Name)).ToArray();
    }

    private IQueryable<WorkEvent> Inspections() => db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch
        && row.Stage == "vistorias" && !row.Held);

    public async Task<IReadOnlyList<RentalOption>> InspectionOptionsAsync(Guid? asset, Guid? retained, CancellationToken ct)
    {
        Require(manage: true);
        var rows = Inspections();
        if (asset.HasValue)
            rows = from row in rows
                   where (from booking in db.Reservations.AsNoTracking()
                          join item in Assets on booking.Asset equals item.Code
                          where booking.CompanyId == Company && booking.BranchId == Branch && booking.OrderId == row.OrderId && item.Id == asset
                          select booking.Id).Any() || row.Id == retained
                   select row;
        var orderRows = await (from row in rows
                               join order in db.Orders.AsNoTracking() on row.OrderId equals order.Id
                               orderby row.Id == retained descending, row.Created descending, row.Id
                               select new { row.Id, row.Created, order.SequenceNumber }).Take(60).ToListAsync(ct);
        return orderRows.Select(row => new RentalOption(row.Id, $"{RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix)} · {row.Created.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy}")).ToArray();
    }

    private IQueryable<RentalMaintenanceView> View(DateOnly today) => from row in Local.AsNoTracking()
        join asset in Assets on row.AssetId equals asset.Id
        join person in db.Accounts.AsNoTracking() on row.ResponsibleId equals person.Id
        join order in db.Orders.AsNoTracking().Where(item => item.CompanyId == Company && item.BranchId == Branch) on row.OrderId equals (Guid?)order.Id into sources
        from order in sources.DefaultIfEmpty()
        select new RentalMaintenanceView { Record = row, AssetName = asset.Name, AssetCode = asset.Code, Responsible = person.Name,
            OrderNumber = order == null ? null : (ushort?)order.SequenceNumber,
            Status = row.Cancelled ? Cancelled : row.Finished != null ? Released : row.Starts > today ? Planned : InProgress,
            CanReadOrder = order != null && (access.Unit.Administrator || order.AssignedId == Actor) };

    public Task<RentalMaintenancePage> ListAsync(Guid? asset, string? search, string? status, int page, CancellationToken ct, Guid? inspection = null) =>
        ListAsync(new(asset, search, status, page, inspection), ct);

    public async Task<RentalMaintenancePage> ListAsync(RentalMaintenanceFilter filter, CancellationToken ct)
    {
        Require();
        var rows = ByStatus(Matching(filter, RentalAvailability.Today), filter.Status);
        return await ReadPageAsync(rows, filter.Page, ct);
    }

    public async Task<RentalMaintenanceDirectory> DirectoryAsync(RentalMaintenanceFilter filter, CancellationToken ct)
    {
        Require();
        var matching = Matching(filter, RentalAvailability.Today);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct, shared: true)) throw new MissingRecord();
        var counts = await matching.GroupBy(row => row.Status).Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Status, row => row.Count, ct);
        var totals = new RentalMaintenanceCounts(counts.Values.Sum(), counts.GetValueOrDefault(Planned),
            counts.GetValueOrDefault(InProgress), counts.GetValueOrDefault(Released));
        var page = await ReadPageAsync(ByStatus(matching, filter.Status), filter.Page, ct);
        audit.Log(Branch, "locacao.manutencao_consultar");
        await db.SaveChangesAsync(ct);
        return new(page.Rows, page.Page, page.More, totals);
    }

    private IQueryable<RentalMaintenanceView> Matching(RentalMaintenanceFilter filter, DateOnly today)
    {
        if (!string.IsNullOrWhiteSpace(filter.Status) && !Statuses.Contains(filter.Status)) throw new InvalidData("Selecione uma situação disponível.");
        if (filter.From?.Year is < 2000 or > 2100 || filter.To?.Year is < 2000 or > 2100 || filter.From > filter.To)
            throw new InvalidData("Informe um intervalo válido entre 2000 e 2100.");
        var rows = View(today);
        if (filter.Asset is Guid asset) rows = rows.Where(row => row.Record.AssetId == asset);
        if (filter.Inspection is Guid inspection) rows = rows.Where(row => row.Record.InspectionId == inspection && row.CanReadOrder);
        if (filter.From is DateOnly from) rows = rows.Where(row => row.Record.Starts >= from);
        if (filter.To is DateOnly to) rows = rows.Where(row => row.Record.Starts <= to);
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, "MA");
            rows = rows.Where(row => row.Record.Number == number || row.AssetName.Contains(term) || row.AssetCode.Contains(term) || row.Record.Reason.Contains(term));
        }
        return rows;
    }

    private static IQueryable<RentalMaintenanceView> ByStatus(IQueryable<RentalMaintenanceView> rows, string? status) =>
        string.IsNullOrWhiteSpace(status) ? rows : rows.Where(row => row.Status == status);

    private static async Task<RentalMaintenancePage> ReadPageAsync(IQueryable<RentalMaintenanceView> rows, int page, CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 2200);
        var result = await rows.OrderBy(row => row.Record.Finished != null).ThenByDescending(row => row.Record.Starts).ThenByDescending(row => row.Record.Number)
            .Skip((page - 1) * RentalAvailability.PageSize).Take(RentalAvailability.PageSize + 1).ToListAsync(ct);
        return new(result.Take(RentalAvailability.PageSize).Select(ProtectOrigin).ToArray(), page, result.Count > RentalAvailability.PageSize);
    }

    public async Task<RentalMaintenanceView> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var result = await View(RentalAvailability.Today).SingleOrDefaultAsync(row => row.Record.Id == id, ct) ?? throw new MissingRecord();
        return ProtectOrigin(result);
    }

    private static RentalMaintenanceView ProtectOrigin(RentalMaintenanceView result)
    {
        if (result.CanReadOrder) return result;
        result.Record.OrderId = null;
        result.Record.InspectionId = null;
        return new() { Record = result.Record, AssetName = result.AssetName, AssetCode = result.AssetCode, Responsible = result.Responsible, Status = result.Status };
    }

    public async Task<int> AffectedReservationsAsync(RentalMaintenanceView item, CancellationToken ct)
    {
        Require();
        if (item.Record.Finished.HasValue) return 0;
        return await RentalAvailability.ReservationsDuring(db, Company, Branch, RentalAvailability.Today, item.Record.Starts, null)
            .CountAsync(row => row.Asset == item.AssetCode, ct);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require(manage: true);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    public async Task<Guid> SaveAsync(Guid? id, RentalMaintenanceInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique a operação de gravação.");
        if (input.Starts is not DateOnly starts || starts.Year is < 2000 or > 2100 || input.Expected is { Year: < 2000 or > 2100 }
            || input.Expected < starts) throw new InvalidData("Informe uma entrada válida e uma previsão igual ou posterior à entrada.");
        var reason = CompanyService.Text(input.Reason, "Motivo", 200);
        var notes = CompanyService.Text(input.Notes, "Observações", 2000, false);
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input with { Reason = reason, Notes = notes, Version = 0 })));
        var current = await Local.SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id is null && current is not null) return current.CreateHash == hash ? key : throw new ConcurrentEdit("O identificador já foi usado.");
        if (id.HasValue && current is null) throw new MissingRecord();
        if (current is not null)
        {
            if (current.Version != input.Version) throw new ConcurrentEdit();
            if (current.Finished.HasValue || current.AssetId != input.Asset || current.InspectionId != input.Inspection)
                throw new InvalidData("Edite um registro ativo, mantendo o equipamento e a vistoria de origem.");
            if (current.Starts <= RentalAvailability.Today && current.Starts != starts)
                throw new InvalidData("Mantenha a data de entrada de uma manutenção iniciada.");
        }
        var asset = await Assets.SingleOrDefaultAsync(item => item.Id == input.Asset && item.Active, ct) ?? throw new MissingRecord();
        await work.ValidateAssignmentAsync(input.Responsible, ct);
        if (await Local.AnyAsync(row => row.AssetId == asset.Id && row.Finished == null && row.Id != key, ct))
            throw new ConcurrentEdit("Já existe uma manutenção aberta para este equipamento.");
        Guid? order = current?.OrderId;
        if (current is null && input.Inspection is Guid source)
        {
            var entry = await Inspections().SingleOrDefaultAsync(row => row.Id == source, ct) ?? throw new MissingRecord();
            if (!await db.Reservations.AnyAsync(row => row.CompanyId == Company && row.BranchId == Branch && row.OrderId == entry.OrderId
                && row.Asset == asset.Code, ct)) throw new InvalidData("A vistoria selecionada é de outro equipamento.");
            order = entry.OrderId;
        }
        var record = current ?? new() { Id = key, CompanyId = Company, BranchId = Branch, AssetId = asset.Id, OrderId = order,
            InspectionId = input.Inspection, Created = DateTimeOffset.UtcNow, CreateHash = hash };
        record.Starts = starts;
        record.Expected = input.Expected;
        record.ResponsibleId = input.Responsible;
        record.Reason = reason;
        record.Notes = notes;
        if (current is null) db.RentalMaintenance.Add(record);
        else record.Version++;
        audit.Log(key, id.HasValue ? "locacao.manutencao_editar" : "locacao.manutencao_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task<RentalAvailabilityBlock> PreviewReleaseAsync(Guid id, CancellationToken ct)
    {
        Require(manage: true);
        var row = await ReadAsync(id, ct);
        var today = RentalAvailability.Today;
        if (row.Record.Finished.HasValue || row.Record.Starts > today) throw new InvalidData("A liberação exige manutenção em andamento.");
        return new("Liberada da manutenção", row.Record.Starts, today, null, null, null);
    }

    public async Task ChangeAsync(Guid id, int version, string? action, string? note, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var today = RentalAvailability.Today;
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Finished.HasValue) throw new InvalidData("A manutenção já foi encerrada.");
        var releases = action == "liberar" && row.Starts <= today;
        var cancels = action == "cancelar" && row.Starts > today;
        if (!releases && !cancels) throw new InvalidData("Selecione uma ação disponível para a situação da manutenção.");
        row.Resolution = CompanyService.Text(note, "Resultado", 1000);
        row.ReleasedOn = releases ? today : null;
        row.Cancelled = cancels;
        row.Finished = DateTimeOffset.UtcNow;
        row.Version++;
        audit.Log(id, "locacao.manutencao_" + action);
        await db.SaveChangesAsync(ct);
    }

    internal static async Task<IReadOnlyList<Guid>> FromInspectionAsync(TonniDb db, WorkOrder order, IReadOnlyCollection<Reservation> reservations,
        Guid inspection, Guid actor, Dictionary<string, string> values, CancellationToken ct)
    {
        if (!values.TryGetValue("manutencao", out var list)) return [];
        var codes = list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(code => code.ToUpperInvariant()).Distinct().ToArray();
        var assets = await db.Catalog.Where(item => item.CompanyId == order.CompanyId && item.BranchId == order.BranchId
            && item.Active && codes.Contains(item.Code)).ToListAsync(ct);
        if (codes.Length == 0 || assets.Count != codes.Length || assets.Any(item => !reservations.Any(row => row.Asset == item.Code)))
            throw new InvalidData("Informe apenas códigos ativos da reserva desta locação, separados por vírgula.");
        var today = RentalAvailability.Today;
        var result = new List<Guid>();
        foreach (var asset in assets)
        {
            var row = await db.RentalMaintenance.SingleOrDefaultAsync(item => item.CompanyId == order.CompanyId && item.BranchId == order.BranchId
                && item.AssetId == asset.Id && item.Finished == null, ct);
            if (row is null)
            {
                row = new() { Id = Guid.NewGuid(), CompanyId = order.CompanyId, BranchId = order.BranchId, AssetId = asset.Id, OrderId = order.Id,
                    InspectionId = inspection, ResponsibleId = actor, Starts = today, Created = DateTimeOffset.UtcNow,
                    Reason = "Encaminhado pela vistoria", Notes = values.GetValueOrDefault("condicao", "") };
                db.RentalMaintenance.Add(row);
            }
            else
            {
                if (row.Starts > today) row.Starts = today;
                if (row.InspectionId is null) { row.InspectionId = inspection; row.OrderId = order.Id; }
                row.Version++;
            }
            result.Add(row.Id);
        }
        values["manutencao"] = string.Join(", ", codes);
        return result;
    }
}
