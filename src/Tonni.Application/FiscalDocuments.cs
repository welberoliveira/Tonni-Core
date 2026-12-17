using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record FiscalInput(Guid Operation, string? Kind, string? Source, string? Environment, int Version = 0, string? Fingerprint = null,
    string? ServiceCode = null, string? ServiceDescription = null);
// ClimateService is the original serialized property name used in fiscal revisions and the API.
public sealed record FiscalSnapshot(string Kind, string Environment, string Company, string Branch, string City, string? CompanyTaxId, FiscalItem Item,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NfseService? ClimateService = null);
public sealed record FiscalPreview(FiscalSnapshot Snapshot, string Fingerprint);
public sealed record FiscalRow(Guid Id, string Code, string Kind, string Environment, string SourceCode, string Client,
    decimal Total, string Status, DateTimeOffset Created, int Version, bool Archived,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SubmissionStatus = null);
public sealed record FiscalPage(IReadOnlyList<FiscalRow> Items, bool More);
public sealed record FiscalReturn(int Number, string Status, string Message, string Author, DateTimeOffset Created);
public sealed record FiscalDetail(FiscalRow Header, FiscalSnapshot Snapshot, string? ArchiveReason,
    IReadOnlyList<FiscalReturn> Attempts, bool More);

public sealed partial class FiscalDocuments(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Title = "Documentos fiscais";
    public const string Prefix = "DF";
    public const string Sandbox = "Homologação";
    public const string Production = "Produção";
    public const string Draft = "Rascunho";
    public const string Checked = "Conferido no teste";
    public const string Rejected = "Rejeitado no teste";
    public const string Archived = "Arquivado";
    public static IReadOnlyList<string> Environments { get; } = [Sandbox, Production];
    public static IReadOnlyList<string> Statuses { get; } = [Draft, Checked, Rejected, Archived];
    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Finance) && unit.Can(Permission.Operations);
    public static bool Supports(string? slug) => slug is "agua-e-gas" or "extintores" or "climatizacao";

    private const int PageSize = 25;
    public bool IsWorkshop => product.Slug == "extintores";
    public bool IsClimate => product.Slug == "climatizacao";
    public bool MayIssue => Allowed(ClimatePermissions.FiscalIssue);
    public bool MayConfigure => Allowed(ClimatePermissions.FiscalConfigure);

    private bool Allowed(string action) => IsClimate ? ClimatePermissions.CanFiscal(access.Unit, action) : CanManage(access.Unit);
    private IQueryable<FiscalDraft> Drafts => Local(db.FiscalDrafts);
    private IQueryable<FiscalAttempt> Attempts => Local(db.FiscalAttempts);
    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord =>
        set.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public void Require() => Require(ClimatePermissions.FiscalRead);
    public void RequireIssue() => Require(ClimatePermissions.FiscalIssue);
    private void RequireConfiguration() => Require(ClimatePermissions.FiscalConfigure);

    private void Require(string action)
    {
        if (!Supports(product.Slug)) throw new MissingRecord();
        if (!Allowed(action)) throw new AccessDenied();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    internal static string AuditPrefix(string slug) => slug switch { "extintores" => "oficina", "climatizacao" => "clima", _ => "agua" };
    private string Action(string suffix) => AuditPrefix(product.Slug) + ".fiscal_" + suffix;
    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;

    public async Task<FiscalPage> ListAsync(string? query, string? environment, string? status, int page, CancellationToken ct)
    {
        Require();
        var rows = Drafts.AsNoTracking();
        var term = CompanyService.Text(query, "Busca", 100, false);
        if (term.Length > 0)
        {
            var sequence = RecordCode.Parse(term, Prefix).GetValueOrDefault();
            rows = rows.Where(row => row.SequenceNumber == sequence || row.SourceCode.Contains(term) || row.Client.Contains(term));
        }
        if (!string.IsNullOrEmpty(environment)) rows = rows.Where(row => row.Environment == EnvironmentName(environment));
        rows = status switch
        {
            Archived => rows.Where(row => row.ArchivedAt != null),
            Draft or Checked or Rejected => rows.Where(row => row.ArchivedAt == null && row.Status == status),
            null or "" => rows,
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        var items = await rows.OrderByDescending(row => row.SequenceNumber).Skip(Offset(page)).Take(PageSize + 1).ToListAsync(ct);
        var headers = items.Take(PageSize).Select(Header).ToArray();
        if (IsClimate && headers.Length != 0)
        {
            var ids = headers.Select(row => row.Id).ToArray();
            var transmissions = await Local(db.NfseSubmissions).AsNoTracking().Where(row => ids.Contains(row.DraftId))
                .OrderByDescending(row => row.Status == Nfse.Authorized).ThenByDescending(row => row.Created).ThenBy(row => row.Id)
                .Select(row => new { row.DraftId, row.Status }).ToArrayAsync(ct);
            var latest = transmissions.GroupBy(row => row.DraftId).ToDictionary(group => group.Key, group => group.First().Status);
            headers = headers.Select(row => row.Archived ? row : row with { SubmissionStatus = latest.GetValueOrDefault(row.Id) }).ToArray();
        }
        audit.Log(Guid.Empty, Action("lista"));
        await db.SaveChangesAsync(ct);
        return new(headers, items.Count > PageSize);
    }

    public async Task<FiscalDetail> GetAsync(Guid id, int page, CancellationToken ct)
    {
        Require();
        var row = await FindAsync(id, false, ct);
        var attempts = await Attempts.AsNoTracking().Where(item => item.DraftId == id).OrderByDescending(item => item.Number)
            .Skip(Offset(page)).Take(PageSize + 1).ToListAsync(ct);
        audit.Log(id, Action("consultar"));
        await db.SaveChangesAsync(ct);
        return new(Header(row), Read(row.Snapshot), row.ArchiveReason, attempts.Take(PageSize).Select(Return).ToArray(), attempts.Count > PageSize);
    }

    public async Task<FiscalPreview> PreviewAsync(Guid? id, FiscalInput input, CancellationToken ct)
    {
        RequireIssue();
        var draft = id.HasValue ? await FindAsync(id.Value, false, ct) : null;
        if (draft is not null) await CheckEditAsync(draft, input, ct);
        var preview = await PrepareAsync(input, ct);
        if (IsWorkshop || IsClimate || preview.Snapshot.ClimateService is not null)
        {
            audit.Log(id ?? Guid.Empty, Action("prever"));
            await db.SaveChangesAsync(ct);
        }
        return preview;
    }

    public async Task<Guid> SaveAsync(Guid? id, FiscalInput input, CancellationToken ct)
    {
        RequireIssue();
        await LockAsync(ct);
        if (input.Operation == Guid.Empty || string.IsNullOrWhiteSpace(input.Fingerprint))
            throw new InvalidData("Confira a prévia antes de salvar.");
        var stamp = AccessService.Hash(UsesServiceDetails(input)
            ? JsonSerializer.Serialize(new { input.Kind, input.Source, input.Environment, input.Fingerprint, input.ServiceCode, input.ServiceDescription })
            : JsonSerializer.Serialize(new { input.Kind, input.Source, input.Environment, input.Fingerprint }));
        if (!id.HasValue)
        {
            var repeated = await Drafts.AsNoTracking().SingleOrDefaultAsync(row => row.CreatedBy == access.User.Id && row.Operation == input.Operation, ct);
            if (repeated is not null)
            {
                if (repeated.CreateFingerprint != stamp)
                    throw new ConcurrentEdit("Identificador já usado em outra preparação fiscal.");
                return repeated.Id;
            }
        }
        var draft = id.HasValue ? await FindAsync(id.Value, true, ct) : new FiscalDraft { CompanyId = access.CompanyId,
            BranchId = access.BranchId, CreatedBy = access.User.Id, Created = DateTimeOffset.UtcNow, Operation = input.Operation,
            CreateFingerprint = stamp };
        if (id.HasValue) await CheckEditAsync(draft, input, ct);
        var preview = await PrepareAsync(input, ct);
        if (preview.Fingerprint != input.Fingerprint) throw new ConcurrentEdit("A operação mudou. Gere uma nova prévia.");
        var snapshot = preview.Snapshot;
        if (!TryKey(snapshot.Item.Source, out var source, out var sourceId)) throw new InvalidData("Identifique a operação de origem.");
        draft.OrderId = source == OrderSource ? sourceId : null;
        draft.SaleId = source == SaleSource ? sourceId : null;
        draft.ReceivableId = IsClimate ? snapshot.Item.ClimateBillId : source is SupplySource or BillingSource ? sourceId : null;
        if (await Drafts.AnyAsync(row => row.Id != draft.Id && row.Environment == snapshot.Environment
                && (draft.OrderId != null && row.OrderId == draft.OrderId || draft.SaleId != null && row.SaleId == draft.SaleId
                    && (!IsWorkshop || row.Kind == snapshot.Kind)
                || draft.ReceivableId != null && row.ReceivableId == draft.ReceivableId), ct))
            throw new ConcurrentEdit("Já existe um documento desta origem no ambiente escolhido. Consulte a carteira fiscal.");
        draft.Kind = snapshot.Kind;
        draft.Environment = snapshot.Environment;
        draft.SourceCode = snapshot.Item.SourceCode;
        draft.Client = snapshot.Item.Client;
        draft.Total = snapshot.Item.Total;
        draft.Snapshot = JsonSerializer.Serialize(snapshot);
        draft.Status = Draft;
        if (id.HasValue) draft.Version++;
        else db.FiscalDrafts.Add(draft);
        audit.Log(draft.Id, Action(id.HasValue ? "editar" : "preparar"));
        await db.SaveChangesAsync(ct);
        return draft.Id;
    }

    public async Task<FiscalReturn> SimulateAsync(Guid id, Guid operation, int version, CancellationToken ct)
    {
        RequireIssue();
        await LockAsync(ct);
        var draft = await FindAsync(id, true, ct);
        if (operation == Guid.Empty) throw new InvalidData("Identifique a tentativa da simulação.");
        var replay = await Attempts.AsNoTracking().SingleOrDefaultAsync(row => row.DraftId == id && row.Operation == operation, ct);
        if (replay is not null) return Return(replay);
        CheckVersion(draft, version);
        if (draft.Environment != Sandbox || draft.ArchivedAt.HasValue)
            throw new InvalidData("Abra um rascunho ativo de Homologação para simular o retorno.");
        await RequireNoActiveTransmissionAsync(draft, ct);

        var status = Checked;
        var message = "A origem operacional e os valores conferem com a prévia salva.";
        try
        {
            var service = Read(draft.Snapshot).ClimateService;
            var current = await PrepareAsync(new(operation, draft.Kind, Source(draft), draft.Environment, version,
                ServiceCode: service?.Code, ServiceDescription: service?.Description), ct);
            if (current.Fingerprint != AccessService.Hash(draft.Snapshot))
                throw new InvalidData("Os dados da operação mudaram. Gere uma nova prévia no editor e salve a revisão.");
        }
        catch (MissingRecord) { status = Rejected; message = "A operação de origem está indisponível na filial."; }
        catch (InvalidData error) { status = Rejected; message = error.Message; }
        var last = await Attempts.Where(row => row.DraftId == id).MaxAsync(row => (int?)row.Number, ct) ?? 0;
        var created = DateTimeOffset.UtcNow;
        created = created.AddTicks(-(created.Ticks % TimeSpan.TicksPerMicrosecond));
        var attempt = new FiscalAttempt { CompanyId = draft.CompanyId, BranchId = draft.BranchId, DraftId = id, Number = last + 1,
            Operation = operation, ActorId = access.User.Id, Author = access.User.Name, Created = created,
            Status = status, Message = message, Snapshot = draft.Snapshot };
        db.FiscalAttempts.Add(attempt);
        draft.Status = status;
        draft.Version++;
        audit.Log(id, Action("simular"), detail: $"Tentativa {attempt.Number} · {attempt.Status}");
        await db.SaveChangesAsync(ct);
        return Return(attempt);
    }

    public async Task SetArchivedAsync(Guid id, int version, bool archive, string? reason, CancellationToken ct)
    {
        RequireIssue();
        await LockAsync(ct);
        var draft = await FindAsync(id, true, ct);
        CheckVersion(draft, version);
        await RequireNoActiveTransmissionAsync(draft, ct);
        if (archive == draft.ArchivedAt.HasValue) throw new InvalidData("Confira a situação do rascunho fiscal.");
        if (!archive && IsClimate && TryKey(Source(draft), out var kind, out var source) && kind == ClimateClosingSource
            && await FindClimateOriginAsync(kind, source, ct) is null)
            throw new InvalidData("Restaure a cobrança do fechamento antes de restaurar a preparação fiscal.");
        draft.ArchiveReason = archive ? CompanyService.Text(reason, "Motivo do arquivamento", 350) : null;
        draft.ArchivedAt = archive ? DateTimeOffset.UtcNow : null;
        draft.Version++;
        audit.Log(id, Action(archive ? "arquivar" : "restaurar"), detail: draft.ArchiveReason);
        await db.SaveChangesAsync(ct);
    }

    public async Task<(byte[] Bytes, string Name)> DocumentAsync(Guid id, int? attempt, CancellationToken ct)
    {
        Require();
        var row = await FindAsync(id, false, ct);
        var snapshot = Read(attempt is int number ? await Attempts.AsNoTracking().Where(item => item.DraftId == id && item.Number == number)
            .Select(item => item.Snapshot).SingleOrDefaultAsync(ct) ?? throw new MissingRecord() : row.Snapshot);
        var item = snapshot.Item;
        var code = Header(row).Code;
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        var lines = new List<string> { "SEM VALOR FISCAL", $"Controle interno {code} · {snapshot.Kind} · {snapshot.Environment}",
            $"Empresa: {snapshot.Company}", $"Filial: {snapshot.Branch} · {snapshot.City}",
            $"Origem: {item.SourceCode} · {item.Date:dd/MM/yyyy}", $"Cliente: {item.Client}" };
        if (snapshot.ClimateService is { } service)
        {
            lines.Add($"Emitente: {service.Issuer.Name} · CNPJ {service.Issuer.Cnpj}");
            lines.Add($"Município do emitente (IBGE): {service.Issuer.Municipality} · Inscrição municipal: {service.Issuer.MunicipalRegistration}");
            lines.Add($"Endereço fiscal: {service.Issuer.Address} · CEP {service.Issuer.PostalCode}");
            lines.Add($"Código nacional do serviço: {service.Code} · {service.Description}");
            if (service.Tax is { } tax) lines.AddRange(tax.Fields().Select(field => $"{field.Label}: {field.Value}"));
        }
        if (item.Lines is { } entries)
        {
            if (!string.IsNullOrEmpty(snapshot.CompanyTaxId)) lines.Add($"Documento da empresa: {snapshot.CompanyTaxId}");
            if (!string.IsNullOrEmpty(item.ClientTaxId)) lines.Add($"Documento do cliente: {item.ClientTaxId}");
            lines.AddRange(entries.Select(line => $"{line.Description} · {line.Quantity.ToString("0.###", pt)} × {line.UnitPrice.ToString("C", pt)} · {line.Total.ToString("C", pt)}"));
            lines.Add($"Desconto aplicado aos itens: {(item.Discount ?? 0).ToString("C", pt)}");
            lines.Add($"Total do documento: {item.Total.ToString("C", pt)}");
        }
        else
        {
            lines.AddRange([$"Item: {item.Product}", $"Quantidade: {item.Quantity}", $"Valor unitário: {item.UnitPrice.ToString("C", pt)}",
                $"Taxa de entrega: {item.DeliveryFee.ToString("C", pt)}", $"Total da operação: {item.Total.ToString("C", pt)}"]);
        }
        if (!string.IsNullOrEmpty(item.DeliveryAddress)) lines.Add($"Endereço da entrega: {item.DeliveryAddress}");
        if (item.Period is DateOnly period) lines.Add($"Competência: {period:dd/MM/yyyy}");
        audit.Log(id, Action("baixar_previa"));
        await db.SaveChangesAsync(ct);
        return (PdfReport.Create("Prévia de documento fiscal", lines), $"{code}-previa{(attempt.HasValue ? $"-{attempt}" : "")}.pdf");
    }

    private async Task<FiscalPreview> PrepareAsync(FiscalInput input, CancellationToken ct)
    {
        if (!TryKey(input.Source, out var source, out var id)) throw new InvalidData("Selecione a operação de origem.");
        var kind = input.Kind;
        if (kind is not (Services or Goods) || (IsClimate && kind != Services)
            || (!IsClimate && !IsWorkshop && kind != (source == SupplySource ? Services : Goods)))
            throw new InvalidData("Selecione o tipo de documento compatível com a origem.");
        if (kind == Goods && UsesServiceDetails(input))
            throw new InvalidData("Os dados de serviço são próprios da NFS-e.");
        var environment = EnvironmentName(input.Environment);
        var item = IsClimate ? await ResolveClimateAsync(source, id, ct)
            : IsWorkshop ? await ResolveWorkshopAsync(source, id, kind, ct) : await ResolveWaterAsync(source, id, ct);
        var company = await db.Companies.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.Id == access.CompanyId, ct);
        var branch = await db.Branches.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(row => row.Id == access.BranchId && row.CompanyId == access.CompanyId, ct);
        var service = UsesServiceDetails(input) ? await RequireServiceAsync(input, ct) : null;
        var snapshot = new FiscalSnapshot(kind, environment, company.Name, branch.Name, branch.City, service?.Issuer.Cnpj ?? company.TaxId, item, service);
        return new(snapshot, AccessService.Hash(JsonSerializer.Serialize(snapshot)));
    }

    private bool UsesServiceDetails(FiscalInput input) => IsClimate || !string.IsNullOrWhiteSpace(input.ServiceCode)
        || !string.IsNullOrWhiteSpace(input.ServiceDescription);

    private static string EnvironmentName(string? value) => value is Sandbox or Production ? value : throw new InvalidData("Selecione Homologação ou Produção.");

    private async Task CheckEditAsync(FiscalDraft row, FiscalInput input, CancellationToken ct)
    {
        CheckVersion(row, input.Version);
        if (row.ArchivedAt.HasValue) throw new InvalidData("Restaure o rascunho antes de alterar a prévia.");
        await RequireNoActiveTransmissionAsync(row, ct);
        if (input.Source != Source(row) || input.Kind != row.Kind) throw new InvalidData("A origem e o tipo ficam vinculados ao documento.");
        if (input.Environment != row.Environment && await Attempts.AnyAsync(item => item.DraftId == row.Id, ct))
            throw new InvalidData("O ambiente fica preservado após a primeira simulação.");
    }

    private string Source(FiscalDraft row) => IsClimate ? Read(row.Snapshot).Item.Source : row.OrderId is Guid order ? Key(OrderSource, order)
        : row.SaleId is Guid sale ? Key(SaleSource, sale) : Key(IsWorkshop ? BillingSource : SupplySource, row.ReceivableId!.Value);

    private static void CheckVersion(FiscalDraft row, int version)
    {
        if (version != row.Version) throw new ConcurrentEdit();
    }

    private async Task<FiscalDraft> FindAsync(Guid id, bool tracking, CancellationToken ct) =>
        await (tracking ? Drafts : Drafts.AsNoTracking()).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private static FiscalSnapshot Read(string snapshot) => JsonSerializer.Deserialize<FiscalSnapshot>(snapshot)
        ?? throw new InvalidData("Prévia indisponível para este documento.");

    internal async Task<(FiscalDraft Row, FiscalSnapshot Snapshot)> ForNfseAsync(Guid id, int version, CancellationToken ct)
    {
        RequireIssue();
        var row = await FindAsync(id, true, ct);
        CheckVersion(row, version);
        if (row.ArchivedAt.HasValue || row.Environment != Sandbox || row.Kind != Services)
            throw new InvalidData("Selecione um documento ativo de NFS-e em Homologação.");
        await RequireNoActiveTransmissionAsync(row, ct);
        return (row, await CheckNfseSnapshotAsync(row, ct));
    }

    internal async Task CheckNfseDraftAsync(Guid id, CancellationToken ct)
    {
        Require();
        if (!await Drafts.AnyAsync(row => row.Id == id && row.Kind == Services, ct)) throw new MissingRecord();
    }

    internal async Task<FiscalSnapshot> CheckNfseSnapshotAsync(FiscalDraft row, CancellationToken ct)
    {
        var snapshot = Read(row.Snapshot);
        var service = snapshot.ClimateService ?? throw new InvalidData("Gere uma nova prévia com o código e a discriminação do serviço e os dados do emitente.");
        var current = await PrepareAsync(new(Guid.Empty, row.Kind, snapshot.Item.Source, row.Environment, row.Version,
            ServiceCode: service.Code, ServiceDescription: service.Description), ct);
        if (current.Fingerprint != AccessService.Hash(row.Snapshot)) throw new ConcurrentEdit("Os dados fiscais mudaram. Salve uma nova prévia.");
        return snapshot;
    }

    private async Task RequireNoActiveTransmissionAsync(FiscalDraft draft, CancellationToken ct)
    {
        if (draft.Kind == Services && await Local(db.NfseSubmissions).AnyAsync(row => row.DraftId == draft.Id && row.Status != Nfse.Rejected && row.Status != Nfse.Blocked, ct)
            || draft.Kind == Goods && Nfe.Supports(product.Slug) && await Local(db.NfeSubmissions).AnyAsync(row => row.DraftId == draft.Id && row.ReservedKey != null, ct))
            throw new InvalidData("O documento possui um envio em andamento ou já registrado pelo autorizador fiscal.");
    }

    private static FiscalRow Header(FiscalDraft row) => new(row.Id, RecordCode.Format(row.SequenceNumber, Prefix), row.Kind,
        row.Environment, row.SourceCode, row.Client, row.Total, row.ArchivedAt.HasValue ? Archived : row.Status, row.Created,
        row.Version, row.ArchivedAt.HasValue);

    private static FiscalReturn Return(FiscalAttempt row) => new(row.Number, row.Status, row.Message, row.Author, row.Created);
}
