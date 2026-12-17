using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPpeLotInput(string? Name, string? Approval, string? Batch, DateOnly? Expiry, int Version = 0, bool? IsPpe = null);
public sealed record SstPpeEntry(int Quantity, string? Note, int Version, Guid Operation);
public sealed record SstPpeDeliveryInput(Guid? Worker, Guid? Lot, int Quantity, DateOnly? Day, DateOnly? Replacement,
    bool Confirm, string? Receiver, int Version = 0, Guid? Operation = null, Guid? Exchange = null, int ExchangeVersion = 0, bool ReturnOld = false, Guid? Project = null);
public sealed record SstPpeClose(int Version, string? Reason, bool ReturnToStock);
public sealed record SstPpeFilter(Guid? Establishment = null, Guid? Worker = null, string? Search = null,
    string? Approval = null, string? Equipment = null, string? Registration = null, string? Status = null,
    DateOnly? From = null, DateOnly? To = null, Guid? Group = null, bool Due = false, Guid? ThirdParty = null);
public sealed record SstPpeSummary(int Pending, int InUse, int Due, int Closed);
public sealed record SstPpeLotDetail(SstPpeLot Record, IReadOnlyList<SstPpeMovement> Movements)
{
    public IReadOnlyDictionary<Guid, SstPpeReceiptOrigin> ReceiptOrigins { get; init; } = new Dictionary<Guid, SstPpeReceiptOrigin>();
}
public readonly record struct SstPpeInactivity(bool EmployersAndSites, bool Workers);
public sealed record SstPpeSheet(Guid? Establishment, Guid[] Workers, bool All, SstPpeInactivity Inactivity, DateOnly? From, DateOnly? To, string? Material = null,
    Guid? Project = null, bool OtherProjects = false);

public sealed partial class SstPpe(TonniDb db, SstStructure structure, Access access, AccessService audit)
{
    public const string Pending = "Aguardando confirmação";
    public const string InUse = "Com o trabalhador";
    public const string Returned = "Baixada";
    public const string Replaced = "Trocada";
    public const string Canceled = "Cancelada";
    public const string Closed = "Encerradas";
    public const string LotPrefix = "EP";
    public const string DeliveryPrefix = "EE";
    public const int PageSize = 25;
    public const string AllMaterials = "todos";
    public const string PpeMaterials = "epi";
    public const string OtherMaterials = "outros";
    private const int MaxBalance = 1_000_000;
    public static IReadOnlyList<string> Statuses { get; } = [Pending, InUse, Returned, Replaced, Canceled];
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, SaoPaulo).DateTime);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public bool Administrator => access.Unit.Administrator;
    public bool CanReport => access.Unit.Can(Permission.Reports);
    public void Require() => structure.Require();
    public void RequireAdmin() { Require(); access.RequireAdmin(); }
    public void RequireReport() { Require(); access.Require(Permission.Reports); }
    public bool CanManage(SstPpeDelivery row) => Administrator || row.AuthorId == access.User.Id;
    public bool MayEdit(SstPpeDelivery row) => row.Status == Pending && CanManage(row);

    public static bool? MaterialIsPpe(string? material) => material switch
    {
        null or "" or AllMaterials => null,
        PpeMaterials => true,
        OtherMaterials => false,
        _ => throw new InvalidData("Selecione Todos, Apenas EPI ou Apenas Outros.")
    };

    public static string MaterialName(bool isPpe) => isPpe ? "EPI" : "Outro material";
    public static string ApprovalLabel(string? approval) => string.IsNullOrEmpty(approval) ? "Sem CA" : $"CA {approval}";

    public async Task<IReadOnlyList<SstPpeLot>> LotsAsync(string? search, bool archived, int page, CancellationToken ct, string? material = null)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var rows = Local(db.SstPpeLots).AsNoTracking().Where(row => row.Active != archived);
        if (MaterialIsPpe(material) is bool isPpe) rows = rows.Where(row => row.IsPpe == isPpe);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, LotPrefix);
            rows = code.HasValue ? rows.Where(row => row.Number == code) : rows.Where(row =>
                row.Name.Contains(term) || row.Approval.Contains(term) || row.Batch.Contains(term));
        }
        return await rows.OrderBy(row => row.Name).ThenBy(row => row.Number).Skip(Offset(page)).Take(PageSize).ToArrayAsync(ct);
    }

    public async Task<SstPpeLotDetail> LotAsync(Guid id, CancellationToken ct)
    {
        Require();
        var lot = await Local(db.SstPpeLots).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var moves = await Local(db.SstPpeMovements).AsNoTracking().Where(row => row.LotId == id)
            .OrderByDescending(row => row.Created).ThenByDescending(row => row.Id).Take(100).ToArrayAsync(ct);
        return MayManagePurchases && moves.Length > 0 ? new(lot, moves) { ReceiptOrigins = await LotReceiptOriginsAsync(id, moves, ct) } : new(lot, moves);
    }

    public async Task<IReadOnlyList<SstChoice>> LotChoicesAsync(Guid? current, CancellationToken ct)
    {
        Require();
        var today = Today;
        var lots = await Local(db.SstPpeLots).AsNoTracking()
            .Where(row => (row.Active && (row.Expiry == null || row.Expiry >= today)) || row.Id == current)
            .OrderBy(row => row.Name).ThenBy(row => row.Number).ToArrayAsync(ct);
        return lots.Select(row => new SstChoice(row.Id,
            $"{RecordCode.Format(row.Number, LotPrefix)} · {row.Name} · {MaterialName(row.IsPpe)} · {ApprovalLabel(row.Approval)} · lote {row.Batch} · {row.Balance} em estoque")).ToArray();
    }

    public async Task<Guid> SaveLotAsync(Guid? id, SstPpeLotInput input, CancellationToken ct)
    {
        RequireAdmin();
        await LockAsync(ct);
        var name = CompanyService.Text(input.Name, "Equipamento ou material", 120);
        var approval = CompanyService.Text(input.Approval, "CA", 20, false);
        var batch = CompanyService.Text(input.Batch, "Lote", 60);
        CheckPeriod(input.Expiry, null);
        var row = id.HasValue ? await FindLotAsync(id.Value, ct) : new SstPpeLot { CompanyId = Company, BranchId = Branch };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure o lote antes de editar.");
        if (approval.Length > 0 && input.IsPpe == false)
            throw new InvalidData("Informe a classificação EPI para um item com CA.");
        if (await Local(db.SstPpeLots).AnyAsync(lot => lot.Id != row.Id && lot.Name == name && lot.Approval == approval && lot.Batch == batch, ct))
            throw new InvalidData("Já existe um lote com este equipamento, CA e identificação.");
        if (id.HasValue && (row.Name != name || row.Approval != approval || row.Batch != batch)
            && (await Local(db.SstPpeMovements).AnyAsync(item => item.LotId == row.Id, ct)
                || await Local(db.SstPpeDeliveries).AnyAsync(item => item.LotId == row.Id, ct)))
            throw new InvalidData("O lote já tem histórico. Cadastre outro lote para alterar a identificação.");
        row.Name = name;
        row.Approval = approval;
        row.IsPpe = approval.Length > 0 || (input.IsPpe ?? (id.HasValue && row.IsPpe));
        row.Batch = batch;
        row.Expiry = input.Expiry;
        if (id.HasValue) row.Version++;
        else
        {
            row.Number = await NextAsync(Local(db.SstPpeLots).Select(lot => (int?)lot.Number), ct);
            db.SstPpeLots.Add(row);
        }
        await AuditAsync(row.Id, id.HasValue ? "sst.epi_lote_editar" : "sst.epi_lote_registrar", ct);
        return row.Id;
    }

    public async Task SetLotActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        RequireAdmin();
        await LockAsync(ct);
        var row = await FindLotAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (!active && (row.Balance != 0 || await Local(db.SstPpeDeliveries).AnyAsync(item => item.LotId == id && item.Status == Pending, ct)))
            throw new InvalidData("Zere o saldo e resolva as entregas pendentes antes de arquivar.");
        row.Active = active;
        row.Version++;
        await AuditAsync(row.Id, active ? "sst.epi_lote_restaurar" : "sst.epi_lote_arquivar", ct);
    }

    public async Task MoveStockAsync(Guid id, SstPpeEntry input, CancellationToken ct)
    {
        RequireAdmin();
        await LockAsync(ct);
        var row = await FindLotAsync(id, ct);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o movimento de estoque.");
        if (await Local(db.SstPpeMovements).AnyAsync(item => item.LotId == id && item.OperationId == input.Operation && item.DeliveryId == null, ct))
            return;
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (input.Quantity is 0 or < -9999 or > 9999) throw new InvalidData("Informe entre 1 e 9.999 unidades para entrada ou ajuste.");
        if (input.Quantity > 0) EnsureValid(row, Today);
        var reason = CompanyService.Text(input.Note, "Motivo ou referência", 400);
        Move(row, null, input.Quantity > 0 ? "Entrada" : "Ajuste de saída", input.Quantity, reason, input.Operation);
        await AuditAsync(row.Id, "sst.epi_estoque_movimentar", ct);
    }

    public async Task<IReadOnlyList<SstPpeDelivery>> ListAsync(SstPpeFilter filter, int page, CancellationToken ct)
    {
        Require();
        var result = await Filtered(filter).OrderByDescending(row => row.DeliveredOn).ThenByDescending(row => row.Number)
            .Skip(Offset(page)).Take(PageSize).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.epi_entrega_listar", ct);
        return result;
    }

    public async Task<SstPpeDelivery> DeliveryAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Local(db.SstPpeDeliveries).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        await AuditAsync(row.Id, "sst.epi_entrega_consultar", ct);
        return row;
    }

    public async Task<Guid> SaveDeliveryAsync(Guid? id, SstPpeDeliveryInput input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var operation = input.Operation.GetValueOrDefault();
        if (!id.HasValue && operation != Guid.Empty)
        {
            var previous = await Local(db.SstPpeDeliveries).SingleOrDefaultAsync(row => row.OperationId == operation, ct);
            if (previous is not null)
            {
                if (!Administrator && previous.AuthorId != access.User.Id) throw new MissingRecord();
                if (input.Project.HasValue && previous.ProjectId != (input.Project == Guid.Empty ? null : input.Project))
                    throw new ConcurrentEdit("Esta operação já foi usada com outro vínculo de projeto.");
                return previous.Id;
            }
        }
        var row = id.HasValue ? await FindDeliveryAsync(id.Value, ct) : new SstPpeDelivery
        {
            CompanyId = Company, BranchId = Branch, OperationId = operation == Guid.Empty ? Guid.NewGuid() : operation,
            AuthorId = access.User.Id, Author = Author()
        };
        if (id.HasValue)
        {
            if (!CanManage(row)) throw new AccessDenied();
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (!MayEdit(row)) throw new InvalidData("Apenas entregas sem confirmação podem ser editadas.");
            if (input.Exchange.HasValue) throw new InvalidData("Abra uma nova entrega para registrar a troca.");
        }
        var today = Today;
        if (input.Day is not DateOnly day || day.Year < 1000 || day > today)
            throw new InvalidData("Informe uma data de entrega válida até hoje.");
        if (input.Quantity is < 1 or > 9999) throw new InvalidData("Informe uma quantidade entre 1 e 9.999 unidades.");
        if (input.Replacement < day) throw new InvalidData("A validade ou previsão de troca deve ser igual ou posterior à entrega.");
        var lot = await FindLotAsync(input.Lot ?? Guid.Empty, ct);
        EnsureValid(lot, input.Confirm ? today : day);
        if (input.Replacement.HasValue && lot.Expiry.HasValue && input.Replacement > lot.Expiry)
            throw new InvalidData("A validade ou previsão de troca ultrapassa a validade do lote.");
        var worker = await structure.GetAsync(SstStructure.Workers, input.Worker ?? Guid.Empty, ct);
        if (!worker.Active) throw new InvalidData("Selecione um trabalhador ativo.");
        var establishment = await structure.ActiveEstablishmentAsync(worker.Form.Parent, ct);
        SstPpeDelivery? old = null;
        if (input.Exchange is Guid exchange)
        {
            access.RequireAdmin();
            if (!input.Confirm) throw new InvalidData("Confirme o recebimento do equipamento de substituição.");
            old = await FindDeliveryAsync(exchange, ct);
            if (old.Version != input.ExchangeVersion) throw new ConcurrentEdit();
            if (old.Status != InUse || old.WorkerId != worker.Id || old.Quantity != input.Quantity || old.DeliveredOn > day)
                throw new InvalidData("Troque uma entrega em uso para o mesmo trabalhador e com a mesma quantidade.");
        }
        var receiver = input.Confirm ? CompanyService.Text(input.Receiver, "Pessoa que recebeu", 150) : null;
        var project = await DeliveryProjectAsync(input.Project ?? row.ProjectId ?? old?.ProjectId, establishment, worker.Id, day,
            id.HasValue ? row : null, ct);
        FillDelivery(row, worker, establishment, lot, input.Quantity, day, input.Replacement, project);
        if (id.HasValue) row.Version++;
        else
        {
            row.Number = await NextAsync(Local(db.SstPpeDeliveries).Select(item => (int?)item.Number), ct);
            row.ExchangeOfId = old?.Id;
            db.SstPpeDeliveries.Add(row);
        }
        if (receiver is not null)
        {
            if (old is not null)
            {
                await CloseInUseAsync(old, input.ReturnOld, Replaced, $"Troca pela entrega {RecordCode.Format(row.Number, DeliveryPrefix)}", ct);
                audit.Log(old.Id, "sst.epi_entrega_trocar");
            }
            ConfirmDelivery(row, lot, receiver, DateTimeOffset.UtcNow, "");
        }
        await AuditAsync(row.Id, input.Confirm ? "sst.epi_entrega_confirmar" : id.HasValue ? "sst.epi_entrega_editar" : "sst.epi_entrega_registrar", ct);
        return row.Id;
    }

    private static void FillDelivery(SstPpeDelivery row, SstStructureRow worker, SstEstablishment establishment, SstPpeLot lot,
        int quantity, DateOnly day, DateOnly? replacement, SstPpeProjectLink? project)
    {
        row.WorkerId = worker.Id;
        row.Worker = worker.Title;
        row.Registration = worker.Form.Code ?? "";
        row.EstablishmentId = establishment.Id;
        row.Establishment = establishment.Name;
        row.ProjectId = project?.Id;
        row.ProjectLabel = project?.Label;
        row.ThirdPartyId = worker.Form.ThirdPartyId;
        row.ThirdPartyName = worker.ThirdPartyName;
        row.LotId = lot.Id;
        row.Equipment = lot.Name;
        row.IsPpe = lot.IsPpe;
        row.Approval = lot.Approval;
        row.Batch = lot.Batch;
        row.Quantity = quantity;
        row.DeliveredOn = day;
        row.ReplacementOn = replacement ?? lot.Expiry;
    }

    private void ConfirmDelivery(SstPpeDelivery row, SstPpeLot lot, string receiver, DateTimeOffset confirmed, string note)
    {
        row.ReceivedBy = receiver;
        row.ConfirmedAt = confirmed;
        row.ConfirmedBy = Author();
        row.Status = InUse;
        Move(lot, row.Id, "Entrega", -row.Quantity, note, Guid.NewGuid());
    }

    public async Task CloseAsync(Guid id, SstPpeClose input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindDeliveryAsync(id, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        var reason = CompanyService.Text(input.Reason, "Motivo", 400);
        if (row.Status == Pending && MayEdit(row))
        {
            if (input.ReturnToStock) throw new InvalidData("A entrega pendente ainda não movimentou o estoque.");
            Close(row, Canceled, reason, false);
        }
        else
        {
            access.RequireAdmin();
            if (row.Status != InUse) throw new InvalidData("A entrega já foi encerrada.");
            await CloseInUseAsync(row, input.ReturnToStock, Returned, reason, ct);
        }
        await AuditAsync(row.Id, "sst.epi_entrega_encerrar", ct);
    }

    public async Task<SstPpeSummary> SummaryAsync(SstPpeFilter filter, CancellationToken ct)
    {
        RequireReport();
        var today = Today;
        var counts = await Filtered(filter).GroupBy(_ => 1).Select(rows => new SstPpeSummary(
            rows.Count(row => row.Status == Pending), rows.Count(row => row.Status == InUse),
            rows.Count(row => row.Status == InUse && row.ReplacementOn <= today),
            rows.Count(row => row.Status == Returned || row.Status == Replaced || row.Status == Canceled))).SingleOrDefaultAsync(ct);
        await AuditAsync(Branch, "sst.epi_painel", ct);
        return counts ?? new(0, 0, 0, 0);
    }

    public async Task<IReadOnlyList<SstChoice>> SheetWorkersAsync(SstPpeInactivity inactivity, CancellationToken ct, Guid? project = null, Guid? site = null)
    {
        RequireReport();
        var eligible = EligibleDeliveries(inactivity);
        var scope = await SheetProjectAsync(project, site, inactivity.EmployersAndSites, ct);
        var workers = scope is not null || site.HasValue ? SheetWorkforce(scope, site, inactivity)
            : Local(db.Catalog).AsNoTracking().Where(item => eligible.Any(row => row.WorkerId == item.Id));
        return await workers.OrderBy(item => item.Name).Select(item => new SstChoice(item.Id, item.Code + " · " + item.Name)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<SstPpeDelivery>> SheetRowsAsync(SstPpeSheet scope, bool download, CancellationToken ct) =>
        await SheetRowsAsync(scope, await ResolveSheetAsync(scope, ct), download, ct);

    internal async Task<IReadOnlyList<SstPpeDelivery>> SheetRowsAsync(SstPpeSheet scope, SstPpeSheetSelection selection, bool download, CancellationToken ct)
    {
        RequireReport();
        var rows = EligibleDeliveries(scope.Inactivity, selection.IncludeTransferred).Where(row => row.DeliveredOn >= scope.From && row.DeliveredOn <= scope.To);
        if (MaterialIsPpe(scope.Material) is bool isPpe) rows = rows.Where(row => row.IsPpe == isPpe);
        if (selection.Site.HasValue) rows = rows.Where(row => row.EstablishmentId == selection.Site);
        if (selection.Project.HasValue) rows = rows.Where(row => row.ProjectId == selection.Project);
        if (selection.Workers is { } workers) rows = rows.Where(row => workers.Contains(row.WorkerId));
        var result = await rows.OrderBy(row => row.Worker).ThenBy(row => row.DeliveredOn).ThenBy(row => row.Number).Take(1001).ToArrayAsync(ct);
        if (result.Length > 1000) throw new InvalidData("Reduza o período ou o número de trabalhadores.");
        await AuditAsync(Branch, download ? "sst.epi_ficha_exportar" : "sst.epi_ficha_consultar", ct);
        return result;
    }

    public const int SheetWorkerLimit = 80;

    internal static void ValidateSheetScope(SstPpeSheet scope)
    {
        if (scope.From is null || scope.To is null) throw new InvalidData("Informe as duas datas da ficha.");
        CheckPeriod(scope.From, scope.To);
        if (scope.OtherProjects && !scope.Project.HasValue && !scope.Establishment.HasValue)
            throw new InvalidData("Selecione o projeto ou estabelecimento de origem para incluir outros vínculos.");
        if (scope.Workers.Length > SheetWorkerLimit || (scope.All ? !scope.Establishment.HasValue && !scope.Project.HasValue : scope.Workers.Length == 0))
            throw new InvalidData($"Selecione até {SheetWorkerLimit} trabalhadores ou um projeto ou estabelecimento para emitir todas as fichas.");
    }

    public async Task<SstPreventionFile> ReceiptAsync(Guid id, CancellationToken ct)
    {
        RequireReport();
        var row = await DeliveryAsync(id, ct);
        if (row.ConfirmedAt is null) throw new InvalidData("Confirme o recebimento antes de emitir a ficha.");
        await AuditAsync(row.Id, "sst.epi_ficha_exportar", ct);
        return SheetPdf([row], $"{RecordCode.Format(row.Number, DeliveryPrefix)}.pdf");
    }

    public static SstPreventionFile SheetPdf(IReadOnlyList<SstPpeDelivery> rows, string name = "fichas-epi.pdf") => SheetPdf(rows, name, [], []);

    internal static SstPreventionFile SheetPdf(IReadOnlyList<SstPpeDelivery> rows, string name, IReadOnlyList<SstPpeOriginal> historical,
        IReadOnlyList<SstPpeProtocolFile> protocols)
    {
        var lines = new List<string>();
        foreach (var row in rows)
        {
            lines.AddRange([$"{RecordCode.Format(row.Number, DeliveryPrefix)} · {row.Worker} · matrícula {row.Registration}",
                $"Estabelecimento: {row.Establishment}", $"{row.Equipment} · {MaterialName(row.IsPpe)} · {ApprovalLabel(row.Approval)} · lote {row.Batch} · {row.Quantity} unidades",
                $"Entrega: {row.DeliveredOn:dd/MM/yyyy} · validade ou troca: {row.ReplacementOn:dd/MM/yyyy} · {row.Status}",
                $"Recebimento registrado para {row.ReceivedBy} por {row.ConfirmedBy} em {TimeZoneInfo.ConvertTime(row.ConfirmedAt!.Value, SaoPaulo):dd/MM/yyyy HH:mm}"]);
            if (row.ProjectLabel is not null) lines.Add($"Projeto na entrega: {row.ProjectLabel}");
            if (row.ThirdPartyName is not null) lines.Add($"Prestador na entrega: {row.ThirdPartyName}");
            if (row.ClosedAt.HasValue) lines.Add($"Encerramento por {row.ClosedBy}: {row.CloseNote}");
            lines.Add("");
        }
        if (lines.Count == 0) lines.Add(historical.Count == 0 ? "Nenhuma entrega confirmada no período." : "Nenhuma entrega registrada no Tonni no período.");
        if (historical.Count > 0)
        {
            lines.AddRange(["", "Fichas retroativas anexadas", "Abra o painel de anexos no leitor de PDF para acessar os originais.", ""]);
            foreach (var item in historical)
            {
                var row = item.Row;
                var period = row.From == row.To ? $"Data da ficha: {row.From:dd/MM/yyyy}" : $"Período: {row.From:dd/MM/yyyy} a {row.To:dd/MM/yyyy}";
                lines.AddRange([$"{row.Code} · {row.Title}", $"Trabalhador: {row.Worker}", $"Estabelecimento: {row.Establishment}", period, row.FileName, ""]);
            }
        }
        if (protocols.Count > 0)
        {
            lines.AddRange(["", "Protocolos de assinatura anexados", ""]);
            foreach (var item in protocols)
            {
                var protocol = item.Protocol;
                var signed = TimeZoneInfo.ConvertTime(protocol.SignedAt, SaoPaulo);
                lines.AddRange([$"{protocol.Code} · {protocol.Signer}", $"Assinada em {signed:dd/MM/yyyy HH:mm:ss} (Brasília)", item.File.Name, ""]);
            }
        }
        return new(PdfReport.Create("Ficha de entrega de EPI", lines, [.. historical.Select(item => item.File), .. protocols.Select(item => item.File)]), name);
    }

    private IQueryable<SstPpeDelivery> EligibleDeliveries(SstPpeInactivity inactivity, bool includeTransferred = false)
    {
        var rows = Local(db.SstPpeDeliveries).AsNoTracking().Where(row => row.ConfirmedAt != null);
        if (!inactivity.Workers)
            rows = rows.Where(row => Local(db.Catalog).Any(item => item.Id == row.WorkerId && item.Active)
                || includeTransferred && Local(db.SstWorkerTransferItems).Any(item => item.SourceWorkerId == row.WorkerId));
        if (!inactivity.EmployersAndSites)
            rows = rows.Where(row => Local(db.SstEstablishments).Any(site => site.Id == row.EstablishmentId && site.Active
                && Local(db.ClientUnits).Any(unit => unit.Id == site.ClientUnitId && unit.Active)));
        return rows;
    }

    private IQueryable<SstPpeDelivery> Filtered(SstPpeFilter filter)
    {
        CheckPeriod(filter.From, filter.To);
        var rows = Local(db.SstPpeDeliveries).AsNoTracking();
        if (filter.Worker.HasValue) rows = rows.Where(row => row.WorkerId == filter.Worker);
        if (filter.Establishment.HasValue) rows = rows.Where(row => row.EstablishmentId == filter.Establishment);
        if (filter.ThirdParty.HasValue) rows = rows.Where(row => row.ThirdPartyId == filter.ThirdParty);
        if (filter.Group.HasValue) rows = rows.Where(row => Local(db.SstGroupWorkers).Any(link => link.WorkerId == row.WorkerId && link.GroupId == filter.Group));
        if (filter.From.HasValue) rows = rows.Where(row => row.DeliveredOn >= filter.From);
        if (filter.To.HasValue) rows = rows.Where(row => row.DeliveredOn <= filter.To);
        if (filter.Status == Closed) rows = rows.Where(row => row.Status == Returned || row.Status == Replaced || row.Status == Canceled);
        else if (!string.IsNullOrWhiteSpace(filter.Status)) rows = rows.Where(row => row.Status == filter.Status);
        if (!string.IsNullOrWhiteSpace(filter.Approval)) rows = rows.Where(row => row.Approval.Contains(filter.Approval));
        if (!string.IsNullOrWhiteSpace(filter.Equipment)) rows = rows.Where(row => row.Equipment.Contains(filter.Equipment));
        if (!string.IsNullOrWhiteSpace(filter.Registration)) rows = rows.Where(row => row.Registration.Contains(filter.Registration));
        if (filter.Due)
        {
            var today = Today;
            rows = rows.Where(row => row.Status == InUse && row.ReplacementOn <= today);
        }
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length == 0) return rows;
        var code = RecordCode.Parse(term, DeliveryPrefix);
        return code.HasValue ? rows.Where(row => row.Number == code) : rows.Where(row => row.Worker.Contains(term)
            || row.Registration.Contains(term) || row.Equipment.Contains(term) || row.Batch.Contains(term));
    }

    private SstPpeMovement Move(SstPpeLot row, Guid? delivery, string kind, int quantity, string note, Guid operation)
    {
        if (!row.Active) throw new InvalidData("O lote está arquivado.");
        var balance = row.Balance + quantity;
        if (balance < 0) throw new InvalidData("Saldo insuficiente para o movimento.");
        if (balance > MaxBalance) throw new InvalidData("O movimento excede o saldo máximo do lote.");
        row.Balance = balance;
        row.Version++;
        var movement = new SstPpeMovement { CompanyId = Company, BranchId = Branch, LotId = row.Id, DeliveryId = delivery,
            Kind = kind, Quantity = quantity, BalanceAfter = balance, Note = note, Author = Author(), Created = DateTimeOffset.UtcNow, OperationId = operation };
        db.SstPpeMovements.Add(movement);
        return movement;
    }

    private async Task CloseInUseAsync(SstPpeDelivery row, bool returnToStock, string status, string reason, CancellationToken ct)
    {
        if (returnToStock)
        {
            var lot = await FindLotAsync(row.LotId, ct);
            EnsureValid(lot, Today);
            Move(lot, row.Id, "Devolução", row.Quantity, reason, Guid.NewGuid());
        }
        Close(row, status, reason, returnToStock);
    }

    private void Close(SstPpeDelivery row, string status, string reason, bool returned)
    {
        row.Status = status;
        row.CloseNote = reason;
        row.ReturnedToStock = returned;
        row.ClosedAt = DateTimeOffset.UtcNow;
        row.ClosedBy = Author();
        row.Version++;
    }

    private static void EnsureValid(SstPpeLot lot, DateOnly on)
    {
        if (!lot.Active || lot.Expiry < on) throw new InvalidData("Selecione um lote ativo e dentro da validade.");
    }

    private static void CheckPeriod(DateOnly? from, DateOnly? to)
    {
        if (from is { Year: < 1000 } || to is { Year: < 1000 } || from > to) throw new InvalidData("Confira as datas informadas.");
    }

    private static async Task<ushort> NextAsync(IQueryable<int?> sequence, CancellationToken ct)
    {
        var next = (await sequence.MaxAsync(ct) ?? 0) + 1;
        return next <= ushort.MaxValue ? (ushort)next : throw new InvalidData("A sequência de códigos foi esgotada.");
    }

    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;
    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord => set.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private async Task<SstPpeLot> FindLotAsync(Guid id, CancellationToken ct) =>
        await Local(db.SstPpeLots).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private async Task<SstPpeDelivery> FindDeliveryAsync(Guid id, CancellationToken ct) =>
        await Local(db.SstPpeDeliveries).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private string Author() => access.User.Name[..Math.Min(150, access.User.Name.Length)];
    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }
    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
