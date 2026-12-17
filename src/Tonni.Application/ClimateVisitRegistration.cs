using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RecordedVisitInput(Guid Operation, Guid Client, Guid Equipment, DateOnly Day, TimeOnly? Time, string Kind,
    Guid? Technician, string? ExternalPerformer, string Service, string? CleaningProduct, string? Parts, string? Note,
    string? Temperature, int Version = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ClimateRepairInput? Repair = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? Place = null);
public sealed record RecordedVisitFile(string Name, byte[] Content, bool Signature = false, bool Sheet = false);
public sealed record RecordedVisitFileView(Guid Id, string Name, bool Signature, bool Sheet = false);
public sealed record RecordedVisitSummary(Guid Id, DateTimeOffset Performed, bool TimeKnown, string Kind, string Performer, bool External,
    string Service, string CleaningProduct, string Parts, string Note, string? Temperature, int Version,
    [property: JsonIgnore] string? RepairJson = null)
{
    public ClimateRecordedRepair? Repair => ClimateRecordedRepair.Read(RepairJson);
    public DateOnly Day => ClimateAgenda.LocalDay(Performed);
    public TimeOnly? Time => TimeKnown ? ClimateAgenda.LocalTime(Performed) : null;
    public string TimeLabel => Time is TimeOnly time ? time.ToString("HH:mm", CultureInfo.InvariantCulture) : "Horário não informado";
}
public sealed record RecordedVisitDetail(Guid OrderId, Guid ClientId, Guid? AssignedId, RecordedVisitSummary Visit,
    ClimateEquipmentSnapshot? Equipment, bool MayEdit, IReadOnlyList<RecordedVisitFileView> Files,
    string Client, ClimateOrderLocation? Location = null);
public sealed record RecordedVisitOption(Guid Id, Guid ClientId, string Client, string Equipment, Guid PlaceId, string Place,
    Guid RoomId = default);

public sealed partial class ClimateVisitRegistration(TonniDb db, Access access, AccessService audit, Product product,
    WorkService work, FileVerification verification)
{
    private IQueryable<T> Local<T>(IQueryable<T> query) where T : class, IBranchRecord =>
        query.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public void Require()
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersRead);
    }

    public async Task<IReadOnlyList<RecordedVisitOption>> OptionsAsync(CancellationToken ct)
    {
        Require();
        return await (from asset in Local(db.ClimateEquipment).AsNoTracking()
                      join catalog in Local(db.Catalog) on asset.Id equals catalog.Id
                      join model in Local(db.ClimateModels) on asset.ModelId equals model.Id
                      join room in Local(db.ClimateRooms) on asset.RoomId equals room.Id
                      join place in Local(db.ClimatePlaces) on room.PlaceId equals place.Id
                      join link in Local(db.ClientUnits) on place.ClientUnitId equals link.Id
                      join client in db.Clients on link.ClientId equals client.Id
                      where catalog.Active && model.Active && room.Active && place.Active && link.Active
                      orderby client.Name, place.Name, room.Name, catalog.Code
                      select new RecordedVisitOption(asset.Id, link.Id, client.Name, catalog.Code + " · " + place.Name + " · " + room.Name, place.Id, place.Name, room.Id))
            .ToListAsync(ct);
    }

    private IQueryable<WorkOrder> Orders() => Local(db.Orders).Where(row => access.Unit.Administrator || row.AssignedId == access.User.Id);

    public static Task<RecordedVisitSummary?> ForOrderAsync(TonniDb db, WorkOrder order, CancellationToken ct) =>
        db.ClimateRecordedVisits.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id)
            .Select(row => new RecordedVisitSummary(row.Id, row.Performed, row.TimeKnown, row.Kind, row.Performer, row.External,
                row.Service, row.CleaningProduct, row.Parts, row.Note, row.Temperature, row.Version, row.RepairJson)).SingleOrDefaultAsync(ct);

    public async Task<RecordedVisitDetail> DetailAsync(Guid orderId, CancellationToken ct)
    {
        Require();
        var order = await Orders().AsNoTracking().SingleOrDefaultAsync(row => row.Id == orderId, ct) ?? throw new MissingRecord();
        var visit = await ForOrderAsync(db, order, ct) ?? throw new MissingRecord();
        var asset = await ClimateAssets.OrderEquipmentAsync(db, order.CompanyId, order.BranchId, order.Id, ct);
        var opening = await ClimateOrderIntake.DescribeAsync(db, order, ct);
        if (asset is null && opening is null) throw new MissingRecord();
        var client = asset?.Client ?? await (from unit in Local(db.ClientUnits) join item in db.Clients on unit.ClientId equals item.Id
                                             where unit.Id == order.ClientUnitId select item.Name).SingleAsync(ct);
        var files = await Local(db.ClimateVisitEvidence).AsNoTracking().Where(row => row.VisitId == visit.Id).OrderBy(row => row.Name)
            .Select(row => new RecordedVisitFileView(row.Id, row.Name, row.Signature, row.Sheet)).ToListAsync(ct);
        return new(order.Id, order.ClientUnitId, order.AssignedId, visit, asset, !order.Archived
            && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersEdit)
            && (ClimatePermissions.CanConsumeStock(access.Unit) || string.IsNullOrWhiteSpace(visit.Repair?.StockUsage))
            && !await ReviewedAsync(order.Id, ct),
            files, client, opening?.Location);
    }

    public async Task<(string Name, string MediaType, byte[] Content, bool Signature)> FileAsync(Guid orderId, Guid fileId, CancellationToken ct)
    {
        Require();
        var visit = await Orders().AsNoTracking().Where(row => row.Id == orderId)
            .Join(Local(db.ClimateRecordedVisits), order => order.Id, registration => registration.OrderId, (_, registration) => registration.Id)
            .SingleOrDefaultAsync(ct);
        if (visit == Guid.Empty) throw new MissingRecord();
        var file = await Local(db.ClimateVisitEvidence).AsNoTracking().SingleOrDefaultAsync(row => row.VisitId == visit && row.Id == fileId, ct)
            ?? throw new MissingRecord();
        audit.Log(fileId, "clima.visita_realizada_arquivo");
        await db.SaveChangesAsync(ct);
        return (file.Name, file.MediaType, file.Content, file.Signature);
    }

    public Task<Guid> SaveAsync(Guid? orderId, RecordedVisitInput input, IReadOnlyList<RecordedVisitFile> uploads, CancellationToken ct,
        string? signatureDrawing = null) => SaveAsync(orderId, input, uploads, ct, signatureDrawing, null);

    public Task<Guid> SaveHistoricalAsync(RecordedVisitInput input, IReadOnlyList<RecordedVisitFile> uploads, CancellationToken ct,
        string? signatureDrawing = null) => SaveAsync(null, input, uploads, ct, signatureDrawing, null, finishAutomatically: true);

    internal Task<Guid> SaveIntakeAsync(NewWork order, RecordedVisitInput input, CancellationToken ct) =>
        SaveAsync(null, input, [], ct, null, order);

    private async Task<Guid> SaveAsync(Guid? orderId, RecordedVisitInput input, IReadOnlyList<RecordedVisitFile> uploads, CancellationToken ct,
        string? signatureDrawing, NewWork? intake, bool finishAutomatically = false)
    {
        Require();
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersEdit);
        if (!orderId.HasValue) ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersCreate);
        if (orderId is null && intake is null && input.Equipment == Guid.Empty)
            throw new InvalidData("Selecione o equipamento da visita.");
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o envio da visita.");
        if (input.Repair is not null && (input.Kind != ClimateRecordedRepair.Corrective || !string.IsNullOrWhiteSpace(input.ExternalPerformer)))
            throw new InvalidData("Registre o conserto como corretiva e selecione um técnico da equipe ou você mesmo.");
        var drawing = DrawnSignature(signatureDrawing);
        if (drawing is not null) uploads = [.. uploads, drawing];
        if (input.Day.Year < 2000 || !ClimateAgenda.Kinds.Contains(input.Kind) || input.Time?.Ticks % TimeSpan.TicksPerMinute > 0)
            throw new InvalidData("Confira a data, o horário e o tipo da visita.");
        var now = DateTimeOffset.UtcNow;
        if (input.Day > ClimateAgenda.LocalDay(now)) throw new InvalidData("Informe uma visita que já aconteceu.");
        var performed = ClimateAgenda.At(input.Day, input.Time ?? new TimeOnly(12, 0));
        if (input.Time.HasValue && performed > now)
            throw new InvalidData("Informe uma visita que já aconteceu.");
        var service = CompanyService.Text(input.Service, "Serviço executado", 300);
        var external = CompanyService.Text(input.ExternalPerformer, "Profissional ou empresa externa", 150, false);
        var productName = CompanyService.Text(input.CleaningProduct, "Produto de limpeza", 120, false);
        var parts = CompanyService.Text(input.Parts, "Peças utilizadas", 3000, false);
        var note = CompanyService.Text(input.Note, "Observações", 3000, false);
        var temperature = Temperature(input.Temperature);
        if ((input.Technician.HasValue && external.Length > 0) || (!access.Unit.Administrator && (external.Length > 0 || input.Technician is Guid person && person != access.User.Id)))
            throw new InvalidData("Escolha um responsável autorizado pela visita.");
        var technician = input.Technician ?? access.User.Id;
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var version = orderId.HasValue
            ? await DbScope.LockDocumentOrderAsync(db, access.CompanyId, access.BranchId, orderId.Value, ct) ?? throw new MissingRecord()
            : ((int Version, bool Archived, Guid? Assigned)?)null;
        var order = orderId.HasValue ? await Orders().SingleOrDefaultAsync(row => row.Id == orderId.Value, ct) ?? throw new MissingRecord() : null;
        var visit = order is null
            ? await Local(db.ClimateRecordedVisits).SingleOrDefaultAsync(row => row.Id == input.Operation, ct)
            : await Local(db.ClimateRecordedVisits).SingleOrDefaultAsync(row => row.OrderId == order.Id, ct) ?? throw new MissingRecord();
        if (uploads.Count > 8 || uploads.Any(row => row is null || row.Content is not { Length: > 0 }) ||
            uploads.Sum(row => (long)row.Content.Length) > WorkService.StageUploadLimit)
            throw new InvalidData("Envie até oito arquivos, incluindo assinatura e folha preenchida, no limite de 3 MB por envio.");
        if (uploads.Count(row => row.Signature) > 1) throw new InvalidData("Escolha uma assinatura desenhada ou uma imagem de assinatura.");
        if (uploads.Count(row => row.Sheet) > 1 || uploads.Any(row => row.Sheet && row.Signature))
            throw new InvalidData("Anexe uma única folha preenchida, em um arquivo separado da assinatura.");
        var fingerprint = Fingerprint(input, uploads);
        if (visit is not null && !string.IsNullOrWhiteSpace(ClimateRecordedRepair.Read(visit.RepairJson)?.StockUsage))
            ClimatePermissions.RequireStockConsumption(access.Unit);
        if (order is null && visit is not null)
        {
            if (visit.RecorderId == access.User.Id && visit.Submission == fingerprint &&
                await Orders().AnyAsync(row => row.Id == visit.OrderId, ct)) return visit.OrderId;
            throw new ConcurrentEdit("O identificador já foi usado para outro registro de visita.");
        }

        if (order is not null && (visit!.RepairJson is null) != (input.Repair is null))
            throw new InvalidData("Mantenha o tipo do registro original.");
        if (order is null && input.Place is Guid place)
        {
            var chosen = await ClimateAssets.FindSnapshotAsync(db, access.CompanyId, access.BranchId, input.Equipment, ct);
            if (chosen.ClientUnitId != input.Client || chosen.PlaceId != place)
                throw new InvalidData("Escolha um equipamento do cliente e do local informados.");
        }
        var repair = input.Repair is { } draft ? await PrepareRepairAsync(input, draft, order, ct) : null;
        string performer;
        if (order is null)
        {
            await work.ValidateAssignmentAsync(technician, ct);
            performer = external.Length > 0 ? external : await db.Accounts.AsNoTracking().Where(row => row.Id == technician)
                .Select(row => row.Name).SingleAsync(ct);
        }
        else
        {
            if (version!.Value.Archived || visit!.Version != input.Version || await ReviewedAsync(order.Id, ct))
                throw new ConcurrentEdit("A visita foi atualizada ou a revisão da ordem já começou.");
            var asset = await ClimateAssets.OrderEquipmentAsync(db, order.CompanyId, order.BranchId, order.Id, ct);
            var opening = await ClimateOrderIntake.DescribeAsync(db, order, ct);
            if (input.Client != order.ClientUnitId || input.Equipment != (asset?.EquipmentId ?? Guid.Empty)
                || opening is not null && input.Kind != visit.Kind || visit.External && external != visit.Performer || !visit.External && (external.Length > 0 || technician != order.AssignedId))
                throw new InvalidData("Mantenha o cliente, o equipamento e o responsável do registro original.");
            performer = visit.Performer;
        }
        var files = await VerifyAsync(uploads, ct);
        if (drawing is not null && !ReportImage.ContainsDrawnSignature(drawing.Content))
            throw new InvalidData("Desenhe e confirme um traço visível na área de assinatura.");
        if (order is null)
        {
            var title = repair is null ? $"{input.Kind} · Visita realizada" : "Conserto realizado";
            var newOrder = intake is null ? new NewWork(title, input.Client, technician, input.Day, input.Equipment)
                : intake with { Assigned = technician };
            var id = await work.CreateAsync(newOrder, ct, automaticClimate: false, historicalClimate: true);
            visit = new ClimateRecordedVisit { Id = input.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId,
                OrderId = id, RecorderId = access.User.Id, Submission = fingerprint };
            db.ClimateRecordedVisits.Add(visit);
        }
        else
        {
            if (files.Count > 0)
            {
                var currentFiles = Local(db.ClimateVisitEvidence).Where(row => row.VisitId == visit!.Id);
                if (await currentFiles.CountAsync(ct) + files.Count > 8 ||
                    files.Any(row => row.Signature) && await currentFiles.AnyAsync(row => row.Signature, ct) ||
                    files.Any(row => row.Sheet) && await currentFiles.AnyAsync(row => row.Sheet, ct))
                    throw new InvalidData("A ficha aceita até oito arquivos, uma assinatura e uma folha preenchida.");
            }
            visit!.Version++;
            order.Version++;
            order.Due = ClimateAgenda.At(input.Day, new TimeOnly(23, 59));
            if (order.Title == $"{visit.Kind} · Visita realizada") order.Title = $"{input.Kind} · Visita realizada";
        }
        visit!.Performed = performed;
        visit.TimeKnown = input.Time.HasValue;
        visit.Kind = input.Kind;
        visit.Performer = performer;
        visit.External = external.Length > 0;
        visit.Service = service;
        visit.CleaningProduct = productName;
        visit.Parts = parts;
        visit.Note = note;
        visit.Temperature = temperature;
        if (repair is not null) visit.RepairJson = JsonSerializer.Serialize(repair);
        foreach (var file in files)
        {
            file.CompanyId = visit.CompanyId;
            file.BranchId = visit.BranchId;
            file.VisitId = visit.Id;
        }
        db.ClimateVisitEvidence.AddRange(files);
        audit.Log(visit.Id, orderId.HasValue ? "clima.visita_realizada_editar" : "clima.visita_realizada_registrar");
        if (files.SingleOrDefault(file => file.Signature) is { } signature) audit.Log(signature.Id, "clima.visita_realizada_assinar");
        if (files.SingleOrDefault(file => file.Sheet) is { } sheet) audit.Log(sheet.Id, "clima.visita_anexar_folha");
        await db.SaveChangesAsync(ct);
        if (order is null && (repair is not null || finishAutomatically)) await work.FinishRecordedClimateVisitAsync(visit.OrderId, ct);
        return visit.OrderId;
    }

    private async Task<ClimateRecordedRepair> PrepareRepairAsync(RecordedVisitInput input, ClimateRepairInput draft, WorkOrder? order, CancellationToken ct)
    {
        if (draft.Parts?.Any(line => !string.IsNullOrWhiteSpace(line?.StockCode)) == true)
            ClimatePermissions.RequireStockConsumption(access.Unit);
        var cause = CompanyService.Text(draft.Cause, "Causa do defeito", 300);
        var asset = order is null
            ? await ClimateAssets.FindSnapshotAsync(db, access.CompanyId, access.BranchId, input.Equipment, ct)
            : await ClimateAssets.OrderEquipmentAsync(db, order.CompanyId, order.BranchId, order.Id, ct);
        if (asset is null || asset.EquipmentId != input.Equipment || asset.ClientUnitId != input.Client || asset.PlaceId != draft.Place)
            throw new InvalidData("Escolha o local e o equipamento do cliente nesta filial.");
        var model = await Local(db.ClimateEquipment).Where(row => row.Id == input.Equipment).Select(row => row.ModelId).SingleAsync(ct);
        var parts = await ClimateInventory.PrepareRepairPartsAsync(db, access.CompanyId, access.BranchId, input.Client, model, draft.Parts, ct);
        return new(cause, parts);
    }

    private async Task<bool> ReviewedAsync(Guid order, CancellationToken ct) =>
        await Local(db.WorkEvents).AnyAsync(row => row.OrderId == order && (row.Stage == "agenda" || row.Stage == "ordens") && !row.Held, ct)
        || await Local(db.WorkApprovals).AnyAsync(row => row.OrderId == order && (row.Stage == "agenda" || row.Stage == "ordens"), ct);

    private static string? Temperature(string? supplied)
    {
        if (string.IsNullOrWhiteSpace(supplied)) return null;
        if (supplied.Length <= 12 && decimal.TryParse(supplied.Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out var value) && value is >= -273.15m and <= 999m && decimal.Round(value, 2) == value)
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        throw new InvalidData("Informe uma temperatura em °C com até duas casas decimais.");
    }

    private static string Fingerprint(RecordedVisitInput input, IReadOnlyList<RecordedVisitFile> files)
    {
        var bytes = files.Any(file => file.Sheet)
            ? JsonSerializer.SerializeToUtf8Bytes(new { input, Files = files.Select(file => new
                { file.Name, file.Signature, file.Sheet, Hash = Convert.ToHexString(SHA256.HashData(file.Content)) }) })
            : JsonSerializer.SerializeToUtf8Bytes(new { input, Files = files.Select(file => new
                { file.Name, file.Signature, Hash = Convert.ToHexString(SHA256.HashData(file.Content)) }) });
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    internal static RecordedVisitFile? DrawnSignature(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        const string prefix = "data:image/png;base64,";
        if (value.Length > 300_000 || !value.StartsWith(prefix, StringComparison.Ordinal))
            throw new InvalidData("A assinatura desenhada deve ser uma imagem PNG válida.");
        var encoded = value.AsSpan(prefix.Length);
        var buffer = new byte[encoded.Length / 4 * 3];
        if (!Convert.TryFromBase64Chars(encoded, buffer, out var written) || written == 0)
            throw new InvalidData("A assinatura desenhada deve ser uma imagem PNG válida.");
        return new("assinatura-da-visita.png", buffer[..written], Signature: true);
    }

    private async Task<List<ClimateVisitEvidence>> VerifyAsync(IReadOnlyList<RecordedVisitFile> uploads, CancellationToken ct)
    {
        var files = new List<ClimateVisitEvidence>(uploads.Count);
        foreach (var file in uploads)
        {
            var name = CompanyService.Text(file.Name, "Nome do arquivo", 160);
            if (name.Any(character => char.IsControl(character) || character is '/' or '\\')) throw new InvalidData("Nome do arquivo inválido.");
            var mediaType = FileVerification.MediaType(name, file.Content);
            var image = mediaType is "image/png" or "image/jpeg" or "image/webp";
            if (!image && !(file.Sheet && mediaType == "application/pdf"))
                throw new InvalidData(file.Sheet ? "Anexe a folha preenchida em PDF, PNG, JPEG ou WebP." : "Envie imagens PNG, JPEG ou WebP.");
            try
            {
                if (!await verification.CleanAsync(file.Content, ct)) throw new InvalidData("A verificação de segurança não liberou o arquivo.");
            }
            catch (Exception error) when (!ct.IsCancellationRequested && error is IOException or System.Net.Sockets.SocketException or OperationCanceledException)
            {
                throw new InvalidData("A verificação de arquivos está indisponível. Repita o envio.");
            }
            files.Add(new ClimateVisitEvidence { Name = name, MediaType = mediaType!, Signature = file.Signature, Sheet = file.Sheet, Content = file.Content });
        }
        return files;
    }
}
