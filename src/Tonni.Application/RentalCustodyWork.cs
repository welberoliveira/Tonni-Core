using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalCustodyUnit(Guid Id, string Code, bool Active, Guid? ReturnEvent, DateOnly? ReturnedOn, DateOnly ExpectedOn,
    Guid? InspectionEvent, string? Condition, string? Destination, bool CleaningRequired = false)
{
    public int Late => ReturnedOn is { } day ? Math.Max(0, day.DayNumber - ExpectedOn.DayNumber) : 0;
    public int Early => ReturnedOn is { } day ? Math.Max(0, ExpectedOn.DayNumber - day.DayNumber) : 0;
}

public sealed record RentalReturnLot(Guid Id, DateOnly Day, int Quantity, int Unidentified);
public sealed record RentalCustodyView(IReadOnlyList<RentalCustodyUnit> Units, IReadOnlyList<RentalReturnLot> Returns, bool CanInspect)
{
    public int Remaining => Units.Count - Returns.Sum(row => row.Quantity);
    public int Damaged => Units.Count(row => row.Condition == WorkService.DamagedUnit);
    public int LateUnits => Units.Count(row => row.Late > 0);
    public int EarlyUnits => Units.Count(row => row.Early > 0);
    public IEnumerable<RentalCustodyUnit> ReturnOptions => Units.Where(row => row.Active && !row.ReturnEvent.HasValue);
    public IEnumerable<RentalCustodyUnit> InspectionOptions => Units.Where(row => row.Active && (row.ReturnEvent.HasValue || Returns.Any(lot => lot.Unidentified > 0)));
}

public sealed record RentalIntakePreview(string Type, DateOnly Day, IReadOnlyList<RentalCustodyUnit> Units, int Remaining, int Late, int Early,
    RentalLocationChoice? Location = null);
public sealed record RentalInspectionPreview(RentalCustodyUnit Unit, Guid ReturnEvent, string Condition, string Destination, string Notes, bool CleaningRequired);

public sealed partial class WorkService
{
    public const string RentalReturnStage = "devolucoes";
    public const string RentalInspectionStage = "vistorias";
    public const string DamagedUnit = "Avariada";
    public const string AvailableStock = "Acervo disponível";
    public const string MaintenanceStock = "Manutenção";
    public const string RentalReturnOrigin = "__devolucao_origem";

    private bool EarlyRentalInspection(Stage[] layout, int step, string requested) =>
        product.Slug == "locacao" && requested == RentalInspectionStage && layout[step].Key == RentalReturnStage
        && layout.Any(item => item.Key == RentalInspectionStage);

    private Stage RequestedStage(Stage[] layout, int step, string requested)
    {
        if (layout[step].Key == requested) return layout[step];
        if (EarlyRentalInspection(layout, step, requested)) return layout.Single(item => item.Key == requested);
        throw new ConcurrentEdit();
    }

    private IQueryable<Reservation> RentalPhysicalUnits(WorkOrder order) => db.Reservations.Where(row => row.CompanyId == order.CompanyId
        && row.BranchId == order.BranchId && row.OrderId == order.Id);
    private IQueryable<RentalReturnedUnit> ReturnedUnits(WorkOrder order) => db.RentalReturnedUnits.Where(row => row.CompanyId == order.CompanyId
        && row.BranchId == order.BranchId && row.OrderId == order.Id);

    private static DateOnly ReturnDate(IReadOnlyDictionary<string, string> values) =>
        DateOnly.ParseExact(values["data"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static int ReturnQuantity(IReadOnlyDictionary<string, string> values) =>
        int.Parse(values["quantidade"], CultureInfo.InvariantCulture);

    private async Task<RentalCustodyView> RentalCustodyAsync(WorkOrder order, IReadOnlyList<WorkEvent> history, bool inspect, CancellationToken ct)
    {
        var units = await (from row in RentalPhysicalUnits(order).AsNoTracking()
                           join returned in ReturnedUnits(order).AsNoTracking() on row.Id equals returned.Id into results
                           from found in results.DefaultIfEmpty()
                           orderby row.Asset
                           select new RentalCustodyUnit(row.Id, row.Asset, row.Active, found == null ? (Guid?)null : found.ReturnEventId,
                               found == null ? (DateOnly?)null : found.ReturnedOn, found == null ? row.Ends : found.ExpectedOn,
                               found == null ? (Guid?)null : found.InspectionEventId, found == null ? null : found.Condition,
                               found == null ? null : found.Destination, found != null && found.CleaningRequired)).ToArrayAsync(ct);
        var lots = history.Where(row => row.Stage == RentalReturnStage && !row.Held).Select(row =>
        {
            var fields = Parse(row.Values);
            var count = ReturnQuantity(fields);
            return new RentalReturnLot(row.Id, ReturnDate(fields), count, Math.Max(0, count - units.Count(unit => unit.ReturnEvent == row.Id)));
        }).ToArray();
        return new(units, lots, inspect && units.Any(unit => unit.Active && (unit.ReturnEvent.HasValue || lots.Any(lot => lot.Unidentified > 0))));
    }

    private async Task BindRentalIntakeAsync(WorkOrder order, Dictionary<string, string?> fields, CancellationToken ct)
    {
        var chosen = RentalQuotes.AssetCodes(fields.GetValueOrDefault("equipamentos_devolvidos"));
        if (chosen.Length != 0)
        {
            var expected = chosen.Length.ToString(CultureInfo.InvariantCulture);
            if (fields.GetValueOrDefault("quantidade") is { Length: > 0 } provided && provided != expected)
                throw new InvalidData("A quantidade deve corresponder aos equipamentos selecionados.");
            fields["equipamentos_devolvidos"] = string.Join(", ", chosen);
            fields["quantidade"] = expected;
        }
        fields.Remove("tipo_devolucao");
        if (DateOnly.TryParseExact(fields.GetValueOrDefault("data"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            && int.TryParse(fields.GetValueOrDefault("quantidade"), NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            var history = await Events(order.Id).AsNoTracking().Where(row => !row.Held && (row.Stage == RentalReturnStage || row.Stage == RentalDeliveries.StageKey))
                .OrderBy(row => row.ResultVersion).ToListAsync(ct);
            var custody = await RentalCustodyAsync(order, history, false, ct);
            var data = fields.Where(pair => pair.Value is not null).ToDictionary(pair => pair.Key, pair => pair.Value!);
            fields["tipo_devolucao"] = Intake(custody, data, history, requireCodes: false).Type;
        }
    }

    private static RentalIntakePreview Intake(RentalCustodyView custody, IReadOnlyDictionary<string, string> values,
        IReadOnlyList<WorkEvent> prior, bool requireCodes)
    {
        var day = ReturnDate(values);
        var handedOff = prior.LastOrDefault(row => row.Stage == RentalDeliveries.StageKey);
        if (day.Year is < 2000 or > 2100 || handedOff is not null && day < ReturnDate(Parse(handedOff.Values)))
            throw new InvalidData("Informe uma data de devolução igual ou posterior à saída.");
        var count = ReturnQuantity(values);
        if (count <= 0 || count > custody.Remaining) throw new InvalidData("A quantidade devolvida deve estar no saldo da reserva.");
        var codes = RentalQuotes.AssetCodes(values.GetValueOrDefault("equipamentos_devolvidos"));
        var choices = custody.ReturnOptions.ToArray();
        // Um registro antigo por quantidade só identifica unidades quando engloba todo o saldo físico sem devoluções pendentes de identificação.
        var selected = codes.Length == 0 && choices.Length == count ? choices : choices.Where(row => codes.Contains(row.Code)).ToArray();
        if (codes.Length > 0 && selected.Length != count || requireCodes && selected.Length != count)
            throw new InvalidData("Selecione os equipamentos devolvidos para conferir a disponibilidade por unidade.");
        var remaining = custody.Remaining - count;
        var due = custody.Units.Select(item => item.ExpectedOn).DefaultIfEmpty(day).Max();
        return new(remaining > 0 ? "Parcial" : day < due ? "Antecipada" : "Total", day, selected, remaining,
            Math.Max(0, day.DayNumber - due.DayNumber), Math.Max(0, due.DayNumber - day.DayNumber));
    }

    private async Task<bool> ApplyRentalIntakeAsync(WorkOrder order, IReadOnlyList<WorkEvent> prior, Guid eventId,
        Dictionary<string, string> values, CancellationToken ct)
    {
        var custody = await RentalCustodyAsync(order, prior, false, ct);
        var preview = Intake(custody, values, prior, requireCodes: false);
        values["tipo_devolucao"] = preview.Type;
        if (preview.Units.Count != 0) values["equipamentos_devolvidos"] = string.Join(", ", preview.Units.Select(row => row.Code));
        foreach (var item in preview.Units)
            db.RentalReturnedUnits.Add(new() { Id = item.Id, CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id,
                ReturnEventId = eventId, ReturnedOn = preview.Day, ExpectedOn = item.ExpectedOn });
        if (preview.Remaining == 0 && await RentalBookings.ResolveOrder(db, order).AsNoTracking().Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid booking)
            await RentalCalendar.EnqueueAsync(db, order.CompanyId, order.BranchId, booking, RentalCalendar.Return, ct);
        return preview.Remaining == 0;
    }

    private static RentalInspectionPreview Inspection(RentalCustodyView custody, IReadOnlyDictionary<string, string> values)
    {
        var code = CompanyService.Text(values.GetValueOrDefault("equipamento"), "Equipamento", 300);
        var unit = custody.InspectionOptions.SingleOrDefault(row => string.Equals(row.Code, code, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidData("Selecione um equipamento devolvido que ainda aguarde vistoria.");
        Guid? selected = null;
        if (values.GetValueOrDefault(RentalReturnOrigin) is { Length: > 0 } origin)
            selected = Guid.TryParse(origin, out var parsed) ? parsed : throw new InvalidData("Selecione uma devolução válida.");
        if (selected.HasValue && unit.ReturnEvent.HasValue && selected != unit.ReturnEvent)
            throw new InvalidData("Use a devolução vinculada a este equipamento.");
        var candidates = custody.Returns.Where(row => row.Unidentified > 0).ToArray();
        var source = unit.ReturnEvent ?? selected ?? (candidates.Length == 1 ? candidates[0].Id : (Guid?)null);
        var lot = custody.Returns.SingleOrDefault(row => row.Id == source && (unit.ReturnEvent.HasValue || row.Unidentified > 0))
            ?? throw new InvalidData("Identifique em qual devolução esse equipamento foi recebido.");
        var condition = values.GetValueOrDefault("estado") ?? "";
        var destination = values.GetValueOrDefault("destino") ?? "";
        if (condition is not ("Adequada" or DamagedUnit) || destination is not (AvailableStock or MaintenanceStock))
            throw new InvalidData("Informe a condição e o destino do equipamento.");
        if (condition == DamagedUnit && destination != MaintenanceStock)
            throw new InvalidData("Encaminhe equipamentos avariados à manutenção.");
        var cleaning = values.GetValueOrDefault(RentalIndemnities.CleaningRequired) == "true";
        var notes = CompanyService.Text(values.GetValueOrDefault("observacoes"), "Observações", 2000, condition == DamagedUnit || cleaning);
        return new(unit with { ReturnedOn = lot.Day }, lot.Id, condition, destination, notes, cleaning);
    }

    private static void CaptureInspection(RentalInspectionPreview preview, Dictionary<string, string> values)
    {
        var source = preview.Unit;
        values["equipamento"] = source.Code;
        values[RentalReturnOrigin] = preview.ReturnEvent.ToString("D");
        values["devolucao"] = source.ReturnedOn?.ToString("dd/MM/yyyy") ?? "";
        values["dias_atraso"] = source.Late.ToString(CultureInfo.InvariantCulture);
        values["dias_antecipacao"] = source.Early.ToString(CultureInfo.InvariantCulture);
    }

    private async Task PrepareRentalInspectionAsync(WorkOrder order, Dictionary<string, string> values, CancellationToken ct)
    {
        if (!values.ContainsKey("equipamento"))
        {
            if (values.GetValueOrDefault(RentalIndemnities.CleaningRequired) == "true")
                throw new InvalidData("Identifique a unidade para registrar a necessidade de limpeza.");
            return;
        }
        var history = await Events(order.Id).AsNoTracking().Where(row => row.Stage == RentalReturnStage && !row.Held).ToListAsync(ct);
        var custody = await RentalCustodyAsync(order, history, false, ct);
        CaptureInspection(Inspection(custody, values), values);
    }

    public async Task<RentalIntakePreview> PreviewRentalIntakeAsync(Guid id, int version, Dictionary<string, string?> fields, CancellationToken ct)
    {
        var (current, stage) = await RentalPreviewOrderAsync(id, version, RentalReturnStage, ct);
        var input = new Dictionary<string, string?>(fields);
        await BindRentalIntakeAsync(current.Order, input, ct);
        var location = await ReadRentalLocationAsync(current.Order, input, returns: true, mayUseLocation: true, ct);
        return Intake(current.RentalCustody!, ValidateFields(WithoutUploads(stage), input), current.History, requireCodes: true) with { Location = location };
    }

    public async Task<RentalInspectionPreview> PreviewRentalInspectionAsync(Guid id, int version, Dictionary<string, string?> fields, CancellationToken ct)
    {
        var (current, stage) = await RentalPreviewOrderAsync(id, version, RentalInspectionStage, ct);
        var uploads = stage.Fields.Where(item => item.Kind == "file").Select(item => item.Key).ToHashSet();
        var input = fields.Where(pair => !uploads.Contains(pair.Key)).ToDictionary();
        return Inspection(current.RentalCustody!, ValidateFields(WithoutUploads(stage), input));
    }

    private static Stage WithoutUploads(Stage stage) => stage with { Fields = stage.Fields.Where(item => item.Kind != "file").ToArray() };

    private async Task<(WorkView Current, Stage Stage)> RentalPreviewOrderAsync(Guid id, int version, string key, CancellationToken ct)
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        var current = await GetAsync(id, false, ct);
        if (current.Order.Version != version) throw new ConcurrentEdit();
        if (current.RentalCustody is null || !(key == RentalReturnStage ? current.CanAdvance && current.Next?.Key == key : current.RentalCustody.CanInspect)
            || current.StageDefinitions?.GetValueOrDefault(key) is not { } stage)
            throw new AccessDenied();
        return (current, stage);
    }

    private async Task<bool> ApplyRentalInspectionAsync(WorkOrder order, IReadOnlyList<WorkEvent> prior, Guid eventId, Guid actor,
        Dictionary<string, string> values, bool early, CancellationToken ct)
    {
        var custody = await RentalCustodyAsync(order, prior, false, ct);
        if (!values.ContainsKey("equipamento"))
        {
            if (early || custody.Remaining != 0 || values.GetValueOrDefault("liberado") is not ("true" or "on"))
                throw new InvalidData("Identifique o equipamento devolvido ou confirme a destinação no registro agrupado.");
            _ = CompanyService.Text(values.GetValueOrDefault("condicao"), "Condição na devolução", 300);
            var active = await RentalPhysicalUnits(order).Where(row => row.Active).ToListAsync(ct);
            foreach (var id in await RentalMaintenanceService.FromInspectionAsync(db, order, active, eventId, actor, values, ct))
                security.Log(id, "locacao.manutencao_vistoria");
            var routed = RentalQuotes.AssetCodes(values.GetValueOrDefault("manutencao"));
            foreach (var returned in await ReturnedUnits(order).Where(row => row.InspectionEventId == null).ToListAsync(ct))
            {
                var unit = custody.Units.Single(item => item.Id == returned.Id);
                returned.InspectionEventId = eventId;
                returned.Destination = routed.Contains(unit.Code) ? MaintenanceStock : AvailableStock;
                returned.Notes = values.GetValueOrDefault("condicao", "");
            }
            foreach (var unit in active) unit.Active = false;
            return true;
        }
        var preview = Inspection(custody, values);
        var source = preview.Unit;
        var reservation = await RentalPhysicalUnits(order).SingleAsync(row => row.Id == source.Id, ct);
        var returnedUnit = await ReturnedUnits(order).SingleOrDefaultAsync(row => row.Id == source.Id, ct);
        if (returnedUnit is null)
        {
            returnedUnit = new() { Id = source.Id, CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id,
                ReturnEventId = preview.ReturnEvent, ReturnedOn = source.ReturnedOn!.Value, ExpectedOn = source.ExpectedOn };
            db.RentalReturnedUnits.Add(returnedUnit);
        }
        if (preview.Destination == MaintenanceStock)
        {
            var maintenance = new Dictionary<string, string> { ["manutencao"] = source.Code, ["condicao"] = preview.Notes };
            foreach (var id in await RentalMaintenanceService.FromInspectionAsync(db, order, [reservation], eventId, actor, maintenance, ct))
                security.Log(id, "locacao.manutencao_vistoria");
        }
        returnedUnit.InspectionEventId = eventId;
        returnedUnit.Condition = preview.Condition;
        returnedUnit.CleaningRequired = preview.CleaningRequired;
        returnedUnit.Destination = preview.Destination;
        returnedUnit.Notes = preview.Notes;
        reservation.Active = false;
        CaptureInspection(preview, values);
        return !early && custody.Units.Count(row => row.Active) == 1;
    }

    public static bool RentalInspectionRoutedToMaintenance(WorkEvent inspection)
    {
        if (inspection.Held || inspection.Stage != RentalInspectionStage) return false;
        var values = Parse(inspection.Values);
        return values.GetValueOrDefault("destino") == MaintenanceStock || !string.IsNullOrWhiteSpace(values.GetValueOrDefault("manutencao"));
    }

    private static decimal ApplyRentalAdjustment(decimal amount, IReadOnlyDictionary<string, string> values)
    {
        if (!values.TryGetValue("ajuste_devolucao", out var entered)) return amount;
        var adjustment = decimal.Parse(entered, CultureInfo.InvariantCulture);
        if (adjustment == 0) return amount;
        if (decimal.Round(adjustment, 2) != adjustment || amount + adjustment < 0 || amount + adjustment > RentalPricing.Maximum)
            throw new InvalidData("Informe um ajuste em centavos que mantenha o total entre zero e o limite aceito.");
        if (string.IsNullOrWhiteSpace(values.GetValueOrDefault("motivo_ajuste")))
            throw new InvalidData("Informe o motivo do ajuste de devolução.");
        _ = CompanyService.Text(values["motivo_ajuste"], "Motivo do ajuste", 1000);
        return amount + adjustment;
    }
}
