using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarLayoutInput(Guid Operation, Guid Order, string? Name, Guid Inverter, int InverterCount, decimal? Area, int Rows,
    string? Arrangement, string? Shade, int Version = 0);

public sealed record SolarLayoutSnapshot(Guid Sizing, string SizingCode, int SizingRevision, string UnitCode, string Module, int ModuleCount,
    Guid Inverter, string InverterCode, int InverterRevision, string InverterName, string Manufacturer, string Model, decimal InverterWatts,
    int InverterCount, decimal Area, decimal UsedArea, int Rows, int ModulesPerRow, int ExtraRows, decimal Azimuth, decimal Tilt,
    decimal DcKwp, decimal AcKw, decimal DcAc, string Arrangement, string Shade);

public sealed record SolarLayoutOrigin(Guid Order, string Code, string Title, SolarStageSizing Sizing, decimal AvailableArea, string UnitCode);

public sealed record SolarLayoutView(Guid Id, Guid Order, string OrderCode, string OrderTitle, ushort Number, int Version, string Name,
    bool Active, bool Selected, DateTimeOffset? ApprovedAt, string? ApprovedBy, string? PlanName, SolarLayoutSnapshot Snapshot)
{
    public string Code => RecordCode.Format(Number, "AR");
    public string Status => !Active ? "Arquivado" : Selected ? "Aprovado e vinculado" : ApprovedAt.HasValue ? "Aprovado" : "Em revisão";
}

public sealed record SolarStageLayout(Guid Id, string Code, int Version, string Name, string Inverter, int InverterCount, int Modules)
{
    public string Reference => $"{Code} · revisão {Version} · {Name}";
}

public sealed partial class SolarEngineering
{
    private IQueryable<SolarLayout> Layouts => Within(db.SolarLayouts);

    private IQueryable<WorkOrder> LayoutOrders => VisibleOrders.Where(order => !order.Archived && order.Closed == null
        && db.SolarSizingScenarios.Any(sizing => sizing.CompanyId == Company && sizing.BranchId == Branch
            && sizing.OrderId == order.Id && sizing.Active && sizing.Selected && sizing.Confirmed != null)
        && db.WorkEvents.Any(entry => entry.CompanyId == Company && entry.BranchId == Branch
            && entry.OrderId == order.Id && entry.Stage == "dimensionamento" && !entry.Held)
        && !db.WorkEvents.Any(entry => entry.CompanyId == Company && entry.BranchId == Branch
            && entry.OrderId == order.Id && entry.Stage == "propostas" && !entry.Held)
        && !db.WorkApprovals.Any(item => item.CompanyId == Company && item.BranchId == Branch && item.OrderId == order.Id
            && item.Stage == "propostas" && item.Approved == null));

    public async Task<IReadOnlyList<SolarEngineeringOption>> LayoutOrdersAsync(CancellationToken ct)
    {
        Require();
        var options = await LayoutOrders.OrderByDescending(row => row.Created)
            .Select(row => new { row.Id, row.Title, row.SequenceNumber }).ToListAsync(ct);
        return options.Select(row => new SolarEngineeringOption(row.Id, $"{RecordCode.Format(row.SequenceNumber, "OP")} · {row.Title}")).ToArray();
    }

    public async Task<IReadOnlyList<SolarEngineeringOption>> InvertersAsync(CancellationToken ct)
    {
        Require();
        var options = await Items().Where(row => row.Active && row.Category == Inverter).OrderBy(row => row.Name)
            .Select(row => new { row.Id, row.Number, row.Name, row.PowerWatts }).ToListAsync(ct);
        return options.Select(row => new SolarEngineeringOption(row.Id, $"{RecordCode.Format(row.Number, "IT")} · {row.Name} · {row.PowerWatts:0.##} W")).ToArray();
    }

    public async Task<SolarLayoutOrigin> LayoutOriginAsync(Guid order, CancellationToken ct)
    {
        var (view, sizing, snapshot, availableArea) = await LayoutBasisAsync(order, ct);
        return new(order, view.Order.Number, view.Order.Title, sizing, availableArea, snapshot.UnitCode);
    }

    private async Task<(WorkView Order, SolarStageSizing Sizing, SolarSizingSnapshot Snapshot, decimal AvailableArea)> LayoutBasisAsync(Guid order, CancellationToken ct)
    {
        Require();
        var view = await work.GetAsync(order, false, ct);
        if (view.Order.Archived || view.Order.Closed.HasValue
            || view.SolarSource?.Sizing is not { } sizing
            || !view.History.Any(entry => entry.Stage == "dimensionamento" && !entry.Held))
            throw new InvalidData("Registre o dimensionamento conferido na operação antes de preparar o arranjo.");
        var row = await Within(db.SolarSizingScenarios).AsNoTracking().Where(item => item.Id == sizing.Id && item.OrderId == order)
            .Select(item => new { item.Snapshot, item.AvailableArea }).SingleAsync(ct);
        return (view, sizing, JsonSerializer.Deserialize<SolarSizingSnapshot>(row.Snapshot)!, row.AvailableArea);
    }

    public async Task<bool> MayChangeLayoutAsync(Guid order, CancellationToken ct)
    {
        Require();
        return await LayoutOrders.AnyAsync(row => row.Id == order, ct);
    }

    private sealed class LayoutRow
    {
        public Guid Id { get; init; }
        public Guid OrderId { get; init; }
        public ushort Number { get; init; }
        public int Version { get; init; }
        public required string Name { get; init; }
        public bool Active { get; init; }
        public bool Selected { get; init; }
        public DateTimeOffset? ApprovedAt { get; init; }
        public string? ApprovedBy { get; init; }
        public string? PlanName { get; init; }
        public required string Snapshot { get; init; }
        public required string OrderTitle { get; init; }
        public ushort OrderNumber { get; init; }
    }

    private IQueryable<LayoutRow> LayoutRows() =>
        from row in Layouts.AsNoTracking()
        join order in VisibleOrders on row.OrderId equals order.Id
        select new LayoutRow { Id = row.Id, OrderId = row.OrderId, Number = row.Number, Version = row.Version, Name = row.Name,
            Active = row.Active, Selected = row.Selected, ApprovedAt = row.ApprovedAt, ApprovedBy = row.ApprovedBy,
            PlanName = row.PlanName, Snapshot = row.Snapshot, OrderTitle = order.Title, OrderNumber = order.SequenceNumber };

    private static SolarLayoutView View(LayoutRow row) => new(row.Id, row.OrderId, RecordCode.Format(row.OrderNumber, "OP"), row.OrderTitle,
        row.Number, row.Version, row.Name, row.Active, row.Selected, row.ApprovedAt, row.ApprovedBy, row.PlanName,
        JsonSerializer.Deserialize<SolarLayoutSnapshot>(row.Snapshot)!);

    public async Task<SolarLayoutView> ReadLayoutAsync(Guid id, CancellationToken ct)
    {
        Require();
        return View(await LayoutRows().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord());
    }

    public async Task<SolarPage<SolarLayoutView>> ListLayoutsAsync(Guid? order, string? search, bool archived, int page, CancellationToken ct)
    {
        Require();
        if (order.HasValue && !await VisibleOrders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
        var rows = LayoutRows().Where(row => row.Active != archived);
        if (order.HasValue) rows = rows.Where(row => row.OrderId == order);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length != 0)
        {
            var number = RecordCode.Parse(term, "AR");
            rows = rows.Where(row => row.Number == number || row.Name.Contains(term) || row.OrderTitle.Contains(term));
        }
        var records = await PageAsync(rows.OrderByDescending(row => row.Number), page, ct);
        return new(records.Rows.Select(View).ToArray(), records.More);
    }

    private static SolarLayoutInput LayoutInputs(Guid? id, SolarLayoutInput input) => input with
    {
        Operation = Key(id ?? input.Operation),
        Name = CompanyService.Text(input.Name, "Nome do arranjo", 120),
        Area = Measure(input.Area, .001m, 1_000_000m, 3, "a área aproveitável"),
        Arrangement = CompanyService.Text(input.Arrangement, "Observações sobre o desenho", 400, false),
        Shade = CompanyService.Text(input.Shade, "Premissa de sombreamento", 500)
    };

    private async Task<SolarLayoutSnapshot> PlanLayoutAsync(SolarLayoutInput input, CancellationToken ct)
    {
        var (_, sizing, plan, availableArea) = await LayoutBasisAsync(input.Order, ct);
        if (!await LayoutOrders.AnyAsync(row => row.Id == input.Order, ct))
            throw new InvalidData("A proposta já foi registrada ou aguarda aprovação. Consulte o arranjo da operação.");
        if (input.Area < plan.AreaUsed || input.Area > availableArea)
            throw new InvalidData("A área deve acomodar os módulos e ficar dentro da área do dimensionamento.");
        if (input.Rows < 1 || input.Rows > plan.ModuleCount)
            throw new InvalidData($"Informe de 1 a {plan.ModuleCount} fileiras para distribuir os módulos.");
        if (input.InverterCount is < 1 or > 10000 || input.InverterCount > plan.ModuleCount)
            throw new InvalidData("Confira a quantidade de inversores em relação ao arranjo.");
        var inverter = await ReadItemAsync(input.Inverter, ct);
        if (!inverter.Active || inverter.Category != Inverter || inverter.PowerWatts is not decimal watts)
            throw new InvalidData("Selecione um inversor ativo com potência cadastrada.");
        var ac = watts / 1000 * input.InverterCount;
        return new(sizing.Id, sizing.Code, sizing.Version, plan.UnitCode, $"{plan.Module.Code} · {plan.Module.Name}", plan.ModuleCount,
            inverter.Id, inverter.Code, inverter.Version, inverter.Name, inverter.Manufacturer, inverter.Model, watts, input.InverterCount,
            input.Area!.Value, plan.AreaUsed, input.Rows, plan.ModuleCount / input.Rows, plan.ModuleCount % input.Rows, plan.Source.Values.Azimuth,
            plan.Source.Values.Tilt, plan.PowerKwp, ac, decimal.Round(plan.PowerKwp / ac, 3), input.Arrangement!, input.Shade!);
    }

    public async Task<SolarLayoutSnapshot> PreviewLayoutAsync(Guid? id, SolarLayoutInput input, CancellationToken ct)
    {
        Require();
        var clean = LayoutInputs(id, input);
        if (id.HasValue)
        {
            var row = await ReadLayoutAsync(id.Value, ct);
            CheckLayoutDraft(row.Order, row.Version, row.Active, row.ApprovedAt, clean);
        }
        return await PlanLayoutAsync(clean, ct);
    }

    public async Task<Guid> SaveLayoutAsync(Guid? id, SolarLayoutInput input, SolarFileInput? plan, CancellationToken ct)
    {
        Require();
        var clean = LayoutInputs(id, input);
        if (!await VisibleOrders.AnyAsync(row => row.Id == clean.Order, ct)) throw new MissingRecord();
        var attachment = await VerifySolarAttachmentAsync(plan, "A planta", ct);
        await LockAsync(ct);
        if (!await VisibleOrders.AnyAsync(row => row.Id == clean.Order, ct)) throw new MissingRecord();
        var row = await Layouts.SingleOrDefaultAsync(item => item.Id == clean.Operation && item.OrderId == clean.Order, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        var hash = Fingerprint(new { clean, attachment?.Name,
            ContentHash = attachment is null ? null : Convert.ToHexString(SHA256.HashData(attachment.Content)) });
        if (row is not null && !id.HasValue) return Replay(row.Id, hash, row.CreateHash);
        if (row is not null) CheckLayoutDraft(row.OrderId, row.Version, row.Active, row.ApprovedAt, clean);
        var result = await PlanLayoutAsync(clean, ct);
        if (row is null)
        {
            row = new() { Id = clean.Operation, CompanyId = Company, BranchId = Branch, OrderId = clean.Order, CreateHash = hash };
            db.SolarLayouts.Add(row);
        }
        else row.Version++;
        row.SizingId = result.Sizing;
        row.InverterId = result.Inverter;
        row.Name = clean.Name!;
        row.Snapshot = JsonSerializer.Serialize(result);
        if (attachment is not null)
        {
            row.PlanName = attachment.Name;
            row.PlanMedia = attachment.Media;
            row.PlanContent = attachment.Content;
        }
        audit.Log(row.Id, id.HasValue ? "solar.arranjo_editar" : "solar.arranjo_cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    private static void CheckLayoutDraft(Guid order, int version, bool active, DateTimeOffset? approved, SolarLayoutInput input)
    {
        CheckVersion(version, input.Version);
        if (order != input.Order || !active || approved.HasValue)
            throw new InvalidData("Edite um arranjo em revisão e preserve sua operação de origem.");
    }

    public async Task UpdateLayoutAsync(Guid id, int version, string action, CancellationToken ct)
    {
        await LockAsync(ct, manage: action is "aprovar" or "vincular");
        var found = await ReadLayoutAsync(id, ct);
        CheckVersion(found.Version, version);
        var row = await Layouts.SingleAsync(item => item.Id == id, ct);
        switch (action)
        {
            case "aprovar" when row.Active && !row.ApprovedAt.HasValue:
                var data = found.Snapshot;
                var current = await PlanLayoutAsync(new(row.Id, row.OrderId, row.Name, row.InverterId, data.InverterCount, data.Area, data.Rows,
                    data.Arrangement, data.Shade, row.Version), ct);
                if (current != data) throw new ConcurrentEdit("O dimensionamento ou o inversor mudou. Edite e revise o arranjo.");
                row.ApprovedAt = DateTimeOffset.UtcNow;
                row.ApprovedBy = access.User.Name;
                await SelectLayoutAsync(row, ct);
                break;
            case "vincular" when row.Active && row.ApprovedAt.HasValue && !row.Selected:
                var (_, sizing, _, _) = await LayoutBasisAsync(row.OrderId, ct);
                if (!await LayoutOrders.AnyAsync(item => item.Id == row.OrderId, ct)
                    || found.Snapshot.Sizing != sizing.Id || found.Snapshot.SizingRevision != sizing.Version)
                    throw new InvalidData("O arranjo precisa corresponder ao dimensionamento registrado e anteceder a proposta.");
                await SelectLayoutAsync(row, ct);
                break;
            case "arquivar" when row.Active && !row.Selected: row.Active = false; break;
            case "restaurar" when !row.Active: row.Active = true; break;
            default: throw new InvalidData("A ação não está disponível neste arranjo.");
        }
        row.Version++;
        audit.Log(id, "solar.arranjo_" + action);
        await db.SaveChangesAsync(ct);
    }

    private async Task SelectLayoutAsync(SolarLayout row, CancellationToken ct)
    {
        var other = await Layouts.SingleOrDefaultAsync(item => item.OrderId == row.OrderId && item.Selected, ct);
        if (other is not null)
        {
            other.Selected = false;
            other.Version++;
            await db.SaveChangesAsync(ct);
        }
        row.Selected = true;
    }

    private static readonly CultureInfo LayoutCulture = CultureInfo.GetCultureInfo("pt-BR");
    private static string DecimalLabel(decimal value) => value.ToString("0.###", LayoutCulture);

    public async Task<SolarFile> LayoutPdfAsync(Guid id, CancellationToken ct)
    {
        var view = await ReadLayoutAsync(id, ct);
        var plan = view.Snapshot;
        var lines = new List<string>
        {
            $"{view.Code} · revisão {view.Version} · {view.Status}",
            $"{access.Unit.Company} · {access.Unit.Branch}",
            $"{view.OrderCode} · {view.OrderTitle} · unidade {plan.UnitCode}",
            $"Dimensionamento {plan.SizingCode} · revisão {plan.SizingRevision}",
            $"Módulo: {plan.Module} · quantidade {plan.ModuleCount}",
            $"Inversor: {plan.InverterCode} · {plan.InverterName} · {plan.Manufacturer} · {plan.Model} · quantidade {plan.InverterCount}",
            $"Potência dos módulos: {DecimalLabel(plan.DcKwp)} kWp · inversores: {DecimalLabel(plan.AcKw)} kW · relação CC/CA {DecimalLabel(plan.DcAc)}",
            $"Área aproveitável: {DecimalLabel(plan.Area)} m² · área ocupada: {DecimalLabel(plan.UsedArea)} m²",
            $"Azimute a partir do norte: {DecimalLabel(plan.Azimuth)}° · inclinação: {DecimalLabel(plan.Tilt)}°",
            $"Arranjo: {plan.Rows} fileiras · {RowDistribution(plan)}",
            $"Sombreamento: {plan.Shade}"
        };
        if (plan.Arrangement.Length > 0) lines.Add("Observações: " + plan.Arrangement);
        if (view.ApprovedBy is not null) lines.Add($"Aprovado por {view.ApprovedBy}");
        if (view.PlanName is not null) lines.Add($"Planta anexada: {view.PlanName}");
        audit.Log(id, "solar.arranjo_exportar");
        await db.SaveChangesAsync(ct);
        return new($"{view.Code}-rev{view.Version}.pdf", "application/pdf", PdfReport.Create("Arranjo do sistema fotovoltaico", lines));
    }

    public static string RowDistribution(SolarLayoutSnapshot plan) => plan.ExtraRows == 0
        ? $"{plan.ModulesPerRow} módulos em cada fileira"
        : $"Primeiras {plan.ExtraRows} com {plan.ModulesPerRow + 1} módulos, demais com {plan.ModulesPerRow}";

    public async Task<SolarFile> DownloadPlanAsync(Guid id, CancellationToken ct)
    {
        await ReadLayoutAsync(id, ct);
        var file = await Layouts.AsNoTracking().Where(row => row.Id == id && row.PlanContent != null)
            .Select(row => new SolarFile(row.PlanName!, row.PlanMedia!, row.PlanContent!)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(id, "solar.arranjo_planta_baixar");
        await db.SaveChangesAsync(ct);
        return file;
    }

    private async Task<SolarFile?> VerifySolarAttachmentAsync(SolarFileInput? input, string subject, CancellationToken ct)
    {
        if (input is null) return null;
        var name = CompanyService.Text(input.Name, "Nome do arquivo", 160);
        if (input.Content.Length is 0 or > SolarSales.FileLimit || name.Any(ch => char.IsControl(ch) || ch is '/' or '\\'))
            throw new InvalidData("Use um arquivo de até 3 MB com nome válido.");
        var media = FileVerification.MediaType(name, input.Content);
        if (media is not ("application/pdf" or "image/png" or "image/jpeg" or "image/webp"))
            throw new InvalidData($"{subject} deve ser PDF ou uma imagem PNG, JPEG ou WebP.");
        try
        {
            if (!await verification.CleanAsync(input.Content, ct)) throw new InvalidData("A verificação de segurança não liberou o arquivo.");
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is IOException or System.Net.Sockets.SocketException or OperationCanceledException)
        { throw new InvalidData("A verificação de arquivos está indisponível. Repita o envio."); }
        return new(name, media, input.Content);
    }
}
