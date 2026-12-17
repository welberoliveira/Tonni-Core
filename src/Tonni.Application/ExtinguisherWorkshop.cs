using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopItem(string Serial, string Description, Guid AssetId)
{
    public string? ApprovedService { get; init; }
    public WorkshopInspection? Inspection { get; init; }
    public WorkshopServiceSummary? Service { get; init; }
    public WorkshopSealTrace? Seal { get; init; }
}
public sealed record WorkshopReceipt(string Number, string Origin, string Site, string Receiver, DateOnly ReceivedOn,
    string? Notes, string BatchNumber, DateOnly? BatchedOn, string? BatchKeeper, DateOnly? ReleasedOn, IReadOnlyList<WorkshopItem> Items);

public sealed partial class WorkService
{
    private const string ReceiptPrefix = "RE";
    public const string WorkshopBatchPrefix = "LT";

    public async Task<WorkshopReceipt?> WorkshopAsync(Guid id, CancellationToken ct)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        var order = await Visible().AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var receipt = await WorkshopReceipts(order).AsNoTracking().SingleOrDefaultAsync(ct);
        if (receipt is null) return null;
        var items = await IncludeWorkshopInspectionsAsync(order, await WorkshopItemListAsync(order, ct), ct);
        items = await IncludeWorkshopServicesAsync(order, items, ct);
        items = await IncludeWorkshopSealsAsync(order, items, ct);
        return new(RecordCode.Format(order.SequenceNumber, ReceiptPrefix), receipt.Origin, receipt.Site, receipt.Receiver, receipt.ReceivedOn,
            receipt.Notes, RecordCode.Format(order.SequenceNumber, WorkshopBatchPrefix), receipt.BatchedOn, receipt.BatchKeeper, receipt.ReleasedOn, items);
    }

    public async Task<decimal?> ScheduledRechargePriceAsync(Guid orderId, CancellationToken ct)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        access.Require(Permission.Finance);
        if (!await Visible().AnyAsync(order => order.Id == orderId, ct)) throw new MissingRecord();
        return await (from occurrence in db.ExtinguisherRechargeOccurrences.AsNoTracking()
                      join agenda in db.ExtinguisherAppointments.AsNoTracking() on occurrence.AppointmentId equals agenda.Id
                      where occurrence.CompanyId == access.CompanyId && occurrence.BranchId == access.BranchId
                         && agenda.OrderId == orderId && agenda.Cancelled == null
                      select occurrence.Price).SingleOrDefaultAsync(ct);
    }

    private IQueryable<ExtinguisherReceipt> WorkshopReceipts(WorkOrder order) => db.ExtinguisherReceipts.Where(item =>
        item.CompanyId == order.CompanyId && item.BranchId == order.BranchId && item.OrderId == order.Id);

    private IQueryable<ExtinguisherReceiptItem> WorkshopItems(WorkOrder order) => db.ExtinguisherReceiptItems.Where(item =>
        item.CompanyId == order.CompanyId && item.BranchId == order.BranchId && item.OrderId == order.Id);

    private async Task PrepareWorkshopAsync(WorkOrder order, string stage, Dictionary<string, string?> values, CancellationToken ct)
    {
        if (stage == "recebimentos" && new[] { "equipamentos", "origem", "responsavel_entrada", "observacoes_entrada" }
            .Any(key => !string.IsNullOrWhiteSpace(values.GetValueOrDefault(key))))
        {
            var serials = ReceiptSerials(values.GetValueOrDefault("equipamentos"));
            values["equipamentos"] = string.Join('\n', serials);
            values["extintor"] = serials[0];
            CompanyService.Text(values.GetValueOrDefault("origem"), "Origem da entrada", 30);
            CompanyService.Text(values.GetValueOrDefault("responsavel_entrada"), "Responsável pelo recebimento", 150);
            var active = await db.Catalog.CountAsync(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
                && row.Active && serials.Contains(row.Code), ct);
            if (active != serials.Length) throw new InvalidData("Confira se todos os números de série estão ativos no cadastro desta filial.");
            if (await (from profile in db.ExtinguisherAssetProfiles
                       join asset in db.Catalog on profile.Id equals asset.Id
                       where profile.CompanyId == order.CompanyId && profile.BranchId == order.BranchId && profile.ClientUnitId != order.ClientUnitId
                         && serials.Contains(asset.Code) select profile.Id).AnyAsync(ct))
                throw new InvalidData("O recebimento contém um extintor vinculado a outro cliente desta filial.");
        }
        if (stage == "recebimentos")
        {
            var scheduled = await (from appointment in db.ExtinguisherAppointments
                                   join asset in db.Catalog on appointment.AssetId equals asset.Id
                                   where appointment.CompanyId == order.CompanyId && appointment.BranchId == order.BranchId
                                       && appointment.OrderId == order.Id && appointment.Cancelled == null
                                   select asset.Code).ToListAsync(ct);
            if (scheduled.Count > 0 && (!values.TryGetValue("equipamentos", out var equipment) || string.IsNullOrWhiteSpace(equipment)
                || scheduled.Except(ReceiptSerials(equipment), StringComparer.OrdinalIgnoreCase).Any()))
                throw new InvalidData("Inclua os extintores vinculados à recarga agendada no recebimento.");
        }
        if (stage == "lotes" && await WorkshopReceipts(order).AsNoTracking().SingleOrDefaultAsync(ct) is { } receipt)
        {
            var number = RecordCode.Format(order.SequenceNumber, WorkshopBatchPrefix);
            var count = (await WorkshopItems(order).CountAsync(ct)).ToString(CultureInfo.InvariantCulture);
            if (values.TryGetValue("lote", out var sentNumber) && !string.IsNullOrWhiteSpace(sentNumber) && sentNumber != number
                || values.TryGetValue("quantidade", out var sentCount) && !string.IsNullOrWhiteSpace(sentCount) && sentCount != count)
                throw new InvalidData("O número e a quantidade do lote são definidos pelo recebimento desta ordem.");
            values["lote"] = number;
            values["quantidade"] = count;
            if (string.IsNullOrWhiteSpace(values.GetValueOrDefault("entrada_lote")))
                values["entrada_lote"] = receipt.ReceivedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(values.GetValueOrDefault("responsavel_lote"))) values["responsavel_lote"] = receipt.Receiver;
        }
    }

    private async Task RequireWorkshopProgressAsync(WorkOrder order, Stage[] layout, Stage stage, int target,
        IReadOnlyDictionary<string, string> values, CancellationToken ct)
    {
        var batch = Array.FindIndex(layout, item => item.Key == "lotes");
        var inspection = Array.FindIndex(layout, item => item.Key == "inspecoes");
        var service = Array.FindIndex(layout, item => item.Key == "recargas");
        var seal = Array.FindIndex(layout, item => item.Key == "selos");
        var release = Array.FindIndex(layout, item => item.Key == "expedicao");
        if (target <= batch && target <= inspection && target <= release) return;
        var receipt = await WorkshopReceipts(order).AsNoTracking().SingleOrDefaultAsync(ct);
        if (receipt is null && !(stage.Key == "recebimentos" && values.ContainsKey("equipamentos"))) return;
        if (target > batch && stage.Key != "lotes" && receipt?.BatchedOn is null)
            throw new InvalidData("Registre o lote de oficina antes de avançar para as próximas etapas.");
        if (order.Step < inspection && target > inspection)
            throw new InvalidData("Registre a inspeção dos extintores do lote antes de avançar.");
        if (order.Step < service && target > service)
            throw new InvalidData("Registre o serviço dos extintores antes de avançar.");
        if (order.Step < seal && target > seal)
            throw new InvalidData("Registre os selos dos extintores antes de avançar.");
        if (target > release && stage.Key != "expedicao" && receipt?.ReleasedOn is null)
            throw new InvalidData("Registre a entrega para liberar os extintores sob guarda da oficina.");
    }

    private async Task ApplyWorkshopAsync(WorkOrder order, string stage, IReadOnlyDictionary<string, string> values, CancellationToken ct)
    {
        if (stage == "recebimentos" && values.TryGetValue("equipamentos", out var equipment))
        {
            if (!await DbScope.LockActiveBranchAsync(db, order.CompanyId, order.BranchId, ct)) throw new MissingRecord();
            var assets = new List<CatalogItem>();
            foreach (var serial in ReceiptSerials(equipment))
            {
                var asset = await DbScope.WorkshopAssetAsync(db, order.CompanyId, order.BranchId, serial, ct)
                    ?? throw new InvalidData("Extintor indisponível no cadastro da filial: " + serial + ".");
                if (await ExtinguisherAssets.ConflictsWithClientAsync(db, order.CompanyId, order.BranchId, asset.Id, order.ClientUnitId, ct))
                    throw new InvalidData("O extintor " + serial + " está vinculado a outro cliente.");
                if (await DbScope.WorkshopCustodyAsync(db, order.CompanyId, order.BranchId, asset.Id, ct))
                    throw new ConcurrentEdit("Já existe um recebimento em aberto para o extintor " + asset.Code + ".");
                assets.Add(asset);
            }
            db.ExtinguisherReceipts.Add(new ExtinguisherReceipt { CompanyId = order.CompanyId, BranchId = order.BranchId,
                OrderId = order.Id, Origin = values["origem"], Site = values["ponto"], Receiver = values["responsavel_entrada"],
                ReceivedOn = WorkshopDate(values["data"]), Notes = values.GetValueOrDefault("observacoes_entrada") });
            db.ExtinguisherReceiptItems.AddRange(assets.Select(asset => new ExtinguisherReceiptItem { CompanyId = order.CompanyId,
                BranchId = order.BranchId, OrderId = order.Id, AssetId = asset.Id, Serial = asset.Code, Description = asset.Name }));
            security.Log(order.Id, "oficina.receber_extintores");
            return;
        }
        if (stage == "recebimentos" && values.TryGetValue("extintor", out var code)
            && await (from profile in db.ExtinguisherAssetProfiles
                      join asset in db.Catalog on profile.Id equals asset.Id
                      where profile.CompanyId == order.CompanyId && profile.BranchId == order.BranchId && asset.Code == code
                      select profile.Id).AnyAsync(ct))
            throw new InvalidData("Registre o recebimento deste extintor pela lista de números de série, com origem e responsável.");
        if (stage is not ("lotes" or "expedicao")) return;
        var receipt = await WorkshopReceipts(order).SingleOrDefaultAsync(ct);
        if (receipt is null) return;
        if (stage == "lotes")
        {
            var entry = WorkshopDate(values["entrada_lote"]);
            if (entry < receipt.ReceivedOn) throw new InvalidData("A entrada no lote deve ocorrer na data do recebimento ou depois.");
            receipt.BatchedOn = entry;
            receipt.BatchKeeper = CompanyService.Text(values["responsavel_lote"], "Responsável na oficina", 150);
            security.Log(order.Id, "oficina.formar_lote");
            return;
        }
        if (!await DbScope.LockActiveBranchAsync(db, order.CompanyId, order.BranchId, ct)) throw new MissingRecord();
        var delivery = WorkshopDate(values["data"]);
        if (receipt.BatchedOn is null || delivery < receipt.BatchedOn.Value)
            throw new InvalidData("A entrega deve ocorrer na data de entrada no lote ou depois.");
        if (await db.WorkshopSeals.AnyAsync(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id && row.RegisteredOn > delivery, ct))
            throw new InvalidData("A entrega deve ocorrer na data do registro dos selos ou depois.");
        receipt.ReleasedOn = delivery;
        security.Log(order.Id, "oficina.liberar_extintores");
    }

    private static DateOnly WorkshopDate(string value) => DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string[] ReceiptSerials(string? input)
    {
        var text = CompanyService.Text(input, "Números de série recebidos", 3000);
        var serials = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (serials.Length is < 1 or > 50) throw new InvalidData("Informe de 1 a 50 números de série, um por linha.");
        if (serials.Any(serial => serial.Length > 150) || serials.Distinct(StringComparer.OrdinalIgnoreCase).Count() != serials.Length)
            throw new InvalidData("Use números de série distintos, com até 150 caracteres por linha.");
        return serials.Select(serial => serial.ToUpperInvariant()).ToArray();
    }
}
