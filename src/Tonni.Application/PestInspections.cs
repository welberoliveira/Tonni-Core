using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestInspectionInput(Guid? Point, Guid? Pest, Guid? Order, string? Observed, DateOnly? InspectedOn, string? Evidence,
    string? Action, int Version = 0, Guid? Operation = null);
public sealed record PestInspectionFilter(Guid? Client = null, Guid? Area = null, Guid? Point = null, Guid? Order = null, string? Search = null,
    string? Status = null, string? Evidence = null, DateOnly? From = null, DateOnly? To = null);
public sealed record PestInspectionTransition(int Version, string? Status, string? Note);
public sealed record PestInspectionPage(IReadOnlyList<PestInspection> Rows, bool HasNext);
public sealed record PestInspectionDetail(PestInspection Record, string? OrderCode, IReadOnlyList<PestHistory> History)
{
    public string Code => PestMonitoring.InspectionCode(Record.Number);
}

public sealed partial class PestMonitoring
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, SaoPaulo).DateTime);
    public const string InspectionPrefix = "MI";
    public const string Draft = "Rascunho";
    public const string Registered = "Registrada";
    public const string Reviewed = "Revisada";
    public const string Canceled = "Cancelada";
    public static IReadOnlyList<string> States { get; } = [Draft, Registered, Reviewed, Canceled];
    public static IReadOnlyList<string> EvidenceLevels { get; } = ["Sem evidência", "Baixo", "Moderado", "Alto"];
    public static string InspectionCode(ushort number) => RecordCode.Format(number, InspectionPrefix);

    private IQueryable<PestInspection> Visible => Inspections.Where(row => MayManage || (!row.OrderId.HasValue ? row.RecorderId == Actor
        : Local(db.Orders).Any(order => order.Id == row.OrderId && order.AssignedId == Actor)));

    public async Task<PestInspectionPage> ListAsync(PestInspectionFilter filter, int page, CancellationToken ct)
    {
        Require();
        if (filter.From > filter.To || filter.From is { Year: < 1000 } || filter.To is { Year: < 1000 }) throw new InvalidData("Informe um período de inspeção válido.");
        if (!string.IsNullOrEmpty(filter.Status) && !States.Contains(filter.Status)) throw new InvalidData("Selecione uma situação válida.");
        if (!string.IsNullOrEmpty(filter.Evidence) && !EvidenceLevels.Contains(filter.Evidence)) throw new InvalidData("Selecione um nível de evidência válido.");
        if (filter.Order is Guid order) await OrderAsync(order, ct);
        var rows = Visible.AsNoTracking();
        if (filter.Client.HasValue) rows = rows.Where(row => row.ClientUnitId == filter.Client);
        if (filter.Area.HasValue) rows = rows.Where(row => row.AreaId == filter.Area);
        if (filter.Point.HasValue) rows = rows.Where(row => row.PointId == filter.Point);
        if (filter.Order.HasValue) rows = rows.Where(row => row.OrderId == filter.Order);
        if (filter.From.HasValue) rows = rows.Where(row => row.InspectedOn >= filter.From);
        if (filter.To.HasValue) rows = rows.Where(row => row.InspectedOn <= filter.To);
        if (!string.IsNullOrEmpty(filter.Status)) rows = rows.Where(row => row.Status == filter.Status);
        if (!string.IsNullOrEmpty(filter.Evidence)) rows = rows.Where(row => row.Evidence == filter.Evidence);
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, InspectionPrefix);
            rows = number.HasValue ? rows.Where(row => row.Number == number) : rows.Where(row => row.Client.Contains(term)
                || row.Area.Contains(term) || row.Point.Contains(term) || row.Pest.Contains(term));
        }
        var result = await rows.OrderByDescending(row => row.InspectedOn).ThenByDescending(row => row.Number).Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        return new(result.Take(PageSize).ToArray(), result.Length > PageSize);
    }

    public async Task<WorkView> OrderAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await work.GetAsync(id, false, ct);
    }

    public async Task CheckInspectionAssetOriginAsync(Guid? order, Guid? client, bool saving, CancellationToken ct)
    {
        Require(true);
        if (saving) await LockAsync(ct);
        if (order is Guid id)
        {
            var source = (await OrderAsync(id, ct)).Order;
            if (source.Archived || source.ClientUnitId != client) throw new ConcurrentEdit("A ordem mudou. Retome a inspeção pela ordem atual.");
        }
        if (client is Guid party && !await Local(db.ClientUnits).AnyAsync(row => row.Id == party && row.Active, ct))
            throw new MissingRecord();
    }

    public async Task<PestInspectionDetail> InspectionAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await FindInspectionAsync(id, false, ct);
        var order = row.OrderId is Guid linked ? (await OrderAsync(linked, ct)).Order.Number : null;
        var history = await HistoryAsync(id, ["dedet.inspecao_cadastrar", "dedet.inspecao_editar", "dedet.inspecao_situacao"], ct);
        await SaveAuditAsync(id, "dedet.inspecao_consultar", ct);
        return new(row, order, history);
    }

    public async Task<Guid> SaveInspectionAsync(Guid? id, PestInspectionInput input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var operation = input.Operation is Guid token && token != Guid.Empty ? token : Guid.NewGuid();
        if (!id.HasValue && await Visible.AsNoTracking().Where(item => item.RecorderId == Actor && item.OperationId == operation)
            .Select(item => (Guid?)item.Id).SingleOrDefaultAsync(ct) is Guid previous) return previous;
        var row = id.HasValue ? await FindInspectionAsync(id.Value, true, ct) : new PestInspection
            { CompanyId = Company, BranchId = Branch, RecorderId = Actor, Recorder = Author(), Status = Draft, OperationId = operation };
        if (id.HasValue)
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (row.Status != Draft) throw new InvalidData("Altere somente as inspeções em rascunho.");
            if (input.Order != row.OrderId || input.Point != row.PointId) throw new InvalidData("O ponto e a ordem são definidos no cadastro da inspeção.");
        }
        if (input.Point is not Guid pointId) throw new InvalidData("Selecione um ponto de monitoramento.");
        var point = await FindAssetAsync(pointId, false, ct);
        if (!point.Active || point.Category != Point || point.AreaId is not Guid areaId) throw new InvalidData("Selecione um ponto ativo ligado a uma área.");
        var area = await FindAssetAsync(areaId, false, ct);
        if (!area.Active || !await DbScope.ActiveClientAsync(db, Company, Branch, point.ClientUnitId, ct))
            throw new InvalidData("Selecione um ponto em uma área e um cliente ativos.");
        if (point.AddressId.HasValue && !await Local(db.ClientAddresses).AnyAsync(item => item.Id == point.AddressId && item.Active, ct))
            throw new InvalidData("O endereço do ponto precisa estar ativo.");
        if (input.Order is Guid orderId)
        {
            var order = await OrderAsync(orderId, ct);
            if (order.Order.Archived || order.Order.ClientUnitId != point.ClientUnitId)
                throw new InvalidData("Escolha um ponto do cliente da ordem ativa.");
        }
        if (input.Pest.HasValue && !string.IsNullOrWhiteSpace(input.Observed)) throw new InvalidData("Selecione a praga cadastrada ou preencha a observação livre.");
        if (input.Pest is Guid pestId)
        {
            var pest = await FindAssetAsync(pestId, false, ct);
            if (!pest.Active || pest.Category != Target || pest.ClientUnitId != point.ClientUnitId
                || pest.AreaId.HasValue && pest.AreaId != point.AreaId || pest.AddressId.HasValue && pest.AddressId != point.AddressId)
                throw new InvalidData("Selecione uma praga-alvo ativa do mesmo cliente e local de monitoramento.");
            row.Pest = $"{pest.Reference} · {pest.Name}";
        }
        else row.Pest = CompanyService.Text(input.Observed, "Praga observada", 200, false);
        if (input.InspectedOn is not { Year: >= 1000 } day || day > Today) throw new InvalidData("Informe a data da inspeção realizada até hoje.");
        if (input.Evidence is not { } evidence || !EvidenceLevels.Contains(evidence)) throw new InvalidData("Selecione o nível de evidência observado.");
        row.ClientUnitId = point.ClientUnitId;
        row.Client = await (from unit in Local(db.ClientUnits).AsNoTracking() join client in db.Clients on unit.ClientId equals client.Id
            where unit.Id == point.ClientUnitId select client.Name).SingleAsync(ct);
        var places = new PestPlaces(db, access);
        var place = await places.ResolveAsync(point.ClientUnitId, point.AddressId ?? Guid.Empty, row.PlaceId, ct);
        row.Site = place?.Name ?? "Local do cliente";
        row.AreaId = area.Id;
        row.Area = $"{area.Reference} · {area.Name}";
        row.PointId = point.Id;
        row.Point = $"{point.Reference} · {point.Name}";
        row.OrderId = input.Order;
        row.PestId = input.Pest;
        row.Evidence = evidence;
        row.InspectedOn = day;
        row.Action = CompanyService.Text(input.Action, "Providência registrada", 4000, false);
        places.Apply(row, place);
        if (id.HasValue) row.Version++;
        else
        {
            row.Number = await NextAsync(Inspections.Select(item => (int?)item.Number), ct);
            db.PestInspections.Add(row);
        }
        await SaveAuditAsync(row.Id, id.HasValue ? "dedet.inspecao_editar" : "dedet.inspecao_cadastrar", ct);
        return row.Id;
    }

    public async Task ChangeAsync(Guid id, PestInspectionTransition input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindInspectionAsync(id, true, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (input.Status == Registered && row.Status == Draft) row.RegisteredAt = DateTimeOffset.UtcNow;
        else if (input.Status == Reviewed && row.Status == Registered)
        {
            access.RequireAdmin();
            row.Review = CompanyService.Text(input.Note, "Revisão da providência", 4000);
            row.Reviewer = Author();
            row.ReviewedAt = DateTimeOffset.UtcNow;
        }
        else if (input.Status == Canceled && row.Status is Draft or Registered or Reviewed)
        {
            if (row.Status != Draft) access.RequireAdmin();
            row.CancellationReason = CompanyService.Text(input.Note, "Motivo do cancelamento", 400);
        }
        else throw new InvalidData("Selecione uma mudança de situação disponível.");
        row.Status = input.Status;
        row.Version++;
        await SaveAuditAsync(id, "dedet.inspecao_situacao", ct, row.Status);
    }

    public async Task<StageFile> ReportAsync(Guid id, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var detail = await InspectionAsync(id, ct);
        var row = detail.Record;
        var lines = new List<string> { $"{detail.Code} · {row.Status}", $"Cliente: {row.Client}", $"Local: {row.Site}", $"Área: {row.Area}",
            $"Ponto: {row.Point}", $"Inspeção: {row.InspectedOn:dd/MM/yyyy}", $"Responsável pelo registro: {row.Recorder}",
            $"Praga observada: {row.Pest}", $"Nível de evidência: {row.Evidence}", "Providência registrada", row.Action };
        if (detail.OrderCode is not null) lines.Add($"Ordem vinculada: {detail.OrderCode}");
        if (row.ReviewedAt.HasValue) lines.AddRange([$"Revisão registrada por {row.Reviewer}", row.Review]);
        if (row.CancellationReason.Length > 0) lines.AddRange(["Cancelamento", row.CancellationReason]);
        await SaveAuditAsync(id, "dedet.inspecao_exportar", ct);
        return new($"{detail.Code}.pdf", PdfReport.Create("Inspeção de manejo de pragas", lines));
    }

    private string Author() => access.User.Name[..Math.Min(150, access.User.Name.Length)];

    private async Task<PestInspection> FindInspectionAsync(Guid id, bool tracking, CancellationToken ct)
    {
        var rows = tracking ? Visible : Visible.AsNoTracking();
        return await rows.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }
}
