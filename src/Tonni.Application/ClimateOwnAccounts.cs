using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateOwnAccountInput(Guid Operation, int Version, string? Business, int PlannedPoints, string? Owner,
    string? Email, string? WhatsApp = null, bool WhatsAppConsent = false, bool Renew = false);

public sealed record ClimateOwnAccountRow
{
    public Guid Id { get; init; }
    public ushort Number { get; init; }
    public string Business { get; init; } = "";
    public string Owner { get; init; } = "";
    public string Email { get; init; } = "";
    public int PlannedPoints { get; init; }
    public string? WhatsApp { get; init; }
    public bool WhatsAppConsent { get; init; }
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset Expires { get; init; }
    public DateTimeOffset? Accepted { get; init; }
    public DateTimeOffset? Cancelled { get; init; }
    public DateTimeOffset? AssistanceGranted { get; init; }
    public int Version { get; init; }
    public string Code => RecordCode.Format(Number, "CP");
    public string Situation => Accepted.HasValue ? "Ativada" : Cancelled.HasValue ? "Cancelada"
        : Expires <= DateTimeOffset.UtcNow ? "Convite expirado" : "Aguardando aceite";
}
public sealed record ClimateOwnAccountPage(IReadOnlyList<ClimateOwnAccountRow> Rows, string View, int Pending, int Active, int History, int Page, bool More);
public sealed record ClimateOwnAccountInvitation(string Business, string Provider, string Owner, int PlannedPoints);

public sealed class ClimateOwnAccounts(TonniDb db, Access access, AccessService audit, Product product, IDataProtectionProvider protection)
{
    public const string Path = "/conta-propria";
    public const string Title = "Conta própria";
    public const string Pending = "em-andamento";
    public const string Active = "ativadas";
    public const string History = "historico";
    private const string Prefix = "CP";
    private const int PageSize = 25;

    public static bool CanManage(AllowedUnit unit) => ClimateCustomerSpace.CanManage(unit);

    private IQueryable<ClimateOwnAccount> Local => db.ClimateOwnAccounts
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public void Require()
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        if (!CanManage(access.Unit)) throw new AccessDenied();
    }

    private IQueryable<ClimateOwnAccountRow> Rows() =>
        from row in Local.AsNoTracking()
        join invite in db.Invitations.IgnoreQueryFilters().AsNoTracking() on
            new { CompanyId = row.TargetCompanyId, BranchId = row.TargetBranchId, Id = row.InvitationId }
            equals new { invite.CompanyId, invite.BranchId, invite.Id }
        select new ClimateOwnAccountRow
        {
            Id = row.Id, Number = row.Number, Business = row.Business, Owner = invite.InvitedName!, Email = invite.Email,
            PlannedPoints = row.PlannedPoints, WhatsApp = row.WhatsApp, WhatsAppConsent = row.WhatsAppConsent, Created = row.Created,
            Expires = invite.Expires, Accepted = invite.Accepted, Cancelled = invite.Revoked, AssistanceGranted = row.AssistanceGrantedAt,
            Version = row.Version
        };

    public async Task<ClimateOwnAccountPage> ListAsync(string? view, string? search, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var rows = Rows();
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, Prefix);
            rows = rows.Where(row => row.Number == number || row.Business.Contains(term) || row.Owner.Contains(term) || row.Email.Contains(term));
        }
        var now = DateTimeOffset.UtcNow;
        var active = rows.Where(row => row.Accepted != null);
        var pending = rows.Where(row => row.Accepted == null && row.Cancelled == null && row.Expires > now);
        var history = rows.Where(row => row.Accepted == null && (row.Cancelled != null || row.Expires <= now));
        var selected = view switch
        {
            Active => active,
            History => history,
            null or "" or Pending => pending,
            _ => throw new InvalidData("Selecione uma situação da conta.")
        };
        var size = Math.Clamp(page, 1, 10000);
        var entries = await selected.OrderByDescending(row => row.Number).Skip((size - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        var result = new ClimateOwnAccountPage(entries.Take(PageSize).ToArray(), string.IsNullOrEmpty(view) ? Pending : view,
            await pending.CountAsync(ct), await active.CountAsync(ct), await history.CountAsync(ct), size, entries.Length > PageSize);
        audit.Log(access.BranchId, "clima.conta_propria_listar");
        await db.SaveChangesAsync(ct);
        return result;
    }

    public async Task<ClimateOwnAccountRow> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Rows().SingleOrDefaultAsync(entry => entry.Id == id, ct) ?? throw new MissingRecord();
        audit.Log(id, "clima.conta_propria_consultar");
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateOwnAccountInput input, string? origin, bool development, CancellationToken ct)
    {
        Require();
        var key = id ?? input.Operation;
        if (key == Guid.Empty || input.PlannedPoints < 1) throw new InvalidData("Informe ao menos um ponto previsto e identifique o envio.");
        var business = AppearanceService.SingleLine(input.Business, "Nome do negócio", 150, required: true);
        var owner = AppearanceService.SingleLine(input.Owner, "Nome do responsável", 150, required: true);
        if (owner.Length < 2) throw new InvalidData("Informe o nome completo do responsável.");
        var email = CompanyService.Email(input.Email);
        var phone = Phone(input.WhatsApp);
        if (input.WhatsAppConsent && phone is null) throw new InvalidData("Informe um telefone para registrar a autorização de WhatsApp.");

        await using var transaction = await BeginAsync(ct);
        await LockSourceAsync(ct);
        var row = await Local.SingleOrDefaultAsync(entry => entry.Id == key, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        var invite = row is null ? null : await LockInvitationAsync(row, ct);
        if (invite is not null && row is not null)
        {
            if (!id.HasValue)
            {
                if (row.Business == business && invite.InvitedName == owner && invite.Email == email &&
                    row.PlannedPoints == input.PlannedPoints && row.WhatsApp == phone && row.WhatsAppConsent == input.WhatsAppConsent)
                    return key;
                throw new ConcurrentEdit("Este envio já foi usado para outra solicitação.");
            }
            if (row.Version != input.Version || invite.Accepted.HasValue || invite.Revoked.HasValue)
                throw new ConcurrentEdit("O convite mudou ou a conta já foi ativada.");
            if (invite.Email != email) throw new InvalidData("Cancele a solicitação e crie outra para trocar o e-mail do responsável.");
        }
        if (await (from previous in Local.AsNoTracking()
                   join ownerInvite in db.Invitations.IgnoreQueryFilters().AsNoTracking()
                       on new { CompanyId = previous.TargetCompanyId, Id = previous.InvitationId }
                       equals new { ownerInvite.CompanyId, ownerInvite.Id }
                   where previous.Id != key && previous.Business == business && ownerInvite.Email == email && ownerInvite.Revoked == null
                   select previous.Id).AnyAsync(ct))
            throw new ConcurrentEdit("Já existe uma solicitação para esse negócio e e-mail nesta filial. Abra a ficha existente.");

        var now = DateTimeOffset.UtcNow;
        var action = id.HasValue ? "clima.conta_propria_editar" : "clima.conta_propria_criar";
        var renew = row is null || input.Renew;
        string? publicOrigin;
        try { publicOrigin = renew ? DocumentShareTokens.Origin(origin, development, Title) : null; }
        catch (InvalidOperationException) { throw new InvalidData("Configure o endereço público de Climatização para enviar convites."); }
        if (row is null)
        {
            var last = await Local.MaxAsync(entry => (int?)entry.Number, ct) ?? 0;
            if (last == ushort.MaxValue) throw new InvalidData("A sequência de contas desta filial atingiu o limite.");
            var tenant = new Company { Name = business };
            var unit = new Branch { CompanyId = tenant.Id, Name = "Matriz", Headquarters = true };
            invite = new Invitation { CompanyId = tenant.Id, BranchId = unit.Id, Email = email, Role = Roles.Administrator,
                Permissions = Permission.Standard };
            row = new ClimateOwnAccount { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId,
                AuthorId = access.User.Id, Provider = access.Unit.Company, TargetCompanyId = tenant.Id, TargetBranchId = unit.Id,
                InvitationId = invite.Id, Number = (ushort)(last + 1), Created = now };
            db.AddRange(tenant, unit, invite, row);
            db.ClimateReferences.AddRange(ClimateReference.TypesFor(unit));
        }
        else
        {
            if (row.Business != business)
            {
                var tenant = await db.Companies.IgnoreQueryFilters().SingleAsync(entry => entry.Id == row.TargetCompanyId, ct);
                tenant.Name = business;
                tenant.Version++;
            }
            row.Version++;
        }

        row.Business = business;
        row.PlannedPoints = input.PlannedPoints;
        row.WhatsApp = phone;
        row.WhatsAppConsent = input.WhatsAppConsent;
        invite!.InvitedName = owner;
        if (publicOrigin is not null)
        {
            var token = IdentitySecurity.Token();
            invite.TokenHash = IdentitySecurity.Hash(token);
            invite.Expires = now.AddDays(7);
            var url = publicOrigin + product.Prefix + "/ativar?codigo=" + token;
            IdentityOutbox.Add(db, protection, new(email, "Ative sua conta própria no Tonni Climatização",
                $"Olá, {owner}. {row.Provider} preparou a conta de {business} no Tonni Climatização. Confira os {row.PlannedPoints} pontos previstos e ative a conta em {url}. O convite vale por sete dias."),
                invite.Expires, now);
        }
        audit.Log(key, id.HasValue && renew ? "clima.conta_propria_renovar" : action);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return key;
    }

    public async Task CancelAsync(Guid id, int version, CancellationToken ct)
    {
        Require();
        await using var transaction = await BeginAsync(ct);
        await LockSourceAsync(ct);
        var row = await Local.SingleOrDefaultAsync(entry => entry.Id == id, ct) ?? throw new MissingRecord();
        var invite = await LockInvitationAsync(row, ct);
        if (row.Version != version || invite.Accepted.HasValue) throw new ConcurrentEdit("A solicitação mudou ou a conta já foi ativada.");
        if (invite.Revoked.HasValue) return;
        invite.Revoked = DateTimeOffset.UtcNow;
        row.Version++;
        audit.Log(id, "clima.conta_propria_cancelar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    private async Task<Invitation> LockInvitationAsync(ClimateOwnAccount row, CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, row.TargetCompanyId, row.TargetBranchId, ct)) throw new MissingRecord();
        return await DbScope.TeamInviteForUpdateAsync(db, row.TargetCompanyId, row.InvitationId, ct) ?? throw new MissingRecord();
    }

    private async Task LockSourceAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        if (!await SourceAdministratorAsync(db, access.CompanyId, access.BranchId, access.User.Id, ct)) throw new AccessDenied();
    }

    private static async Task<bool> SourceAdministratorAsync(TonniDb db, Guid company, Guid branch, Guid actor, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("vinculo")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND account_id = {{2}} AND active = TRUE FOR SHARE";
        var members = await db.Memberships.FromSqlRaw(sql, company.ToString("D"), branch.ToString("D"), actor.ToString("D"))
            .IgnoreQueryFilters().AsNoTracking().ToArrayAsync(ct);
        var member = members.SingleOrDefault();
        return member is not null && CanManage(new(member.CompanyId, "", member.BranchId, "", member.Role, member.Permissions, false));
    }

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginAsync(CancellationToken ct) =>
        db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;

    private static string? Phone(string? input)
    {
        var value = AppearanceService.SingleLine(input, "Telefone", 25, required: false);
        if (value.Length == 0) return null;
        var digits = value.StartsWith('+') ? value[1..] : value;
        var phone = ClientDirectory.WhatsAppPhone(value);
        if (phone is null || !digits.All(character => char.IsAsciiDigit(character) || character is ' ' or '(' or ')' or '-' or '.'))
            throw new InvalidData("Informe um telefone válido com DDD.");
        return phone;
    }

    // These entry points are called by activation after matching the secret against the standard owner invitation.
    public static Task<ClimateOwnAccount?> ForInvitationAsync(TonniDb db, Invitation invite, CancellationToken ct) =>
        db.ProductSlug != "climatizacao" ? Task.FromResult<ClimateOwnAccount?>(null)
            : db.ClimateOwnAccounts.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row => row.TargetCompanyId == invite.CompanyId
                && row.TargetBranchId == invite.BranchId && row.InvitationId == invite.Id, ct);

    public static async Task<ClimateOwnAccountInvitation?> PreviewInvitationAsync(TonniDb db, string tokenHash, CancellationToken ct)
    {
        if (db.ProductSlug != "climatizacao") return null;
        var now = DateTimeOffset.UtcNow;
        return await (from invite in db.Invitations.IgnoreQueryFilters().AsNoTracking()
                      join row in db.ClimateOwnAccounts.IgnoreQueryFilters().AsNoTracking()
                          on new { invite.CompanyId, invite.BranchId, invite.Id }
                          equals new { CompanyId = row.TargetCompanyId, BranchId = row.TargetBranchId, Id = row.InvitationId }
                      where invite.TokenHash == tokenHash && invite.Accepted == null && invite.Revoked == null && invite.Expires > now
                      select new ClimateOwnAccountInvitation(row.Business, row.Provider, invite.InvitedName!, row.PlannedPoints))
            .SingleOrDefaultAsync(ct);
    }

    public static async Task GrantAssistanceAsync(TonniDb db, ClimateOwnAccount request, Guid owner, DateTimeOffset now, CancellationToken ct)
    {
        if (request.AuthorId == owner) return;
        if (!await SourceAdministratorAsync(db, request.CompanyId, request.BranchId, request.AuthorId, ct)) return;
        var requestSql = $"SELECT * FROM `{db.Table("conta_propria_clima")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR UPDATE";
        var locked = (await db.ClimateOwnAccounts.FromSqlRaw(requestSql, request.CompanyId.ToString("D"), request.BranchId.ToString("D"),
            request.Id.ToString("D")).IgnoreQueryFilters().ToArrayAsync(ct)).Single();
        db.Memberships.Add(new Membership { CompanyId = request.TargetCompanyId, BranchId = request.TargetBranchId,
            AccountId = request.AuthorId, Role = Roles.Technician,
            Permissions = [Permission.Operations, ClimatePermissions.IoTCustom, ClimatePermissions.OwnAccountInstallation,
                ClimatePermissions.ModulesRead, ClimatePermissions.ModulesPair, ClimatePermissions.ModulesConfigure,
                ClimatePermissions.DevicesRead, ClimatePermissions.DevicesConfigure] });
        locked.AssistanceGrantedAt = now;
        locked.Version++;
        db.Audit.Add(new Audit { CompanyId = request.TargetCompanyId, BranchId = request.TargetBranchId, ActorId = owner,
            EntityId = request.AuthorId, Action = "clima.conta_propria_autorizar_assistencia", Result = "permitido", Created = now });
    }
}
