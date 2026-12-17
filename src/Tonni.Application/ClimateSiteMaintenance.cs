using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateSiteMaintenanceInput(string? Category, DateOnly? ValidUntil, bool IncludesCost = false,
    string? Notes = null, bool Signed = false);
public sealed record ClimateSiteMaintenanceConfirmation(Guid Operation, string? Digest, ClimateSiteMaintenanceInput? Document, bool Confirmed);
public sealed record ClimateSiteMaintenanceSite(Guid Id, Guid ClientId, string Name, string Client, string Address, bool Active);
public sealed record ClimateSiteMaintenanceRow(Guid Id, ushort Number, string Category, DateOnly ValidUntil, bool IncludesCost,
    bool Signed, string Author, DateTimeOffset Issued, DateTimeOffset? Revoked = null, ushort? ReplacementNumber = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RevocationReason = null)
{
    public string Code => RecordCode.Format(Number, ClimateSiteMaintenance.Prefix);
    public string? ReplacementCode => ClimateSiteMaintenance.Code(ReplacementNumber);
    public string Status => ClimateSiteMaintenance.EditionStatus(ValidUntil, Revoked, ReplacementNumber);
}
public sealed record ClimateSiteMaintenanceDirectory(ClimateSiteMaintenanceSite Site, string? LastCategory,
    IReadOnlyList<ClimateSiteMaintenanceRow> Rows, int Page, bool More);
public sealed record ClimateSiteMaintenanceActivity(Guid EquipmentId, string Name, string Frequency);
public sealed record ClimateSiteMaintenancePreview(IReadOnlyList<ClimateSitePmocAsset> Equipment,
    IReadOnlyList<ClimateSiteMaintenanceActivity> Activities, IReadOnlyList<string> Lines, IReadOnlyList<string> Pending, string? Digest);

public sealed partial class ClimateSiteMaintenance(TonniDb db, Access access, AccessService audit, ClimateSitePmocs pmoc, Product product,
    ClimateSiteMaintenanceVerificationAddress? verification = null)
{
    public const string Prefix = "PL";
    public const string Title = "Plano de manutenção do local";
    public const string Suffix = "/plano-manutencao";
    private const int PageSize = 25;
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    public bool Manage => pmoc.Manage;
    public bool Finance => access.Unit.Can(Permission.Finance);
    private DateOnly Today => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<ClimateSiteMaintenanceEdition> Editions => Local(db.ClimateSiteMaintenanceEditions);

    private void Require(bool manage = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        pmoc.Require(manage);
    }

    public async Task<ClimateSiteMaintenanceDirectory> ReadAsync(Guid place, int page, CancellationToken ct)
    {
        Require();
        var site = await FindAsync(place, ct);
        var finance = Finance;
        var visible = Editions.AsNoTracking().Where(row => row.PlaceId == place && (finance || !row.IncludesCost));
        var previous = Manage ? await visible.OrderByDescending(row => row.Number).Select(row => row.Category).FirstOrDefaultAsync(ct) : null;
        page = Math.Clamp(page, 1, 10000);
        var rows = await Summaries(visible.OrderByDescending(row => row.Number)
            .Skip((page - 1) * PageSize).Take(PageSize + 1)).ToArrayAsync(ct);
        return new(site, previous, rows.Take(PageSize).ToArray(), page, rows.Length > PageSize);
    }

    public async Task<ClimateSiteMaintenancePreview> PreviewAsync(Guid place, ClimateSiteMaintenanceInput input, CancellationToken ct)
    {
        Require(true);
        var site = await FindAsync(place, ct);
        var (preview, _, brand) = await PrepareAsync(site, input, ct);
        if (input.IncludesCost) await LogAsync(place, "clima.plano_local_custo_consultar", ct);
        return brand?.Identification is { Count: > 0 } identification
            ? preview with { Lines = [.. identification, "", .. preview.Lines] } : preview;
    }

    public async Task<Guid> IssueAsync(Guid place, ClimateSiteMaintenanceConfirmation confirmation, CancellationToken ct)
    {
        Require(true);
        if (!confirmation.Confirmed || confirmation.Operation == Guid.Empty || confirmation.Digest is not { Length: 64 }
            || confirmation.Document is not { } document)
            throw new InvalidData("Confira e confirme a prévia antes de emitir.");
        if (document.IncludesCost && !Finance) throw new AccessDenied();
        document = NormalizeNotes(document);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var previous = await Editions.AsNoTracking().Where(row => row.Id == confirmation.Operation)
            .Select(row => new { row.PlaceId, row.AuthorId, row.Digest, row.IncludesCost, row.Snapshot }).SingleOrDefaultAsync(ct);
        if (previous is not null)
        {
            if (previous.IncludesCost && !Finance) throw new AccessDenied();
            if (previous.PlaceId == place && previous.AuthorId == access.User.Id && previous.Digest == confirmation.Digest)
            {
                using var recordedSnapshot = JsonDocument.Parse(previous.Snapshot);
                var recorded = recordedSnapshot.RootElement.GetProperty("document").Deserialize<ClimateSiteMaintenanceInput>(ClimateSitePmocs.Json);
                if (recorded == document) return confirmation.Operation;
            }
            throw new ConcurrentEdit("Esta operação de emissão já foi utilizada.");
        }
        var site = await FindAsync(place, ct);
        var (preview, snapshot, brand) = await PrepareAsync(site, document, ct);
        if (preview.Digest is null) throw new InvalidData(string.Join(" ", preview.Pending));
        if (preview.Digest != confirmation.Digest) throw new ConcurrentEdit("O plano ou seus dados de origem mudaram. Confira a nova prévia.");
        var last = await Editions.MaxAsync(row => (ushort?)row.Number, ct) ?? 0;
        if (last == ushort.MaxValue) throw new InvalidData("A sequência de planos atingiu o limite nesta filial.");
        var number = (ushort)(last + 1);
        var code = RecordCode.Format(number, Prefix);
        var now = DateTimeOffset.UtcNow;
        var replaces = await Editions.AsNoTracking().Where(row => row.PlaceId == place && row.IncludesCost == document.IncludesCost)
            .OrderByDescending(row => row.Number).Select(row => (Guid?)row.Id).FirstOrDefaultAsync(ct);
        var lines = new List<string> {
            $"Emissão: {ClimateAgenda.LocalDay(now):dd/MM/yyyy} às {ClimateAgenda.LocalTime(now):HH:mm}", $"Emitido no Tonni por {access.User.Name}", ""
        };
        lines.AddRange(preview.Lines);
        ReportFigure? qr = null;
        string? verificationHash = null;
        if (verification is not null)
        {
            var token = DocumentShareTokens.Create();
            verificationHash = DocumentShareTokens.Hash(token);
            lines.AddRange(["", "Verificação da emissão", verification.Address, "Código de verificação:", token]);
            qr = new("Consultar situação do plano", QrReport.Render($"{verification.Address}#acesso={token}"), 144, 144);
        }
        var pdf = PdfReport.Create($"{Title} · {code}", lines, footerLine: code, figure: qr, brand: brand);
        if (pdf.Length > 8 * 1024 * 1024) throw new InvalidData("O PDF excede o limite de 8 MB.");
        db.ClimateSiteMaintenanceEditions.Add(new()
        {
            Id = confirmation.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId, PlaceId = place,
            Number = number, Category = document.Category!, ValidUntil = document.ValidUntil!.Value, IncludesCost = document.IncludesCost,
            Signed = document.Signed, AuthorId = access.User.Id, Author = access.User.Name, Issued = now,
            ReplacesId = replaces, VerificationHash = verificationHash, Digest = preview.Digest, Snapshot = snapshot!, Pdf = pdf
        });
        if (replaces is Guid replacedId) audit.Log(replacedId, "clima.plano_local_substituir");
        await LogAsync(confirmation.Operation, "clima.plano_local_emitir", ct);
        return confirmation.Operation;
    }

    public async Task<(byte[] Content, string Name)> DownloadAsync(Guid place, Guid id, CancellationToken ct)
    {
        Require();
        var file = await Editions.AsNoTracking().Where(row => row.PlaceId == place && row.Id == id)
            .Select(row => new { row.Number, row.IncludesCost }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (file.IncludesCost && !Finance) throw new AccessDenied();
        var content = await Editions.AsNoTracking().Where(row => row.PlaceId == place && row.Id == id)
            .Select(row => row.Pdf).SingleAsync(ct);
        await LogAsync(id, "clima.plano_local_exportar", ct);
        return (content, $"{RecordCode.Format(file.Number, Prefix)}.pdf");
    }

    private async Task<ClimateSiteMaintenanceSite> FindAsync(Guid place, CancellationToken ct) =>
        await Sites.Where(site => site.Id == place)
            .Select(site => new ClimateSiteMaintenanceSite(site.Id, site.ClientId, site.Name, site.Client, site.Address, site.Active))
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();

    private async Task<(ClimateSiteMaintenancePreview Preview, string? Snapshot, ReportBrand? Brand)> PrepareAsync(
        ClimateSiteMaintenanceSite site, ClimateSiteMaintenanceInput input, CancellationToken ct)
    {
        if (!site.Active) throw new InvalidData("Ative o local e o cliente para gerar o plano.");
        if (input.IncludesCost && !Finance) throw new AccessDenied();
        var today = Today;
        var validDate = input.ValidUntil is DateOnly valid && valid >= today && valid.Year <= 2100;
        var document = NormalizeNotes(input);
        var equipment = await pmoc.SiteEquipmentAsync(site.ClientId, site.Id, ct);
        var routines = await pmoc.RoutinesAsync(equipment.Select(row => row.Id).ToArray(), today,
            validDate ? input.ValidUntil!.Value : today.AddYears(1), ct);
        var pending = new List<string>();
        if (!ClimateSitePmocs.Categories.Contains(input.Category)) pending.Add("Selecione a atividade do local.");
        if (!validDate) pending.Add("Informe uma validade a partir de hoje, até 2100.");
        if (equipment.Count == 0) pending.Add("Cadastre pelo menos um equipamento ativo neste local.");
        if (routines.Length == 0 && equipment.Count != 0) pending.Add("Cadastre pelo menos uma rotina ativa no local.");
        var byEquipment = routines.ToLookup(row => row.EquipmentId);
        var lines = new List<string>
        {
            $"Prestador: {access.Unit.Company} · Filial: {access.Unit.Branch}", $"Cliente: {site.Client}", $"Local: {site.Name}",
            $"Endereço: {site.Address}", $"Atividade do local: {input.Category}", $"Validade: {input.ValidUntil:dd/MM/yyyy}",
            "Documento de gestão do parque de equipamentos. O PMOC possui emissão própria."
        };
        if (document.Notes is { Length: > 0 } notes) lines.AddRange(["", "Observações da capa", notes]);
        lines.AddRange(["", "Referências técnicas", "Lei 13.589/2018 · Manutenção de sistemas de climatização e PMOC."]);
        var sectorReference = document.Category switch
        {
            "Alimentos" => "RDC Anvisa 216/2004 · Boas práticas para serviços de alimentação.",
            "Saúde" => "RDC Anvisa 50/2002 · Projetos físicos de estabelecimentos assistenciais.",
            "Farmácia e drogaria" => "RDC Anvisa 44/2009 · Boas práticas em farmácias e drogarias.",
            _ => null
        };
        if (sectorReference is not null) lines.Add(sectorReference);
        var since = today.AddMonths(-12);
        var completed = await CompletedOrdersAsync(site, since, today, ct);
        var preventive = completed.Count(order => order.Kind == "Preventiva");
        var corrective = completed.Where(order => order.Kind == ClimateRecordedRepair.Corrective).ToArray();
        lines.AddRange(["", "Indicadores de manutenção", $"Período: {since:dd/MM/yyyy} a {today:dd/MM/yyyy}",
            $"Ordens concluídas: {completed.Length} · Preventivas: {preventive} · Corretivas: {corrective.Length}",
            $"Outras categorias ou sem classificação: {completed.Length - preventive - corrective.Length}",
            $"Equipamentos com rotina na vigência: {byEquipment.Count} de {equipment.Count}"]);
        lines.AddRange(["", "Histórico recente de corretivas"]);
        if (corrective.Length == 0) lines.Add("Nenhuma ordem corretiva concluída no período.");
        foreach (var order in corrective.Take(20))
            lines.Add($"{RecordCode.Format(order.Sequence, RecordCode.OrderPrefix)} · Concluída em {ClimateAgenda.LocalDay(order.Closed):dd/MM/yyyy}");
        if (corrective.Length > 20) lines.Add("Consulte o histórico do local para ver as demais corretivas.");

        var cost = input.IncludesCost ? await CostAsync(completed.Select(order => order.Id).ToArray(), since, today, ct) : null;
        if (cost is not null)
        {
            lines.AddRange(["", "Custo de manutenção do ciclo",
                $"{cost.From:dd/MM/yyyy} a {cost.To:dd/MM/yyyy} · {cost.ClosedOrders} OS concluída(s)",
                $"Custos registrados: {cost.Amount.ToString("C2", Pt)}"]);
            if (cost.UnpricedMaterials > 0) lines.Add($"Movimentações de peças sem custo cadastrado: {cost.UnpricedMaterials}.");
        }

        lines.AddRange(["", "Equipamentos e rotinas do local"]);
        foreach (var room in equipment.GroupBy(row => row.RoomId))
        {
            lines.AddRange(["", room.First().Room]);
            foreach (var asset in room)
            {
                lines.Add($"{asset.Code} · {asset.Manufacturer} {asset.Model} · {asset.Kind}");
                if (asset.ModelCode is not null) lines.Add($"Código do modelo: {asset.ModelCode}");
                if (asset.Serial.Length > 0) lines.Add($"Identificação: {asset.Serial}");
                if (!byEquipment.Contains(asset.Id)) lines.Add("Sem rotina ativa nesta vigência.");
                foreach (var routine in byEquipment[asset.Id]) ClimateSitePmocs.AddRoutine(lines, routine);
            }
        }
        lines.AddRange(["", "Assinatura da emissão", input.Signed ? $"Confirmada por {access.User.Name} com a sessão autenticada."
            : "Emitido sem assinatura registrada no Tonni."]);
        var activities = routines.Select(row => new ClimateSiteMaintenanceActivity(row.EquipmentId, row.Name,
            ClimateSitePmocs.RoutineFrequency(row))).ToArray();
        if (pending.Count != 0) return (new(equipment, activities, lines, pending, null), null, null);
        var identity = await ClimateCompanyIdentity.ForDocumentAsync(db, access.CompanyId, ct);
        var snapshot = JsonSerializer.Serialize(new Snapshot(document, site, access.Unit.Company, access.Unit.Branch,
            equipment, routines, cost, access.User.Id, access.User.Name, lines, identity.Fingerprint), ClimateSitePmocs.Json);
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(snapshot)));
        return (new(equipment, activities, lines, [], digest), snapshot, identity.Brand);
    }

    private static ClimateSiteMaintenanceInput NormalizeNotes(ClimateSiteMaintenanceInput input) =>
        input with { Notes = CompanyService.Text(input.Notes, "Observações da capa", 700, false) };

    private async Task<CompletedOrder[]> CompletedOrdersAsync(ClimateSiteMaintenanceSite site, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var start = ClimateAgenda.StartOfLocalDay(from);
        var end = ClimateAgenda.StartOfLocalDay(to.AddDays(1));
        var recorded = Local(db.ClimateRecordedVisits).AsNoTracking();
        var scheduled = Local(db.ClimateVisits).AsNoTracking().Where(row => row.Cancelled == null);
        var runs = Local(db.ClimateRoutineRuns).AsNoTracking();
        var candidates = await (from order in Local(db.Orders).AsNoTracking()
                                join link in Local(db.ClimateOrderEquipment).AsNoTracking() on order.Id equals link.OrderId into links
                                from asset in links.DefaultIfEmpty()
                                join entry in Local(db.ClimateOrderOpenings).AsNoTracking() on order.Id equals entry.OrderId into openings
                                from opening in openings.DefaultIfEmpty()
                                where order.ClientUnitId == site.ClientId && order.Closed >= start && order.Closed < end
                                    && (asset != null || opening != null && opening.PlaceId == site.Id)
                                orderby order.Closed descending, order.SequenceNumber descending
                                select new
                                {
                                    order.Id, order.SequenceNumber, Closed = order.Closed!.Value,
                                    Snapshot = asset == null ? null : asset.Snapshot,
                                    Kind = recorded.Where(row => row.OrderId == order.Id).Select(row => row.Kind).FirstOrDefault()
                                        ?? (opening == null ? null : opening.Category)
                                        ?? scheduled.Where(row => row.OrderId == order.Id).OrderByDescending(row => row.Starts).ThenBy(row => row.Id)
                                            .Select(row => row.Kind).FirstOrDefault()
                                        ?? (runs.Any(run => run.OrderId == order.Id) ? "Preventiva" : null)
                                }).ToArrayAsync(ct);
        // O local gravado na ordem continua válido quando o equipamento é transferido.
        return candidates.Where(row => row.Snapshot is null ||
                JsonSerializer.Deserialize<ClimateEquipmentSnapshot>(row.Snapshot)?.PlaceId == site.Id)
            .Select(row => new CompletedOrder(row.Id, row.SequenceNumber, row.Closed, row.Kind)).DistinctBy(row => row.Id).ToArray();
    }

    private async Task<CycleCost> CostAsync(Guid[] orders, DateOnly from, DateOnly today, CancellationToken ct)
    {
        if (orders.Length == 0) return new(from, today, 0, 0, 0);
        var total = await Local(db.ClimateCostEntries).AsNoTracking()
            .Where(row => row.Archived == null && row.OrderId.HasValue && orders.Contains(row.OrderId.Value))
            .SumAsync(row => (decimal?)row.Amount, ct) ?? 0m;
        var pieces = await Local(db.ClimateStockMovements).AsNoTracking()
            .Where(row => row.OrderId.HasValue && orders.Contains(row.OrderId.Value)
                && (row.Kind == ClimateInventory.Usage || row.Kind == "Saída avulsa" || row.ReturnOf != null))
            .Select(row => new { row.Quantity, row.UnitCost }).ToArrayAsync(ct);
        total += pieces.Sum(row => row.UnitCost.HasValue ? decimal.Round(-row.Quantity * row.UnitCost.Value, 2, MidpointRounding.AwayFromZero) : 0);
        return new(from, today, orders.Length, total, pieces.Count(row => !row.UnitCost.HasValue));
    }

    private async Task LogAsync(Guid operation, string action, CancellationToken ct)
    {
        audit.Log(operation, action);
        await db.SaveChangesAsync(ct);
    }

    private sealed record CompletedOrder(Guid Id, ushort Sequence, DateTimeOffset Closed, string? Kind);
    private sealed record CycleCost(DateOnly From, DateOnly To, int ClosedOrders, decimal Amount, int UnpricedMaterials);
    private sealed record Snapshot(ClimateSiteMaintenanceInput Document, ClimateSiteMaintenanceSite Site, string Company, string Branch,
        IReadOnlyList<ClimateSitePmocAsset> Equipment, ClimateSitePmocs.Routine[] Routines, CycleCost? Cost, Guid AuthorId, string Author,
        IReadOnlyList<string> Lines, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BrandFingerprint);
}
