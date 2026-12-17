using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstArchiveInput(Guid Operation, Guid? Employer, Guid? Site, Guid? Worker, string? Title, string? Category,
    DateOnly? StartsOn, DateOnly? EndsOn, bool Clinical = false, int Version = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? Cipa = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ThirdParty = null);
public sealed record SstArchiveFilter(string? Search = null, Guid? Employer = null, Guid? Site = null, Guid? Worker = null,
    string? Category = null, string? Status = null, DateOnly? At = null, string? Scope = null, Guid? Cipa = null, Guid? ThirdParty = null);
public sealed record SstArchiveRow
{
    public Guid Id { get; init; }
    public ushort Number { get; init; }
    public Guid EmployerId { get; init; }
    public Guid? SiteId { get; init; }
    public Guid? WorkerId { get; init; }
    public Guid? CipaId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? ThirdPartyId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ThirdPartyName { get; init; }
    public string Employer { get; init; } = "";
    public string Establishment { get; init; } = "";
    public string Worker { get; init; } = "";
    public string CipaTitle { get; init; } = "";
    public string Title { get; init; } = "";
    public string Category { get; init; } = "";
    public bool Clinical { get; init; }
    public bool Active { get; init; }
    public int Revision { get; init; }
    public int Version { get; init; }
    public DateOnly? StartsOn { get; init; }
    public DateOnly? EndsOn { get; init; }
    public string Code => RecordCode.Format(Number, "AD");
    public string Status { get; init; } = SstArchive.Current;
    public string Scope { get; init; } = "";
    public SstArchiveInput Input(Guid operation) => new(operation, EmployerId, SiteId, WorkerId, Title, Category, StartsOn, EndsOn, Clinical, Version,
        CipaId, ThirdPartyId);
}
public sealed record SstArchivePage(IReadOnlyList<SstArchiveRow> Rows, bool HasNext);
public sealed record SstArchiveCount(string Scope, string Status, int Count);
public sealed record SstArchiveSummary(IReadOnlyList<SstArchiveCount> Counts)
{
    public int Total => Counts.Sum(row => row.Count);
}
public sealed record SstArchiveVersion(int Revision, string Title, string Category, DateOnly? StartsOn, DateOnly? EndsOn,
    string Name, string Author, DateTimeOffset Created, SstArchiveRevisionRule? Rule = null, bool CanDownload = true);
public sealed record SstArchiveDetail(SstArchiveRow Record, IReadOnlyList<SstArchiveVersion> Versions, bool CanEdit,
    bool CanSetActive, IReadOnlyList<SstRelationshipHistory> StatusHistory, Guid? TechnicalReport, SstProjectMonthReference? Production,
    bool CanReview = false, IReadOnlyList<SstArchiveMailView>? Mail = null, Guid? ErgonomicAssessment = null);
public sealed record SstArchiveFile(string Name, string MediaType, byte[] Bytes);

public sealed partial class SstArchive(TonniDb db, Access access, AccessService audit, SstStructure structure, IObjectStore storage, FileVerification verifier)
{
    public const string Title = "Arquivo digital SST";
    public const string DashboardTitle = "Painel de documentos";
    public const string All = "Todos";
    public const string Current = "Ativo";
    public const string Archived = "Arquivado";
    public const string Future = "Vigência futura";
    public const string Expired = "Vencido";
    public const string Health = "Saúde";
    public const string Financial = "Financeiro";
    public const string HistoricalPpe = "Ficha retroativa de EPI";
    public const string EmployerScope = "Empregador";
    public const string SiteScope = "Estabelecimento";
    public const string WorkerScope = "Trabalhador";
    public const string CipaScope = "CIPA";
    private const string ActiveKey = "sst.arquivo_restaurar";
    private const string ArchivedKey = "sst.arquivo_arquivar";
    private const int PageSize = 25;
    public static IReadOnlyList<string> Statuses { get; } = [Current, Future, Expired, PendingReview, Returned, MissingAttachment, LateAttachment, Archived];
    public static IReadOnlyList<string> Scopes { get; } = [EmployerScope, SiteScope, WorkerScope, CipaScope, ThirdPartyScope];
    private static IReadOnlyList<string> AllCategories { get; } = ["Programa", "Laudo", "Registro de inspeção", "Evento",
        "Segurança", Health, "Administrativo", Financial, "Treinamentos", HistoricalPpe, "Licenças", "Outros"];

    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;
    private bool Clinical => access.Unit.Can(Permission.Clinical);
    private bool Finance => access.Unit.Can(Permission.Finance);
    public bool CanUseClinical => Clinical;
    public IReadOnlyList<string> Categories => AllCategories.Where(category => category != Health || Clinical)
        .Where(category => category != Financial || Finance).ToArray();
    public static bool CanUse(AllowedUnit unit) => unit.Can(Permission.Operations) && unit.Can(Permission.Reports);

    private IQueryable<T> Local<T>(IQueryable<T> items) where T : IBranchRecord =>
        items.Where(item => item.CompanyId == Company && item.BranchId == Branch);
    private IQueryable<SstArchiveDocument> Visible => Local(db.SstArchiveDocuments).Where(row =>
        (!row.Clinical || Clinical && (access.Unit.Administrator || row.CreatorId == Actor)) && (!row.Financial || Finance)
        && (row.CipaCycleId == null || VisibleCipaCycles.Any(cycle => cycle.Id == row.CipaCycleId))
        && (access.Unit.Administrator || !Local(db.SstProjectMonths).Any(source => source.ArchiveDocumentId == row.Id))
        && (access.Unit.Administrator || !ErgonomicSources.Any(source => source.Document == row.Id && source.Owner != Actor)));
    private IQueryable<SstArchiveRevision> Revisions => Local(db.SstArchiveRevisions);
    private bool CanEdit(SstArchiveDocument row) => access.Unit.Administrator || row.CreatorId == Actor;

    public void Require()
    {
        structure.Require();
        access.Require(Permission.Reports);
    }

    private IQueryable<SstArchiveRow> Rows(IQueryable<SstArchiveDocument> documents)
    {
        var today = SstTrainings.Today;
        return from row in documents.AsNoTracking()
               join revision in Revisions.AsNoTracking() on new { DocumentId = row.Id, Number = row.CurrentRevision }
                   equals new { revision.DocumentId, revision.Number }
               join applied in AppliedRules.AsNoTracking() on revision.Id equals applied.RevisionId into rules
               from applied in rules.DefaultIfEmpty()
               join employer in Local(db.ClientUnits).AsNoTracking() on row.ClientUnitId equals employer.Id
               join client in db.Clients.AsNoTracking() on employer.ClientId equals client.Id
               join site in Local(db.SstEstablishments).AsNoTracking() on row.EstablishmentId equals (Guid?)site.Id into sites
               from site in sites.DefaultIfEmpty()
               join worker in Local(db.Catalog).AsNoTracking() on row.WorkerId equals (Guid?)worker.Id into workers
               from worker in workers.DefaultIfEmpty()
               join cycle in VisibleCipaCycles.AsNoTracking() on row.CipaCycleId equals (Guid?)cycle.Id into cycles
               from cycle in cycles.DefaultIfEmpty()
               join party in Local(db.SstThirdParties).AsNoTracking() on row.ThirdPartyId equals (Guid?)party.Id into parties
               from party in parties.DefaultIfEmpty()
               select new SstArchiveRow
               {
                   Id = row.Id, Number = row.SequenceNumber, EmployerId = row.ClientUnitId, SiteId = row.EstablishmentId, WorkerId = row.WorkerId,
                   CipaId = row.CipaCycleId, CipaTitle = cycle.Title ?? "", ThirdPartyId = row.ThirdPartyId, ThirdPartyName = party.Name,
                   Employer = client.Name, Establishment = site.Name ?? "", Worker = worker.Name ?? "", Title = revision.Title, Category = revision.Category,
                   Clinical = row.Clinical, Active = row.Active, Revision = revision.Number, Version = row.Version, StartsOn = revision.StartsOn,
                   EndsOn = revision.EndsOn, Scope = row.ThirdPartyId != null ? ThirdPartyScope : row.CipaCycleId != null ? CipaScope
                       : row.WorkerId != null ? WorkerScope : row.EstablishmentId != null ? SiteScope : EmployerScope,
                   Status = !row.Active ? Archived
                       : applied.Approved == false ? Returned
                       : applied.AttachmentRequired && revision.ObjectKey == "" ? (applied.AttachBy < today ? LateAttachment : MissingAttachment)
                       : applied.ApprovalRequired && applied.Approved == null ? PendingReview
                       : revision.Category == HistoricalPpe ? Current : revision.EndsOn < today ? Expired : revision.StartsOn > today ? Future : Current
               };
    }

    public async Task<SstArchivePage> ListAsync(SstArchiveFilter filter, int page, CancellationToken ct)
    {
        Require();
        var result = await Filtered(filter).OrderByDescending(row => row.Number).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize)
            .Take(PageSize + 1).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.arquivo_listar", ct);
        return new(result.Take(PageSize).ToArray(), result.Length > PageSize);
    }

    public async Task<SstArchiveSummary> DashboardAsync(SstArchiveFilter filter, CancellationToken ct)
    {
        Require();
        if (string.IsNullOrEmpty(filter.Status)) filter = filter with { Status = All };
        var counts = await Filtered(filter).GroupBy(row => new { row.Scope, row.Status })
            .Select(group => new SstArchiveCount(group.Key.Scope, group.Key.Status, group.Count())).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.arquivo_painel", ct);
        return new(counts);
    }

    private IQueryable<SstArchiveRow> Filtered(SstArchiveFilter filter, SstThirdParty? party = null)
    {
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        ValidateDates(filter.At, null);
        if (!string.IsNullOrEmpty(filter.Category) && !AllCategories.Contains(filter.Category)) throw new InvalidData("Selecione uma categoria válida.");
        if (!string.IsNullOrEmpty(filter.Scope) && !Scopes.Contains(filter.Scope)) throw new InvalidData("Selecione um vínculo válido para o documento.");
        if (!string.IsNullOrEmpty(filter.Status) && filter.Status != All && !Statuses.Contains(filter.Status))
            throw new InvalidData("Selecione uma situação válida.");
        var rows = Rows(VisibleDocuments(party));
        rows = filter.Status switch
        {
            null or "" => rows.Where(row => row.Active),
            All => rows,
            _ => rows.Where(row => row.Status == filter.Status)
        };
        if (filter.Employer.HasValue) rows = rows.Where(row => row.EmployerId == filter.Employer);
        if (filter.Site.HasValue) rows = rows.Where(row => row.SiteId == filter.Site);
        if (filter.Worker.HasValue) rows = rows.Where(row => row.WorkerId == filter.Worker);
        if (filter.Cipa.HasValue) rows = rows.Where(row => row.CipaId == filter.Cipa);
        if (filter.ThirdParty.HasValue) rows = rows.Where(row => row.ThirdPartyId == filter.ThirdParty);
        if (!string.IsNullOrEmpty(filter.Category)) rows = rows.Where(row => row.Category == filter.Category);
        if (!string.IsNullOrEmpty(filter.Scope)) rows = rows.Where(row => row.Scope == filter.Scope);
        if (filter.At is DateOnly day)
            rows = rows.Where(row => (row.StartsOn == null || row.StartsOn <= day) && (row.EndsOn >= day
                || row.EndsOn == null && (row.Category != HistoricalPpe || row.StartsOn == day)));
        if (term.Length > 0)
            rows = RecordCode.Parse(term, "AD") is ushort number ? rows.Where(row => row.Number == number)
                : rows.Where(row => row.Title.Contains(term) || row.Employer.Contains(term) || row.Establishment.Contains(term)
                    || row.Worker.Contains(term) || row.CipaTitle.Contains(term) || row.ThirdPartyName != null && row.ThirdPartyName.Contains(term));
        return rows;
    }

    public Task<SstArchiveDetail> DetailAsync(Guid id, CancellationToken ct) => DetailCoreAsync(id, ct);

    private async Task<SstArchiveDetail> DetailCoreAsync(Guid id, CancellationToken ct, SstThirdParty? party = null)
    {
        var document = await FindAsync(id, ct, party);
        var row = await Rows(VisibleDocuments(party).Where(item => item.Id == id)).SingleAsync(ct);
        var history = await (from item in Revisions.AsNoTracking().Where(item => item.DocumentId == id)
                             join applied in AppliedRules.AsNoTracking() on item.Id equals applied.RevisionId into rules
                             from applied in rules.DefaultIfEmpty()
                             orderby item.Number descending
                             select new { item.Number, item.Title, item.Category, item.StartsOn, item.EndsOn, item.Name,
                                 item.Author, item.Created, item.ActorId, Rule = applied }).ToArrayAsync(ct);
        var versions = history.Select(item => new SstArchiveVersion(item.Number, item.Title, item.Category, item.StartsOn, item.EndsOn,
            item.Name, item.Author, item.Created, item.Rule is null ? null : SstArchiveRevisionRule.From(item.Rule),
            item.Name.Length > 0 && (access.Unit.Administrator || item.ActorId == Actor || item.Rule is not { ApprovalRequired: true, Approved: not true })))
            .ToArray();
        var latest = history.First();
        var status = await (from entry in Local(db.Audit).AsNoTracking()
                            join account in db.Accounts.AsNoTracking() on entry.ActorId equals account.Id
                            where entry.EntityId == id && (entry.Action == ArchivedKey || entry.Action == ActiveKey)
                            orderby entry.Created descending, entry.Id descending
                            select new SstRelationshipHistory(entry.Action, account.Name, entry.Created, null)).ToArrayAsync(ct);
        var source = await TechnicalReportAsync(id, ct);
        var ergonomic = await ErgonomicAssessmentAsync(id, ct);
        var production = await ProductionAsync(id, ct);
        var mail = await MailHistoryAsync(id, ct);
        await AuditAsync(id, "sst.arquivo_consultar", ct);
        return new(row, versions, source is null && ergonomic is null && production is null && document.Active && CanEdit(document), access.Unit.Administrator, status, source,
            SstProjectProduction.CanReadProduction(access.Unit) ? production : null,
            document.Active && access.Unit.Administrator && latest.ActorId != Actor && latest.Rule is { ApprovalRequired: true, Approved: null }, mail, ergonomic);
    }

    public Task<Guid> SaveAsync(Guid? id, SstArchiveInput input, Upload? upload, CancellationToken ct) =>
        SaveCoreAsync(id, input, upload, null, ct);

    internal Task<Guid> PublishGeneratedAsync(Guid archiveId, SstArchiveInput input, Upload upload, CancellationToken ct) =>
        SaveCoreAsync(null, input, upload, archiveId, ct);

    internal Task<Guid> PublishErgonomicAsync(SstErgonomicArchiveLink link, SstArchiveInput input, Upload upload, CancellationToken ct) =>
        SaveCoreAsync(null, input, upload, link.ArchiveDocumentId, ct, link);

    private async Task<Guid> SaveCoreAsync(Guid? id, SstArchiveInput input, Upload? upload, Guid? generatedId, CancellationToken ct,
        SstErgonomicArchiveLink? ergonomicLink = null, SstThirdParty? party = null)
    {
        if (party is null) Require();
        var category = CompanyService.Text(input.Category, "Categoria", 30);
        if (!AllCategories.Contains(category)) throw new InvalidData("Selecione uma categoria válida.");
        if (category == Health && !input.Clinical) throw new InvalidData("Selecione acesso à Área clínica para documentos de Saúde.");
        var financial = category == Financial;
        if (input.Clinical && !Clinical || financial && !Finance) throw new AccessDenied();
        var title = CompanyService.Text(input.Title, "Título", 150);
        ValidateDates(input.StartsOn, input.EndsOn);
        var historical = category == HistoricalPpe;
        if (input.Cipa.HasValue && (historical || generatedId.HasValue || input.Worker.HasValue))
            throw new InvalidData("Vincule documentos da CIPA a um ciclo e ao seu estabelecimento.");
        if (input.ThirdParty.HasValue && (historical || generatedId.HasValue || input.Site.HasValue || input.Worker.HasValue || input.Cipa.HasValue))
            throw new InvalidData("Para um documento de prestador, selecione apenas o empregador e o prestador como vínculo.");
        if (historical && (!input.Worker.HasValue || !input.Site.HasValue || input.StartsOn is not DateOnly start
            || start > SstPpe.Today || input.EndsOn > SstPpe.Today))
            throw new InvalidData("Selecione o trabalhador e informe a data da ficha retroativa, com datas até hoje.");
        if (input.Operation == Guid.Empty) throw new InvalidData("Atualize o formulário para obter um identificador de gravação.");
        if (id.HasValue)
        {
            var existing = await VisibleDocuments(party).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
            if (!CanEdit(existing)) throw new AccessDenied();
        }
        var data = upload is null ? null : await SstPrevention.ReadEvidenceAsync(upload, verifier, imageOnly: false, ct);
        var hash = data is null ? null : Convert.ToHexString(SHA256.HashData(data.Bytes));
        var requestHash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Id = id, Input = input with { Title = title, Category = category }, Name = data?.Name, Hash = hash
        })));

        await LockAsync(ct);
        var prior = await Revisions.AsNoTracking().Where(row => row.ActorId == Actor && row.OperationId == input.Operation)
            .Select(row => new { row.DocumentId, row.RequestHash }).SingleOrDefaultAsync(ct);
        if (prior is not null)
        {
            await FindAsync(prior.DocumentId, ct, party);
            if (prior.RequestHash != requestHash || generatedId.HasValue && prior.DocumentId != generatedId)
                throw new ConcurrentEdit("O identificador de gravação já foi utilizado com outros dados.");
            return prior.DocumentId;
        }
        var record = id.HasValue ? await FindAsync(id.Value, ct, party) : await NewDocumentAsync(input, financial, historical, ct);
        if (generatedId is Guid destination) record.Id = destination;
        if (id.HasValue)
        {
            if (await TechnicalReportAsync(record.Id, ct) is not null)
                throw new InvalidData("Crie uma revisão em Laudos, LTCAT e PPP para alterar este documento.");
            if (await ErgonomicAssessmentAsync(record.Id, ct) is not null)
                throw new InvalidData("Publique uma nova revisão da avaliação e registre seu PDF para atualizar a AEP.");
            if (await ProductionAsync(record.Id, ct) is not null)
                throw new InvalidData("O relatório preserva a produção conferida na competência do contrato.");
            if (record.Version != input.Version) throw new ConcurrentEdit();
            if (!record.Active) throw new InvalidData("Restaure o documento antes de editá-lo.");
            if (input.Employer != record.ClientUnitId || input.Site != record.EstablishmentId || input.Worker != record.WorkerId
                || input.Cipa != record.CipaCycleId || input.ThirdParty != record.ThirdPartyId)
                throw new InvalidData("Mantenha os vínculos registrados no documento original.");
            if (input.Clinical != record.Clinical || financial != record.Financial)
                throw new InvalidData("Mantenha o nível de acesso do documento ao editar uma revisão.");
        }
        var previous = id.HasValue ? await Revisions.AsNoTracking().SingleAsync(row =>
            row.DocumentId == record.Id && row.Number == record.CurrentRevision, ct) : null;
        if (previous is not null && previous.Category != category && await AppliedRules.AnyAsync(row => row.RevisionId == previous.Id, ct))
            throw new InvalidData("Mantenha a categoria do documento vinculado à regra.");
        if (historical && (data?.Media ?? previous?.MediaType) != "application/pdf")
            throw new InvalidData("Anexe a ficha retroativa em PDF.");
        var (normalized, applied) = await ApplyRuleAsync(input with { Category = category }, record, previous, data is not null,
            !generatedId.HasValue && !historical, ct);
        var revision = new SstArchiveRevision
        {
            CompanyId = Company, BranchId = Branch, DocumentId = record.Id, OperationId = input.Operation, ActorId = Actor,
            Number = previous is null ? 1 : previous.Number + 1, RequestHash = requestHash, Title = title, Category = category,
            StartsOn = normalized.StartsOn, EndsOn = normalized.EndsOn, Name = data?.Name ?? previous?.Name ?? "",
            MediaType = data?.Media ?? previous?.MediaType ?? "", FileHash = hash ?? previous?.FileHash ?? "",
            Author = access.User.Name, Created = DateTimeOffset.UtcNow
        };
        revision.ObjectKey = data is null ? previous?.ObjectKey ?? "" : $"{Company:N}/{Branch:N}/sst-arquivo-digital/{revision.Id:N}";
        var mail = await PlanRuleMailsAsync(revision, applied, ct);
        if (data is not null) await storage.PutAsync(revision.ObjectKey, data.Bytes, data.Media, ct);
        try
        {
            if (previous is null) db.SstArchiveDocuments.Add(record);
            else { record.CurrentRevision = revision.Number; record.Version++; }
            db.SstArchiveRevisions.Add(revision);
            if (applied is not null)
            {
                applied.RevisionId = revision.Id;
                db.SstArchiveAppliedRules.Add(applied);
            }
            if (mail.Length > 0)
            {
                db.Jobs.AddRange(mail.Select(item => item.Job));
                db.SstArchiveMails.AddRange(mail.Select(item => item.Mail));
            }
            if (ergonomicLink is not null)
            {
                db.SstErgonomicArchiveLinks.Add(ergonomicLink);
                audit.Log(ergonomicLink.RevisionId, "sst.ergonomia_registrar_arquivo");
            }
            await AuditAsync(record.Id, previous is null ? "sst.arquivo_cadastrar" : "sst.arquivo_revisar", ct);
        }
        catch
        {
            if (data is not null)
            {
                try { await storage.DeleteAsync(revision.ObjectKey, CancellationToken.None); }
                catch (Amazon.Runtime.AmazonServiceException) { /* An unlinked object remains private. */ }
            }
            throw;
        }
        return record.Id;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        await AuditAsync(id, active ? ActiveKey : ArchivedKey, ct);
    }

    public Task<SstArchiveFile> FileAsync(Guid id, int revision, bool preview, CancellationToken ct) => FileCoreAsync(id, revision, preview, ct);

    private async Task<SstArchiveFile> FileCoreAsync(Guid id, int revision, bool preview, CancellationToken ct, SstThirdParty? party = null)
    {
        await FindAsync(id, ct, party);
        var file = await Revisions.AsNoTracking().SingleOrDefaultAsync(row => row.DocumentId == id && row.Number == revision, ct)
            ?? throw new MissingRecord();
        if (string.IsNullOrEmpty(file.ObjectKey)) throw new MissingRecord();
        if (!access.Unit.Administrator && file.ActorId != Actor && await AppliedRules.AnyAsync(row => row.RevisionId == file.Id
            && row.ApprovalRequired && row.Approved != true, ct)) throw new MissingRecord();
        var bytes = await storage.GetAsync(file.ObjectKey, ct) ?? throw new MissingRecord();
        if (Convert.ToHexString(SHA256.HashData(bytes)) != file.FileHash)
            throw new ExternalUnavailable("O conteúdo armazenado não corresponde à revisão. Solicite uma conferência do arquivo.");
        await AuditAsync(id, preview ? "sst.arquivo_prever" : "sst.arquivo_baixar", ct);
        return new(file.Name, file.MediaType, bytes);
    }

    private async Task<SstArchiveDocument> NewDocumentAsync(SstArchiveInput input, bool financial, bool historical, CancellationToken ct)
    {
        if (historical)
        {
            var target = await PpeTargetAsync(input.Worker!.Value, ct);
            if (target.Site.Id != input.Site || target.Site.EmployerId != input.Employer)
                throw new InvalidData("Use o empregador e o estabelecimento registrados na ficha do trabalhador.");
            return new() { CompanyId = Company, BranchId = Branch, CreatorId = Actor, ClientUnitId = target.Site.EmployerId,
                EstablishmentId = target.Site.Id, WorkerId = target.Worker.Id, Clinical = input.Clinical };
        }
        if (input.Employer is not Guid employer || !await DbScope.ActiveClientAsync(db, Company, Branch, employer, ct))
            throw new InvalidData("Selecione um empregador ativo da filial.");
        if (input.ThirdParty is Guid party && !await Local(db.SstThirdParties).AnyAsync(row =>
            row.Id == party && row.ClientUnitId == employer && row.Active, ct))
            throw new InvalidData("Selecione um prestador ativo do empregador.");
        if (input.Site.HasValue && !await Local(db.SstEstablishments).AnyAsync(row => row.Id == input.Site
            && row.ClientUnitId == employer && row.Active, ct))
            throw new InvalidData("Selecione um estabelecimento ativo do empregador.");
        if (input.Worker is Guid worker && (!input.Site.HasValue || !await Local(db.SstWorkers).AnyAsync(row =>
            row.Id == worker && row.EstablishmentId == input.Site && Local(db.Catalog).Any(item => item.Id == row.Id && item.Active), ct)))
            throw new InvalidData("Selecione um trabalhador ativo do estabelecimento.");
        if (input.Cipa is Guid cipa && !await VisibleCipaCycles.AnyAsync(cycle =>
            cycle.Id == cipa && cycle.EstablishmentId == input.Site && cycle.Active && cycle.Status != SstCipa.Canceled, ct))
            throw new InvalidData("Selecione um ciclo disponível da CIPA no estabelecimento.");
        return new() { CompanyId = Company, BranchId = Branch, CreatorId = Actor, ClientUnitId = employer, EstablishmentId = input.Site,
            WorkerId = input.Worker, CipaCycleId = input.Cipa, ThirdPartyId = input.ThirdParty, Clinical = input.Clinical, Financial = financial };
    }

    private async Task<SstArchiveDocument> FindAsync(Guid id, CancellationToken ct, SstThirdParty? party = null)
    {
        if (party is null) Require();
        return await VisibleDocuments(party).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    private Task<Guid?> TechnicalReportAsync(Guid id, CancellationToken ct) => Local(db.SstTechnicalRevisions).AsNoTracking()
        .Where(row => row.ArchiveDocumentId == id).Select(row => (Guid?)row.ReportId).SingleOrDefaultAsync(ct);

    private sealed record ErgonomicSource
    {
        public Guid Document { get; init; }
        public Guid Assessment { get; init; }
        public Guid Owner { get; init; }
    }
    // This subquery also scopes tracked reads for document updates.
    private IQueryable<ErgonomicSource> ErgonomicSources =>
        from link in Local(db.SstErgonomicArchiveLinks)
        join revision in Local(db.SstErgonomicRevisions) on link.RevisionId equals revision.Id
        join assessment in Local(db.SstErgonomicAssessments) on revision.AssessmentId equals assessment.Id
        select new ErgonomicSource { Document = link.ArchiveDocumentId, Assessment = assessment.Id, Owner = assessment.AuthorId };

    private Task<Guid?> ErgonomicAssessmentAsync(Guid id, CancellationToken ct) =>
        ErgonomicSources.Where(row => row.Document == id).Select(row => (Guid?)row.Assessment).SingleOrDefaultAsync(ct);

    private async Task<SstProjectMonthReference?> ProductionAsync(Guid id, CancellationToken ct)
    {
        var source = await (from month in Local(db.SstProjectMonths).AsNoTracking()
                            join project in Local(db.SstProjects).AsNoTracking() on month.ProjectId equals project.Id
                            where month.ArchiveDocumentId == id
                            select new { month.ProjectId, project.Number, month.Period }).SingleOrDefaultAsync(ct);
        return source is null ? null : new(source.ProjectId, SstProjectProduction.Code(source.Number), source.Period);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private static void ValidateDates(DateOnly? startsOn, DateOnly? endsOn)
    {
        if (startsOn > endsOn || startsOn is { Year: < 1000 } || endsOn is { Year: < 1000 })
            throw new InvalidData("Confira as datas. O fim da vigência deve ser igual ou posterior ao início.");
    }

    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
