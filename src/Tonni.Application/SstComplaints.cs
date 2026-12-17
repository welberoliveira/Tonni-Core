using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstComplaintConfig(Guid? Channel, int Version, string? Name, bool PublicIntake, Guid[]? Reviewers);
public sealed record SstComplaintOption(Guid Id, string Name);
public sealed record SstComplaintInput(Guid Operation, int Version, string? Category, string? Statement, Guid? Establishment, bool Confirmed);
public sealed record SstComplaintAction(Guid Operation, int Version, string? Note, bool Confirmed);
public sealed record SstComplaintFilter(string? Code = null, string? Category = null, string? Status = null, Guid? Site = null);
public sealed record SstComplaintSummary(Guid Id, ushort Number, string Category, string Status, Guid? Site, DateTimeOffset Received)
{
    public string Code => RecordCode.Format(Number, "DN");
}
public sealed record SstComplaintNote(Guid Id, string Action, string Actor, string Note, DateTimeOffset At, bool Shared);
public sealed record SstComplaintFile(Guid Id, string Extension, DateTimeOffset Created);
public sealed record SstComplaintDetail(SstComplaintSummary Summary, string Statement, DateTimeOffset? Closed, int Version, bool HasPublicTracking,
    string? Establishment, SstComplaintNote[] History, SstComplaintFile[] Files);
public sealed record SstComplaintCount(string Category, string Status, int Count);

public sealed partial class SstComplaints(TonniDb db, Access access, AccessService audit, Product product, IDataProtectionProvider protection,
    TimeProvider clock, FileVerification verification)
{
    public const string Path = "/denuncias";
    public const string PublicPath = "/relatar";
    public const string Title = "Canal de denúncias";
    public const string Received = "Recebido";
    public const string Reviewing = "Em avaliação";
    public const string Closed = "Encerrado";
    public const string Start = "avaliar";
    public const string Note = "registrar-nota";
    public const string Reply = "responder";
    public const string Close = "encerrar";
    public const string Reopen = "reabrir";
    public const string AddEvidence = "anexar";
    public static IReadOnlyList<string> Categories { get; } = ["Assédio", "Discriminação", "Violência", "Risco psicossocial", "Outra situação"];
    public static IReadOnlyList<string> States { get; } = [Received, Reviewing, Closed];
    private const int PageSize = 25;
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private DateTimeOffset Now => clock.GetUtcNow();
    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstComplaint> Cases => Local(db.SstComplaints);
    private IQueryable<SstComplaintEvent> History(Guid id) => Local(db.SstComplaintEvents).Where(row => row.ComplaintId == id);
    private IQueryable<SstComplaintEvidence> Files(Guid id) => Local(db.SstComplaintEvidence).Where(row => row.ComplaintId == id);

    private void RequireProduct()
    {
        if (product.Slug != "sst") throw new MissingRecord();
    }
    private void RequireConfiguration()
    {
        RequireProduct();
        access.Require(Permission.Operations);
        access.RequireAdmin();
    }
    public async Task RequireReviewAsync(CancellationToken ct)
    {
        RequireProduct();
        access.Require(Permission.Operations);
        access.Require(Permission.Clinical);
        if (!await Local(db.SstComplaintReviewers).AnyAsync(row => row.AccountId == access.User.Id && row.Active, ct))
            throw new AccessDenied();
    }

    public async Task<(SstComplaintConfig Config, SstComplaintOption[] Staff)> ConfigurationAsync(CancellationToken ct)
    {
        RequireConfiguration();
        var row = await ChannelAsync(ct);
        var selected = await Local(db.SstComplaintReviewers).AsNoTracking().Where(item => item.Active).Select(item => item.AccountId).ToArrayAsync(ct);
        return (new(row?.Id, row?.Version ?? 0, row?.Name, row?.PublicIntake ?? false, selected), await StaffAsync(ct));
    }

    public async Task<Guid> ConfigureAsync(SstComplaintConfig input, CancellationToken ct)
    {
        RequireConfiguration();
        await LockAsync(Company, Branch, ct);
        var channel = await ChannelAsync(ct);
        if ((channel?.Version ?? 0) != input.Version || channel?.Id != input.Channel) throw new ConcurrentEdit();
        var name = CompanyService.Text(input.Name, "Nome do canal", 150);
        var chosen = (input.Reviewers ?? []).ToHashSet();
        if (chosen.Count > 50) throw new InvalidData("Selecione até 50 responsáveis pelo canal.");
        var staff = (await StaffAsync(ct)).Select(item => item.Id).ToHashSet();
        if (!chosen.IsSubsetOf(staff)) throw new InvalidData("Selecione pessoas com acesso operacional e autorização clínica válidos na filial.");
        if (input.PublicIntake && chosen.Count == 0) throw new InvalidData("Designe a equipe de análise para abrir o recebimento público.");
        var current = await Local(db.SstComplaintReviewers).ToDictionaryAsync(row => row.AccountId, ct);
        if (channel is null)
        {
            channel = new() { CompanyId = Company, BranchId = Branch };
            db.SstComplaintChannels.Add(channel);
        }
        else channel.Version++;
        channel.Name = name;
        channel.PublicIntake = input.PublicIntake;
        foreach (var reviewer in current.Values)
        {
            var active = chosen.Remove(reviewer.AccountId);
            if (reviewer.Active == active) continue;
            reviewer.Active = active;
            audit.Log(reviewer.AccountId, "sst.denuncia_responsavel", detail: active ? "Concedida" : "Revogada");
        }
        foreach (var recipient in chosen)
        {
            db.SstComplaintReviewers.Add(new() { CompanyId = Company, BranchId = Branch, ChannelId = channel.Id, AccountId = recipient, Active = true });
            audit.Log(recipient, "sst.denuncia_responsavel", detail: "Concedida");
        }
        await AuditAsync(channel.Id, "sst.denuncia_configurar", ct);
        return channel.Id;
    }

    private async Task<SstComplaintOption[]> StaffAsync(CancellationToken ct)
    {
        var rows = await (from member in Local(db.Memberships).AsNoTracking()
                          join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
                          where member.Active && account.Active
                          orderby account.Name, account.Id
                          select new { account.Id, account.Name, member.Permissions }).ToArrayAsync(ct);
        var eligible = new List<SstComplaintOption>();
        foreach (var person in rows.Where(row => row.Permissions.Contains(Permission.Operations) && row.Permissions.Contains(Permission.Clinical)))
            if (!(await SstClinicalAccess.RestrictedBranchesAsync(db, person.Id, ct)).Contains(Branch))
                eligible.Add(new(person.Id, person.Name));
        return [.. eligible];
    }

    public async Task<SstComplaintOption[]> SitesAsync(CancellationToken ct)
    {
        await RequireReviewAsync(ct);
        return await Local(db.SstEstablishments).AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name)
            .Select(row => new SstComplaintOption(row.Id, row.Name)).ToArrayAsync(ct);
    }

    public async Task<(SstComplaintSummary[] Rows, bool HasNext, SstComplaintCount[] Counts)> ListAsync(SstComplaintFilter input, int page, CancellationToken ct)
    {
        await RequireReviewAsync(ct);
        var code = CompanyService.Text(input.Code, "Protocolo", 5, false);
        var number = RecordCode.Parse(code, "DN");
        if (code.Length > 0 && !number.HasValue) throw new InvalidData("Informe um protocolo como DN001.");
        if (!string.IsNullOrEmpty(input.Status) && !States.Contains(input.Status)) throw new InvalidData("Escolha uma situação válida.");
        if (!string.IsNullOrEmpty(input.Category)) Category(input.Category);
        var scoped = Cases.AsNoTracking().Where(row => (!number.HasValue || row.Number == number)
            && (string.IsNullOrEmpty(input.Category) || input.Category == row.Category)
            && (string.IsNullOrEmpty(input.Status) || input.Status == row.Status)
            && (!input.Site.HasValue || row.EstablishmentId == input.Site));
        var counts = await scoped.GroupBy(row => new { row.Category, row.Status })
            .Select(group => new SstComplaintCount(group.Key.Category, group.Key.Status, group.Count())).ToArrayAsync(ct);
        var rows = await scoped.OrderByDescending(row => row.Number).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize)
            .Take(PageSize + 1).Select(row => new SstComplaintSummary(row.Id, row.Number, row.Category, row.Status, row.EstablishmentId, row.Received)).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.denuncia_listar", ct);
        return (rows.Take(PageSize).ToArray(), rows.Length > PageSize, counts);
    }

    public async Task<SstComplaintDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        await RequireReviewAsync(ct);
        var row = await FindAsync(id, ct);
        var site = row.EstablishmentId.HasValue
            ? await Local(db.SstEstablishments).AsNoTracking().Where(item => item.Id == row.EstablishmentId).Select(item => item.Name).SingleAsync(ct) : null;
        var files = await Files(id).AsNoTracking().OrderBy(file => file.Created).ThenBy(file => file.Id)
            .Select(file => new SstComplaintFile(file.Id, file.Extension, file.Created)).ToArrayAsync(ct);
        var history = await History(id).AsNoTracking().OrderBy(item => item.Version).ToArrayAsync(ct);
        var statement = Read(row, "relato", row.ProtectedStatement);
        var notes = history.Select(item => new SstComplaintNote(item.Id, ActionLabel(item.Action), item.Actor,
            Read(row, "evento/" + item.Id.ToString("N"), item.ProtectedNote), item.At, item.VisibleToReporter)).ToArray();
        await AuditAsync(id, "sst.denuncia_consultar", ct);
        return new(Summary(row), statement, row.Closed, row.Version, row.TrackingHash is not null, site, notes, files);
    }

    public async Task<SstComplaintInput> PreviewAsync(Guid? id, SstComplaintInput input, CancellationToken ct)
    {
        await RequireReviewAsync(ct);
        RequireOperation(input.Operation);
        var category = Category(input.Category);
        await ValidateSiteAsync(input.Establishment, ct);
        var statement = id is Guid key ? ReadForClassification(await FindAsync(key, ct), input.Version)
            : CompanyService.Text(input.Statement, "Relato reservado", 6000);
        return input with { Category = category, Statement = statement, Confirmed = false };
    }

    public async Task<Guid> SaveAsync(Guid? id, SstComplaintInput input, Upload? upload, CancellationToken ct)
    {
        RequireProduct();
        await LockAsync(Company, Branch, ct);
        await RequireReviewAsync(ct);
        RequireOperation(input.Operation);
        if (!input.Confirmed) throw new InvalidData("Confira e confirme o registro reservado.");
        if (id is Guid key)
        {
            var existing = await FindAsync(key, ct);
            if (await DuplicateAsync(existing, input.Operation, "classificar", access.User.Id, ct)) return key;
            CheckVersion(existing, input.Version);
            if (existing.Status != Received) throw new InvalidData("A classificação inicial só pode ser ajustada antes da apuração.");
            if (upload is not null) throw new InvalidData("Use o histórico do registro para acrescentar evidências.");
            var category = Category(input.Category);
            await ValidateSiteAsync(input.Establishment, ct);
            var previous = existing.Category;
            existing.Category = category;
            existing.EstablishmentId = input.Establishment;
            existing.Version++;
            Record(existing, input.Operation, "classificar", $"Categoria anterior: {previous}. Categoria atual: {category}.", false, access.User);
            await AuditAsync(existing.Id, "sst.denuncia_classificar", ct);
            return key;
        }
        var channel = await ChannelAsync(ct) ?? throw new MissingRecord();
        if (await Cases.Where(row => row.OperationId == input.Operation && row.TrackingHash == null).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid previousId)
            return previousId;
        var label = Category(input.Category);
        var statement = CompanyService.Text(input.Statement, "Relato reservado", 6000);
        await ValidateSiteAsync(input.Establishment, ct);
        var created = await InsertAsync(channel, input.Operation, label, statement, input.Establishment, null, upload, access.User, ct);
        await AuditAsync(created.Id, "sst.denuncia_criar", ct);
        return created.Id;
    }

    private async Task<SstComplaint> InsertAsync(SstComplaintChannel channel, Guid operation, string category, string statement, Guid? site,
        string? trackingHash, Upload? upload, Account? actor, CancellationToken ct)
    {
        var number = await Scoped(db.SstComplaints, channel).MaxAsync(row => (ushort?)row.Number, ct) ?? 0;
        if (number == ushort.MaxValue) throw new InvalidData("A numeração do canal atingiu o limite.");
        var received = Now;
        received = received.AddTicks(-(received.Ticks % TimeSpan.TicksPerMicrosecond));
        var row = new SstComplaint { CompanyId = channel.CompanyId, BranchId = channel.BranchId, ChannelId = channel.Id,
            OperationId = operation, EstablishmentId = site, TrackingHash = trackingHash, Category = category, Status = Received,
            Number = (ushort)(number + 1), Received = received };
        row.ProtectedStatement = Protect(row, "relato").Protect(statement);
        if (upload is not null) db.SstComplaintEvidence.Add(await MakeEvidenceAsync(row, upload, ct));
        db.SstComplaints.Add(row);
        Record(row, operation, "receber", "", false, actor);
        return row;
    }

    private async Task ValidateSiteAsync(Guid? id, CancellationToken ct)
    {
        if (id.HasValue && !await Local(db.SstEstablishments).AnyAsync(row => row.Id == id && row.Active, ct))
            throw new InvalidData("Escolha um estabelecimento ativo desta filial.");
    }
    private Task<SstComplaintChannel?> ChannelAsync(CancellationToken ct) => Local(db.SstComplaintChannels).SingleOrDefaultAsync(ct);
    private async Task<SstComplaint> FindAsync(Guid id, CancellationToken ct) =>
        await Cases.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private static SstComplaintSummary Summary(SstComplaint row) => new(row.Id, row.Number, row.Category, row.Status, row.EstablishmentId, row.Received);
    private string ReadForClassification(SstComplaint row, int version)
    {
        CheckVersion(row, version);
        if (row.Status != Received) throw new InvalidData("A classificação inicial só pode ser ajustada antes da apuração.");
        return Read(row, "relato", row.ProtectedStatement);
    }
    private async Task LockAsync(Guid company, Guid branch, CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct)) throw new MissingRecord();
    }
    private async Task AuditAsync(Guid id, string action, CancellationToken ct, string? detail = null)
    {
        audit.Log(id, action, detail: detail);
        await db.SaveChangesAsync(ct);
    }
    private static string Category(string? input) => input is not null && Categories.Contains(input)
        ? input : throw new InvalidData("Escolha a categoria do registro.");
    private static void CheckVersion(SstComplaint row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
    }
    private static void RequireOperation(Guid operation)
    {
        if (operation == Guid.Empty) throw new InvalidData("Atualize a página para identificar a operação.");
    }
    private IDataProtector Protect(SstComplaint row, string purpose) => protection.CreateProtector("Tonni.SST.Denuncia.v1",
        row.CompanyId.ToString("N"), row.BranchId.ToString("N"), row.Id.ToString("N"), purpose);
    private string Read(SstComplaint row, string purpose, string encrypted)
    {
        if (encrypted.Length == 0) return "";
        try { return Protect(row, purpose).Unprotect(encrypted); }
        catch (CryptographicException) { throw KeysUnavailable(); }
    }
    private static ExternalUnavailable KeysUnavailable() => new("As chaves de proteção do canal são necessárias para consultar este conteúdo.");
    private static IQueryable<T> Scoped<T>(DbSet<T> set, SstComplaintChannel channel) where T : class, IBranchRecord =>
        set.IgnoreQueryFilters().Where(row => row.CompanyId == channel.CompanyId && row.BranchId == channel.BranchId);
}
