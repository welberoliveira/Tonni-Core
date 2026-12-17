using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarHandoverStageContext(Guid Project, SolarHandoverSnapshot? Draft, bool CanRegister, bool Registered, bool Active);

public sealed partial class WorkService
{
    private const string HandoverRecord = "__solar_entrega";
    private sealed record HandoverStamp(SolarHandoverSnapshot Record, string Documents);
    private IQueryable<SolarHandover> HandoverFor(WorkOrder order) => db.SolarHandovers.Where(row => row.CompanyId == order.CompanyId
        && row.BranchId == order.BranchId && row.OrderId == order.Id);

    public async Task<SolarHandoverStageContext?> SolarHandoverStageAsync(Guid id, CancellationToken ct)
    {
        if (product.Slug != "energia-solar") return null;
        var order = await Visible().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (await RegisteredSolarProjectAsync(order, ct) is not Guid project) return null;
        var row = await HandoverFor(order).AsNoTracking().Where(item => item.ProjectId == project)
            .Select(row => new { Snapshot = new SolarHandoverSnapshot(row.Id, "", row.Version, row.Day, row.Responsible, row.Recipient, row.Documented,
                row.Notes, row.ProofName, null), row.Number, row.Active, row.RegisteredEventId, row.Documents, row.TermSettingsJson }).SingleOrDefaultAsync(ct);
        return row is null ? new(project, null, false, false, true)
            : new(project, row.Snapshot with { Code = SolarEngineering.DeliveryCode(row.Number), Term = SolarEngineering.ParseHandoverTermSettings(row.TermSettingsJson) },
                row.Active && row.RegisteredEventId is null && row.Snapshot.Documented && SolarEngineering.ReadConnectionDocuments(row.Documents).Count > 0,
                row.RegisteredEventId.HasValue, row.Active);
    }

    private async Task<HandoverStamp?> BindSolarHandoverAsync(WorkOrder order, Dictionary<string, string?> supplied, CancellationToken ct)
    {
        if (await RegisteredSolarProjectAsync(order, ct) is not Guid project) return null;
        var row = await HandoverFor(order).AsNoTracking().SingleOrDefaultAsync(item => item.ProjectId == project && item.Active && item.RegisteredEventId == null, ct)
            ?? throw new InvalidData("Prepare a ficha de entrega técnica do projeto antes de encerrar a operação.");
        if (!row.Documented || SolarEngineering.ReadConnectionDocuments(row.Documents).Count == 0)
            throw new InvalidData("Confirme a documentação entregue na ficha de entrega técnica.");
        var snapshot = SolarEngineering.HandoverSnapshot(row);
        CheckHandoverValues(snapshot, supplied);
        supplied["data"] = snapshot.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        supplied["recebedor"] = snapshot.Recipient;
        return new(snapshot, row.Documents);
    }

    private static void CheckHandoverValues(SolarHandoverSnapshot snapshot, IReadOnlyDictionary<string, string?>? fields)
    {
        if (fields is null) return;
        if ((!string.IsNullOrWhiteSpace(fields.GetValueOrDefault("data")) && fields["data"] != snapshot.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            || (!string.IsNullOrWhiteSpace(fields.GetValueOrDefault("recebedor")) && fields["recebedor"] != snapshot.Recipient))
            throw new InvalidData("A data e o recebedor são definidos na ficha de entrega técnica.");
    }

    private static void CheckHandoverReplay(Dictionary<string, string> saved, IReadOnlyDictionary<string, string?>? supplied)
    {
        if (saved.TryGetValue(HandoverRecord, out var raw))
            CheckHandoverValues(JsonSerializer.Deserialize<SolarHandoverSnapshot>(raw)!, supplied);
    }

    private async Task RegisterSolarHandoverAsync(WorkOrder order, WorkEvent entry, Dictionary<string, string> values, CancellationToken ct)
    {
        if (!values.TryGetValue(HandoverRecord, out var raw)) return;
        var saved = JsonSerializer.Deserialize<SolarHandoverSnapshot>(raw)!;
        var row = await HandoverFor(order).SingleOrDefaultAsync(item => item.Id == saved.Id && item.Active && item.RegisteredEventId == null, ct);
        if (row is null || row.Version != saved.Version)
            throw new ConcurrentEdit("A ficha de entrega mudou. Confira os dados antes de aprovar.");
        row.RegisteredEventId = entry.Id;
        row.Version++;
        security.Log(row.Id, "solar.entrega_registrar");
    }

    public static SolarHandoverSnapshot? SolarHandoverAt(WorkEvent entry) =>
        Parse(entry.Values).TryGetValue(HandoverRecord, out var raw) ? JsonSerializer.Deserialize<SolarHandoverSnapshot>(raw) : null;
}
