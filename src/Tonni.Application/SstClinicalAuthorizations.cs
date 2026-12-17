using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstClinicalInput(Guid? Account, Guid? Professional, string? Scope, DateOnly? ExpiresOn, int Version = 0, Guid? Operation = null);
public sealed record SstClinicalConfirmation(string? Proof);
public sealed record SstClinicalRevocation(int Version, string? Reason);
public sealed record SstClinicalAccount(Guid Id, string Name);
public sealed record SstClinicalPerson(Guid Id, string Name, string Credential, DateOnly? CredentialsExpire);
public sealed record SstClinicalPreview(string Account, string Professional, string Credential, string Scope, string Validator, DateOnly ExpiresOn, string Proof);
public sealed record SstClinicalGrantRow(SstClinicalGrant Grant, string Account, bool Ready)
{
    public string Code => RecordCode.Format(Grant.Number, SstClinicalAuthorizations.Prefix);
    public string Status => Grant.RevokedAt.HasValue ? "Revogada" : Grant.ExpiresOn < SstTrainings.Today ? "Vencida" : Ready ? "Vigente" : "Suspensa";
}
public sealed record SstClinicalGrantDetail(SstClinicalGrantRow Record, IReadOnlyList<SstRelationshipHistory> History);

public sealed class SstClinicalAuthorizations(TonniDb db, Access access, AccessService audit, IDataProtectionProvider protection)
{
    private sealed record Review(Guid Actor, Guid Company, Guid Branch, Guid? Grant, Guid Account, Guid Professional, int GrantVersion,
        int MemberVersion, int ProfessionalVersion, string Scope, DateOnly ExpiresOn, Guid Operation);
    private sealed record Candidate(Review Review, SstClinicalGrant? Existing, Membership Member, string AccountName, SstProfessional Person);

    private sealed class Selection
    {
        public required SstClinicalGrant Grant { get; init; }
        public required string Account { get; init; }
        public bool Ready { get; init; }
    }

    public const int PageSize = 25;
    public static IReadOnlyList<string> Statuses { get; } = ["Vigente", "Vencida", "Revogada", "Suspensa"];
    public const string Prefix = "AU";
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;
    private ITimeLimitedDataProtector Protector => protection.CreateProtector("Tonni.SST.RevisaoAutorizacaoClinica.v1").ToTimeLimitedDataProtector();
    private IQueryable<SstClinicalGrant> Grants => db.SstClinicalGrants.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstProfessional> Professionals => db.SstProfessionals.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<Membership> Members => db.Memberships.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public void Require()
    {
        access.RequireAdmin();
        access.Require(Permission.Clinical);
    }

    public async Task<IReadOnlyList<SstClinicalAccount>> AccountsAsync(CancellationToken ct)
    {
        Require();
        return await (from member in Members.AsNoTracking()
                      join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
                      where member.Active && account.Active && account.Id != Actor
                      orderby account.Name, account.Id
                      select new SstClinicalAccount(account.Id, account.Name)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<SstClinicalPerson>> ProfessionalsAsync(Guid? selected, CancellationToken ct)
    {
        Require();
        var today = SstTrainings.Today;
        return await Professionals.AsNoTracking().Where(person => person.Id == selected || person.Active
                && person.Category == SstClinicalGrant.ClinicalCategory && person.ClientUnitId == null && person.Credential != ""
                && (person.ExpiresOn == null || person.ExpiresOn >= today)).OrderBy(person => person.Name).ThenBy(person => person.Id)
            .Select(person => new SstClinicalPerson(person.Id, person.Name, person.Credential, person.ExpiresOn)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<SstClinicalGrantRow>> ListAsync(string? search, string? status, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 120, false);
        var rows = Rows();
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, Prefix);
            rows = number.HasValue ? rows.Where(row => row.Grant.Number == number) : rows.Where(row => row.Grant.Professional.Contains(term)
                || row.Grant.Credential.Contains(term) || row.Account.Contains(term));
        }
        var today = SstTrainings.Today;
        rows = status switch
        {
            null or "" => rows,
            "Vigente" => rows.Where(row => row.Grant.RevokedAt == null && row.Grant.ExpiresOn >= today && row.Ready),
            "Vencida" => rows.Where(row => row.Grant.RevokedAt == null && row.Grant.ExpiresOn < today),
            "Revogada" => rows.Where(row => row.Grant.RevokedAt != null),
            "Suspensa" => rows.Where(row => row.Grant.RevokedAt == null && row.Grant.ExpiresOn >= today && !row.Ready),
            _ => throw new InvalidData("Selecione uma situação de autorização válida.")
        };
        var result = await rows.OrderByDescending(row => row.Grant.Number).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1)
            .Select(row => new SstClinicalGrantRow(row.Grant, row.Account, row.Ready)).ToArrayAsync(ct);
        audit.Log(Branch, "sst.autorizacao_listar");
        await db.SaveChangesAsync(ct);
        return result;
    }

    public async Task<SstClinicalGrantDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var item = await Rows().Where(row => row.Grant.Id == id).Select(row => new SstClinicalGrantRow(row.Grant, row.Account, row.Ready))
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var history = await (from entry in db.Audit.AsNoTracking()
                             join author in db.Accounts.AsNoTracking() on entry.ActorId equals author.Id
                             where entry.CompanyId == Company && entry.BranchId == Branch && entry.EntityId == id
                                 && (entry.Action == "sst.autorizacao_conceder" || entry.Action == "sst.autorizacao_revisar"
                                     || entry.Action == "sst.autorizacao_revogar" || entry.Action == "sst.autorizacao_inicial")
                             orderby entry.Created descending, entry.Id descending
                             select new SstRelationshipHistory(entry.Action, author.Name, entry.Created, entry.Detail)).Take(100).ToArrayAsync(ct);
        audit.Log(id, "sst.autorizacao_consultar");
        await db.SaveChangesAsync(ct);
        return new(item, history);
    }

    public async Task<SstClinicalPreview> PreviewAsync(Guid? id, SstClinicalInput input, CancellationToken ct)
    {
        Require();
        var data = await ValidateAsync(id, input, ct);
        return new(data.AccountName, data.Person.Name, data.Person.Credential, data.Review.Scope, Validator(), data.Review.ExpiresOn,
            Protector.Protect(JsonSerializer.Serialize(data.Review), TimeSpan.FromMinutes(10)));
    }

    public async Task<Guid> ApproveAsync(Guid? id, SstClinicalConfirmation input, CancellationToken ct, Guid? fromProfessional = null)
    {
        Require();
        var review = ReadProof(input.Proof);
        if (review.Actor != Actor || review.Company != Company || review.Branch != Branch || review.Grant != id) throw new AccessDenied();
        if (fromProfessional.HasValue && review.Professional != fromProfessional) throw new InvalidData("Revise a autorização para o profissional de origem.");
        await LockAsync(ct);
        var replay = await Grants.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == review.Operation, ct);
        if (replay is not null)
        {
            if (replay.AccountId != review.Account || replay.ProfessionalId != review.Professional || replay.RevokedAt.HasValue
                || id.HasValue && replay.Id != id || replay.Scope != review.Scope || replay.ExpiresOn != review.ExpiresOn)
                throw new ConcurrentEdit("A confirmação já foi utilizada em outra revisão.");
            return replay.Id;
        }
        var data = await ValidateAsync(id, new(review.Account, review.Professional, review.Scope, review.ExpiresOn, review.GrantVersion, review.Operation), ct);
        if (data.Review != review) throw new ConcurrentEdit("Os dados mudaram desde a revisão. Confira a autorização novamente.");
        return await PersistAsync(data, id.HasValue ? "sst.autorizacao_revisar" : "sst.autorizacao_conceder", ct);
    }

    public async Task<Guid> BootstrapAsync(SstClinicalInput input, CancellationToken ct)
    {
        if (db.ProductSlug != "sst") throw new AccessDenied();
        access.RequireAdmin();
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct) || !await DbScope.BranchAdministratorAsync(db, Company, Branch, Actor, ct))
            throw new AccessDenied();
        var administrators = await (from member in Members.AsNoTracking()
                                    join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
                                    where member.Active && account.Active && member.Role == Roles.Administrator
                                    select new { member.AccountId, member.Permissions }).ToArrayAsync(ct);
        foreach (var admin in administrators.Where(item => item.Permissions.Contains(Permission.Clinical)))
            if (!(await SstClinicalAccess.RestrictedBranchesAsync(db, admin.AccountId, ct)).Contains(Branch))
                throw new InvalidData("Já existe um administrador com acesso clínico vigente na filial.");
        var existing = await Grants.SingleOrDefaultAsync(row => row.AccountId == input.Account, ct);
        var data = await ValidateAsync(existing?.Id, input with { Version = existing?.Version ?? 0 }, ct);
        if (data.Member.Role != Roles.Administrator) throw new InvalidData("Selecione outro administrador ativo da filial para a concessão inicial.");
        return await PersistAsync(data, "sst.autorizacao_inicial", ct);
    }

    private async Task<Guid> PersistAsync(Candidate data, string action, CancellationToken ct)
    {
        var review = data.Review;
        var grant = data.Existing ?? new SstClinicalGrant { CompanyId = Company, BranchId = Branch, AccountId = data.Member.AccountId };
        if (data.Existing is null)
        {
            var next = (await Grants.Select(row => (int?)row.Number).MaxAsync(ct) ?? 0) + 1;
            if (next > ushort.MaxValue) throw new InvalidData("A sequência de autorizações chegou ao limite.");
            grant.Number = (ushort)next;
            db.SstClinicalGrants.Add(grant);
        }
        else grant.Version++;
        grant.ProfessionalId = data.Person.Id;
        grant.Professional = data.Person.Name;
        grant.Credential = data.Person.Credential;
        grant.Scope = review.Scope;
        grant.Validator = Validator();
        grant.ValidatedAt = DateTimeOffset.UtcNow;
        grant.ExpiresOn = review.ExpiresOn;
        grant.RevokedAt = null;
        grant.OperationId = review.Operation;
        if (!data.Member.Permissions.Contains(Permission.Clinical))
        {
            data.Member.Permissions = [.. data.Member.Permissions, Permission.Clinical];
            data.Member.Version++;
        }
        audit.Log(grant.Id, action,
            detail: $"Acesso clínico da filial com vigência até {grant.ExpiresOn:dd/MM/yyyy}.");
        await db.SaveChangesAsync(ct);
        return grant.Id;
    }

    public async Task RevokeAsync(Guid id, SstClinicalRevocation input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var grant = await FindAsync(id, ct);
        if (grant.AccountId == Actor) throw new AccessDenied();
        if (grant.Version != input.Version) throw new ConcurrentEdit();
        if (grant.RevokedAt.HasValue) return;
        var reason = CompanyService.Text(input.Reason, "Motivo da revogação", 400);
        var member = await Members.SingleAsync(row => row.AccountId == grant.AccountId, ct);
        grant.RevokedAt = DateTimeOffset.UtcNow;
        grant.Version++;
        if (member.Permissions.Contains(Permission.Clinical))
        {
            member.Permissions = member.Permissions.Where(permission => permission != Permission.Clinical).ToArray();
            member.Version++;
        }
        audit.Log(id, "sst.autorizacao_revogar", detail: reason);
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<Selection> Rows()
    {
        var today = SstTrainings.Today;
        return from grant in Grants.AsNoTracking()
               join member in Members.AsNoTracking() on grant.AccountId equals member.AccountId
               join account in db.Accounts.AsNoTracking() on grant.AccountId equals account.Id
               join person in Professionals.AsNoTracking() on grant.ProfessionalId equals person.Id
               select new Selection { Grant = grant, Account = account.Name, Ready = account.Active && member.Active && person.Active
                   && person.Category == SstClinicalGrant.ClinicalCategory && person.ClientUnitId == null && person.Credential == grant.Credential
                   && (person.ExpiresOn == null || person.ExpiresOn >= today) };
    }

    private async Task<Candidate> ValidateAsync(
        Guid? id, SstClinicalInput input, CancellationToken ct)
    {
        if (input.Account is not Guid account || input.Professional is not Guid personId || input.ExpiresOn is not DateOnly expires)
            throw new InvalidData("Informe a conta, o profissional e o fim da vigência.");
        if (account == Actor) throw new AccessDenied();
        var today = SstTrainings.Today;
        if (expires < today) throw new InvalidData("Informe uma vigência atual ou futura.");
        var scope = CompanyService.Text(input.Scope, "Escopo clínico", 400);
        var operation = input.Operation is Guid value && value != Guid.Empty ? value : Guid.NewGuid();
        var grant = id.HasValue ? await FindAsync(id.Value, ct) : null;
        if (grant is not null && grant.AccountId != account) throw new InvalidData("A conta é definida na primeira concessão.");
        if ((grant?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        var member = await Members.SingleOrDefaultAsync(row => row.AccountId == account && row.Active, ct) ?? throw new MissingRecord();
        var name = await db.Accounts.AsNoTracking().Where(row => row.Id == member.AccountId && row.Active).Select(row => row.Name).SingleOrDefaultAsync(ct)
            ?? throw new MissingRecord();
        var person = await Professionals.AsNoTracking().SingleOrDefaultAsync(row => row.Id == personId, ct) ?? throw new MissingRecord();
        if (!person.Active || person.Category != SstClinicalGrant.ClinicalCategory || person.ClientUnitId.HasValue
            || person.Credential.Length == 0 || person.ExpiresOn < expires)
            throw new InvalidData("Selecione um profissional de Medicina ativo, habilitado para toda a filial e com credencial válida durante a vigência.");
        if (grant is null && await Grants.AnyAsync(row => row.AccountId == account, ct))
            throw new InvalidData("Esta conta já tem uma ficha de autorização. Revise a ficha existente.");
        if (await Grants.AnyAsync(row => row.ProfessionalId == personId && row.AccountId != account && row.RevokedAt == null && row.ExpiresOn >= today, ct))
            throw new InvalidData("Este profissional já está vinculado a outra conta com autorização vigente.");
        return new(new(Actor, Company, Branch, id, account, person.Id, input.Version, member.Version, person.Version, scope, expires, operation), grant, member, name, person);
    }

    private Review ReadProof(string? proof)
    {
        if (proof is null || proof.Length > 4096) throw new InvalidData("Revise a autorização antes de confirmar.");
        try { return JsonSerializer.Deserialize<Review>(Protector.Unprotect(proof)) ?? throw new InvalidData("Revise a autorização antes de confirmar."); }
        catch (CryptographicException) { throw new InvalidData("A revisão expirou ou ficou indisponível. Revise os dados novamente."); }
        catch (JsonException) { throw new InvalidData("A revisão ficou indisponível. Revise os dados novamente."); }
    }

    private async Task<SstClinicalGrant> FindAsync(Guid id, CancellationToken ct) =>
        await Grants.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        var issuer = await Members.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == Actor && row.Active && row.Role == Roles.Administrator, ct);
        if (issuer?.Permissions.Contains(Permission.Clinical) != true || (await SstClinicalAccess.RestrictedBranchesAsync(db, Actor, ct)).Contains(Branch))
            throw new AccessDenied();
    }

    private string Validator() => access.User.Name[..Math.Min(access.User.Name.Length, 150)];
}
