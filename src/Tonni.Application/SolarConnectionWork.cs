using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarConnectionStageContext(Guid Project, Guid? Id, string? Code, string? Protocol, string? Status, bool Registered,
    IReadOnlyList<SolarTechnicalReference>? Documents = null)
{
    public bool CanRegister => Status == SolarEngineering.ConnectionApproved && !Registered;
}
public sealed record SolarConnectionReceipt(Guid Id, string Code, string Distributor, string Protocol, DateOnly Submitted, DateOnly Approved);

public sealed partial class WorkService
{
    private const string ConnectionRecord = "__solar_homologacao";
    private sealed record ConnectionStamp(SolarConnectionReceipt Receipt, string Documents);
    private IQueryable<SolarConnection> ConnectionForOrder(WorkOrder order) => db.SolarConnections
        .Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id);

    public async Task<SolarConnectionStageContext?> SolarConnectionStageAsync(Guid id, CancellationToken ct)
    {
        if (product.Slug != "energia-solar") return null;
        var order = await Visible().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var project = await RegisteredSolarProjectAsync(order, ct);
        if (project is null) return null;
        var docket = await ConnectionForOrder(order).AsNoTracking().Where(row => row.ProjectId == project.Value)
            .Select(row => new { row.Id, row.Number, row.Protocol, row.Status, Registered = row.RegisteredEventId != null }).SingleOrDefaultAsync(ct);
        if (docket is null) return new(project.Value, null, null, null, null, false);
        var package = docket.Status == SolarEngineering.ConnectionApproved
            ? await db.SolarConnectionEntries.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
                && row.OrderId == order.Id && row.ConnectionId == docket.Id && row.Action == "aprovar").Select(row => row.Documents).SingleAsync(ct) : null;
        return new(project.Value, docket.Id, SolarEngineering.ConnectionCode(docket.Number), docket.Protocol, docket.Status, docket.Registered,
            package is null ? null : SolarEngineering.ReadConnectionDocuments(package));
    }

    private Task<Guid?> RegisteredSolarProjectAsync(WorkOrder order, CancellationToken ct) => SolarProjectRows(order).AsNoTracking()
        .Where(row => row.RegisteredEventId != null).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);

    private async Task<ConnectionStamp?> FillSolarConnectionAsync(WorkOrder order, IDictionary<string, string?> supplied, CancellationToken ct)
    {
        var project = await RegisteredSolarProjectAsync(order, ct);
        if (project is null) return null;
        var docket = await ConnectionForOrder(order).AsNoTracking().Where(row => row.ProjectId == project.Value)
            .Select(row => new { row.Id, row.Number, row.Distributor, row.Status, row.RegisteredEventId }).SingleOrDefaultAsync(ct);
        if (docket?.Status != SolarEngineering.ConnectionApproved || docket.RegisteredEventId.HasValue)
            throw new InvalidData("Registre a aprovação da distribuidora na ficha de homologação antes de avançar para a entrega.");
        var movements = db.SolarConnectionEntries.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id && row.ConnectionId == docket.Id);
        var approved = await movements.Where(row => row.Action == "aprovar").Select(row => new { row.Attempt, row.Day, row.Protocol, row.Documents })
            .SingleAsync(ct);
        var submission = await movements.Where(row => row.Attempt == approved.Attempt && (row.Action == "protocolar" || row.Action == "reapresentar"))
            .Select(row => row.Day).SingleAsync(ct);
        supplied["protocolo"] = approved.Protocol;
        supplied["resultado"] = "Aprovado pela distribuidora";
        return new(new(docket.Id, SolarEngineering.ConnectionCode(docket.Number), docket.Distributor, approved.Protocol, submission, approved.Day), approved.Documents);
    }

    private async Task RecordSolarConnectionAsync(WorkOrder order, WorkEvent entry, Dictionary<string, string> values, CancellationToken ct)
    {
        if (!values.TryGetValue(ConnectionRecord, out var reference)) return;
        var receipt = JsonSerializer.Deserialize<SolarConnectionReceipt>(reference)!;
        var connection = await ConnectionForOrder(order).SingleOrDefaultAsync(row => row.Id == receipt.Id && row.RegisteredEventId == null
            && row.Status == SolarEngineering.ConnectionApproved, ct) ?? throw new ConcurrentEdit("A homologação já foi registrada na operação.");
        connection.RegisteredEventId = entry.Id;
        connection.Version++;
        security.Log(connection.Id, "solar.homologacao_registrar");
    }

    public static SolarConnectionReceipt? SolarConnectionAt(WorkEvent entry) => Parse(entry.Values).TryGetValue(ConnectionRecord, out var raw)
        ? JsonSerializer.Deserialize<SolarConnectionReceipt>(raw) : null;
}
