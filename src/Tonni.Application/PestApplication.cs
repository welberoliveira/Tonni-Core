using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestApplicationPreview(string Code, string Product, string Batch, string Depot, string Point, string Area,
    string Unit, decimal Quantity, decimal Balance, string? Problem);

public sealed partial class PestInventory
{
    public const string ApplicationStage = "aplicacoes";
    public const string ApplicationDay = "data_aplicacao";
    public const string PointCode = "ponto_manejo";

    internal static Stage DescribeApplication(Stage stage, WorkOrder order)
    {
        if (!order.UsesPestStock || stage.Key != ApplicationStage) return stage;
        return stage with
        {
            Fields =
            [
                ..stage.Fields.Select(field => field.Key switch
                {
                    "produto" or "unidade" => field with { Required = false, Calculated = true },
                    "lote" => field with { Label = "Protocolo do lote no estoque" },
                    _ => field
                }),
                new(PointCode, "Protocolo do ponto de monitoramento"),
                new(ApplicationDay, "Data da aplicação", "date"),
                new("metodo_registrado", "Método registrado", Required: false),
                new("observacoes_aplicacao", "Observações de execução", "textarea", false),
                new("evidencia_aplicacao", "Evidência da aplicação", "file", false),
                new("lote_fornecedor", "Lote do fornecedor", Required: false, Calculated: true),
                new("deposito_aplicacao", "Depósito", Required: false, Calculated: true),
                new("area_aplicacao", "Área e ponto", Required: false, Calculated: true),
                new("tecnico_aplicacao", "Técnico responsável", Required: false, Calculated: true)
            ]
        };
    }

    public async Task<PestApplicationPreview> PreviewApplicationAsync(Guid orderId, string? lot, string? point, string? quantity,
        string? day, CancellationToken ct)
    {
        Require();
        var view = await work.GetAsync(orderId, false, ct);
        if (!view.Order.UsesPestStock || view.Next?.Key != ApplicationStage || !view.CanAdvance)
            throw new InvalidData("Abra a etapa de aplicação disponível para conferir o lote.");
        var source = await ReadApplicationAsync(db, view.Order, lot, point, quantity, day, tracking: false, ct);
        return new(RecordCode.Format(source.Lot.Number, Prefix), source.Product, source.Lot.Batch, source.Lot.Depot,
            source.Point.Name, source.Area, source.Lot.Unit, source.Quantity, source.Lot.Balance, source.Problem);
    }

    internal static async Task PrepareApplicationAsync(TonniDb db, WorkOrder order, Guid actor, Dictionary<string, string> values,
        CancellationToken ct)
    {
        var source = await ReadApplicationAsync(db, order, values.GetValueOrDefault("lote"), values.GetValueOrDefault(PointCode),
            values.GetValueOrDefault("quantidade"), values.GetValueOrDefault(ApplicationDay), tracking: false, ct);
        if (source.Problem is not null) throw new InvalidData(source.Problem);
        values["lote"] = RecordCode.Format(source.Lot.Number, Prefix);
        values[PointCode] = RecordCode.Format(source.Point.Number, PestMonitoring.AssetPrefix);
        foreach (var (key, value) in Snapshot(source)) values[key] = value;
        values["tecnico_aplicacao"] = await db.Accounts.Where(row => row.Id == actor).Select(row => row.Name).SingleAsync(ct);
    }

    internal static void CheckReplayedApplication(IReadOnlyDictionary<string, string> previous, IReadOnlyDictionary<string, string?>? submitted)
    {
        bool SameCode(string key, string prefix) => RecordCode.Parse((submitted?.GetValueOrDefault(key) ?? "").Trim(), prefix)
            == RecordCode.Parse(previous[key], prefix);
        var quantity = submitted?.GetValueOrDefault("quantidade");
        if (!SameCode("lote", Prefix) || !SameCode(PointCode, PestMonitoring.AssetPrefix)
            || submitted?.GetValueOrDefault(ApplicationDay)?.Trim() != previous[ApplicationDay]
            || !decimal.TryParse(quantity?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            || amount != decimal.Parse(previous["quantidade"], CultureInfo.InvariantCulture))
            throw new ConcurrentEdit("O identificador já foi usado em outro registro de aplicação.");
    }

    internal static async Task ConsumeAsync(TonniDb db, WorkOrder order, WorkEvent entry, IReadOnlyDictionary<string, string> values,
        CancellationToken ct)
    {
        var source = await ReadApplicationAsync(db, order, values.GetValueOrDefault("lote"), values.GetValueOrDefault(PointCode),
            values.GetValueOrDefault("quantidade"), values.GetValueOrDefault(ApplicationDay), tracking: true, ct);
        if (source.Problem is not null) throw new InvalidData(source.Problem);
        if (Snapshot(source).Any(pair => values.GetValueOrDefault(pair.Key) != pair.Value))
            throw new ConcurrentEdit("Dados do lote ou do ponto foram atualizados. Solicite uma nova revisão da etapa.");
        source.Lot.Balance -= source.Quantity;
        source.Lot.Version++;
        var movement = Movement(source.Lot, Guid.NewGuid(), entry.ActorId, Application, source.Product, -source.Quantity, "Aplicação registrada na ordem");
        movement.OrderId = order.Id;
        movement.EventId = entry.Id;
        movement.ClientUnitId = order.ClientUnitId;
        movement.PointId = source.Point.Id;
        db.PestStockMovements.Add(movement);
    }

    private sealed record ApplicationSources(PestStockLot Lot, PestAsset Point, string Product, string Area, decimal Quantity, string? Problem);

    private static (string Key, string Value)[] Snapshot(ApplicationSources source) =>
    [
        ("produto", source.Product), ("unidade", source.Lot.Unit), ("lote_fornecedor", source.Lot.Batch),
        ("deposito_aplicacao", source.Lot.Depot), ("area_aplicacao", $"{source.Area} · {source.Point.Name}")
    ];

    private static async Task<ApplicationSources> ReadApplicationAsync(TonniDb db, WorkOrder order, string? lotCode,
        string? pointCode, string? amount, string? day, bool tracking, CancellationToken ct)
    {
        if (RecordCode.Parse(lotCode ?? "", Prefix) is not ushort number) throw new InvalidData("Informe o protocolo do lote no estoque.");
        if (RecordCode.Parse(pointCode ?? "", PestMonitoring.AssetPrefix) is not ushort pointNumber)
            throw new InvalidData("Informe o protocolo do ponto de monitoramento do cliente da ordem.");
        if (!DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var appliedOn)
            || appliedOn.Year < 1000 || appliedOn > PestMonitoring.Today)
            throw new InvalidData("Informe a data da aplicação realizada até hoje.");
        if (!decimal.TryParse(amount?.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var quantity))
            throw new InvalidData("Informe a quantidade registrada na aplicação.");

        var lots = Scope(db.PestStockLots, order.CompanyId, order.BranchId);
        if (!tracking) lots = lots.AsNoTracking();
        var stock = await (from lot in lots
                           join item in Scope(db.Catalog, order.CompanyId, order.BranchId) on lot.ProductId equals item.Id
                           where lot.Number == number && lot.Active && item.Active
                           select new LotSelection { Lot = lot, Product = item.Name }).SingleOrDefaultAsync(ct)
            ?? throw new InvalidData("Informe um lote ativo no estoque desta filial.");
        var points = Scope(db.PestAssets, order.CompanyId, order.BranchId).AsNoTracking();
        var target = await (from point in points
                            join area in points on point.AreaId equals (Guid?)area.Id
                            where point.Number == pointNumber && point.ClientUnitId == order.ClientUnitId && point.Active && area.Active
                                && point.Category == PestMonitoring.Point && area.Category == PestMonitoring.Area
                            select new { Point = point, Area = area.Name }).SingleOrDefaultAsync(ct)
            ?? throw new InvalidData("Selecione um ponto ativo com área no cliente da ordem.");
        ValidateQuantity(quantity, stock.Lot.Unit, allowZero: false);
        var problem = stock.Lot.ExpiresOn < appliedOn ? "O lote estava vencido na data registrada." :
            quantity > stock.Lot.Balance ? "A quantidade registrada excede o saldo disponível." : null;
        return new(stock.Lot, target.Point, stock.Product, target.Area, quantity, problem);
    }
}
