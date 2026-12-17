using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateCustomerInvitation(Guid Operation, string? Name, string? Email, Guid? Place, bool Send, int Version = 0);
public sealed record ClimateCustomerAccessRow(Guid Id, string Name, string Email, Guid? PlaceId, string? Place,
    DateTimeOffset InviteExpires, DateTimeOffset? Activated, DateTimeOffset? LastLogin, DateTimeOffset? Revoked, int Version)
{
    public string Status => Revoked.HasValue ? "Revogado" : Activated.HasValue ? "Ativo" : InviteExpires <= DateTimeOffset.UtcNow ? "Expirado" : "Convidado";
}
public sealed record ClimateCustomerLogin(string Secret, DateTimeOffset Expires);
public sealed record ClimateCustomerHeader(Guid ClientId, string Client, string Company, string Branch);
public sealed record ClimateCustomerAccessList(ClimateCustomerHeader Header, IReadOnlyList<ClimateCustomerAccessRow> Rows, int Page, bool More);

public sealed partial class ClimateCustomerSpace(TonniDb db, Access access, AccessService audit, Product product, IDataProtectionProvider protection)
{
    public const string Path = "/espaco-cliente";
    public const int PageSize = 25;

    public static bool CanManage(AllowedUnit unit) => unit.Administrator && ClimatePermissions.CanManageClients(unit) && unit.Can(Permission.Operations);
    public static string LoginPath(Guid client) => $"{Path}/{client:D}/entrar";

    private IQueryable<T> Scoped<T>(IQueryable<T> rows, Guid company, Guid branch) where T : class, IBranchRecord =>
        rows.IgnoreQueryFilters().Where(row => row.CompanyId == company && row.BranchId == branch);

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private IQueryable<ClimateCustomerAccess> Accesses(Guid client) =>
        Local(db.ClimateCustomerAccesses).Where(row => row.ClientUnitId == client);

    public void Require()
    {
        EnsureProduct();
        if (!CanManage(access.Unit)) throw new AccessDenied();
    }

    private void EnsureProduct()
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
    }

    public async Task<ClimateCustomerHeader> CustomerAsync(Guid client, CancellationToken ct)
    {
        Require();
        return await ReadCustomerAsync(access.CompanyId, access.BranchId, client, ct) ?? throw new MissingRecord();
    }

    public async Task<IReadOnlyList<ClimateChoice>> LocationsAsync(Guid client, CancellationToken ct)
    {
        await CustomerAsync(client, ct);
        return await Local(db.ClimatePlaces).AsNoTracking().Where(row => row.ClientUnitId == client && row.Active)
            .OrderBy(row => row.Name).Select(row => new ClimateChoice(row.Id, row.Name)).ToListAsync(ct);
    }

    private IQueryable<ClimateCustomerAccessRow> AccessRows(IQueryable<ClimateCustomerAccess> members) =>
        from row in members
        join place in Local(db.ClimatePlaces).AsNoTracking() on
            new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.PlaceId }
            equals new { place.CompanyId, place.BranchId, place.ClientUnitId, Id = (Guid?)place.Id } into places
        from place in places.DefaultIfEmpty()
        orderby row.Name, row.Id
        select new ClimateCustomerAccessRow(row.Id, row.Name, row.Email, row.PlaceId, place == null ? null : place.Name,
            row.InviteExpires, row.ActivatedAt, row.LastLogin, row.RevokedAt, row.Version);

    public async Task<ClimateCustomerAccessList> MembersAsync(Guid client, int page, CancellationToken ct)
    {
        var header = await CustomerAsync(client, ct);
        page = PageNumber(page);
        var rows = await AccessRows(Accesses(client).AsNoTracking())
            .Skip((page - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        return new(header, rows.Take(PageSize).ToArray(), page, rows.Count > PageSize);
    }

    public async Task<ClimateCustomerAccessRow> MemberAsync(Guid client, Guid id, CancellationToken ct)
    {
        await CustomerAsync(client, ct);
        return await AccessRows(Accesses(client).AsNoTracking().Where(row => row.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
    }

    public async Task<Guid> SaveAsync(Guid client, Guid? id, ClimateCustomerInvitation input, string? origin, CancellationToken ct)
    {
        await LockManagementAsync(client, ct);
        var name = CompanyService.Text(input.Name, "Nome", 150);
        var email = Email(input.Email) ?? throw new InvalidData("Informe um e-mail válido para o convite.");
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o envio do convite.");
        var row = await Accesses(client).SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue)
        {
            if (row is null) throw new MissingRecord();
            if (row.Version != input.Version || row.RevokedAt.HasValue) throw new ConcurrentEdit();
            if (row.Email != email) throw new InvalidData("O e-mail é definido no convite. Para trocar o destinatário, revogue o acesso e convide o novo e-mail.");
            if (input.Send) throw new InvalidData("Use a opção de renovar o convite para enviar um novo e-mail.");
        }
        else if (row is not null)
        {
            if (row.Name == name && row.Email == email && row.PlaceId == input.Place && row.RevokedAt is null) return key;
            throw new ConcurrentEdit("Este identificador já foi utilizado.");
        }
        if (input.Place.HasValue && !await AvailablePlaceAsync(access.CompanyId, access.BranchId, client, input.Place, ct))
            throw new InvalidData("Selecione um local ativo deste cliente na filial.");
        var now = DateTimeOffset.UtcNow;
        if (row is null)
        {
            if (await Accesses(client).AnyAsync(row => row.Email == email, ct))
                throw new InvalidData("Já existe um acesso para este e-mail. Consulte a lista de acessos do cliente.");
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId, ClientUnitId = client, Email = email,
                InvitedAt = now, InviteExpires = now.AddDays(7), Name = name, PlaceId = input.Place };
            if (input.Send) QueueInvitation(row, origin, now);
            db.ClimateCustomerAccesses.Add(row);
            audit.Log(key, "clima.espaco_convidar");
        }
        else
        {
            if (row.PlaceId != input.Place)
            {
                await RevokeSessionsAsync(row, ct);
                ClearCode(row);
            }
            row.PlaceId = input.Place;
            row.Name = name;
            row.Version++;
            audit.Log(key, "clima.espaco_acesso_editar");
        }
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetAsync(Guid client, Guid id, int version, bool reopen, bool send, string? origin, CancellationToken ct)
    {
        await LockManagementAsync(client, ct);
        var row = await Accesses(client).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        var now = DateTimeOffset.UtcNow;
        if (reopen)
        {
            if (row.ActivatedAt.HasValue && row.RevokedAt is null) throw new InvalidData("O acesso já está ativo. O usuário pode solicitar um link na tela de entrada.");
            if (!await AvailablePlaceAsync(row.CompanyId, row.BranchId, client, row.PlaceId, ct))
                throw new InvalidData("Restaure o local antes de renovar o acesso.");
            row.RevokedAt = null;
            row.ActivatedAt = null;
            row.InvitedAt = now;
            row.InviteExpires = now.AddDays(7);
            if (send) QueueInvitation(row, origin, now);
        }
        else
        {
            if (row.RevokedAt.HasValue) return;
            row.RevokedAt = now;
        }
        ClearCode(row);
        await RevokeSessionsAsync(row, ct);
        row.Version++;
        audit.Log(id, reopen ? "clima.espaco_convite_renovar" : "clima.espaco_acesso_revogar");
        await db.SaveChangesAsync(ct);
    }

    public async Task RequestLoginAsync(Guid client, string? supplied, string? origin, CancellationToken ct)
    {
        EnsureProduct();
        var email = Email(supplied);
        if (email is null || string.IsNullOrWhiteSpace(origin)) return;
        var candidate = await db.ClimateCustomerAccesses.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.ClientUnitId == client && row.Email == email && row.RevokedAt == null)
            .Select(row => new { row.Id, row.CompanyId, row.BranchId }).SingleOrDefaultAsync(ct);
        if (candidate is null) return;

        await using var owned = await StartTransactionAsync(ct);
        if (!await DbScope.LockActiveBranchAsync(db, candidate.CompanyId, candidate.BranchId, ct)) return;
        var now = DateTimeOffset.UtcNow;
        var row = await Scoped(db.ClimateCustomerAccesses, candidate.CompanyId, candidate.BranchId)
            .SingleOrDefaultAsync(row => row.Id == candidate.Id && row.ClientUnitId == client && row.Email == email, ct);
        if (!Eligible(row, now) || row!.LoginRequested >= now.AddMinutes(-2) || !await AvailableAsync(row, ct)) return;
        var code = DocumentShareTokens.Create();
        row.LoginHash = DocumentShareTokens.Hash(code);
        row.LoginExpires = now.AddMinutes(15);
        row.LoginRequested = now;
        var href = origin + product.Prefix + LoginPath(client) + "#acesso=" + code;
        IdentityOutbox.Add(db, protection, new(row.Email, "Seu link de entrada · Tonni Climatização",
            $"Use o link para entrar no Espaço do Cliente: {href}\r\nO link vale por 15 minutos e pode ser usado uma vez."), row.LoginExpires.Value, now);
        PublicAudit(row, "clima.espaco_entrada_solicitar");
        await db.SaveChangesAsync(ct);
        if (owned is not null) await owned.CommitAsync(ct);
    }

    public async Task<ClimateCustomerLogin?> SignInAsync(Guid client, string? code, string? previous, CancellationToken ct)
    {
        EnsureProduct();
        if (!DocumentShareTokens.IsCode(code)) return null;
        var hash = DocumentShareTokens.Hash(code!);
        var candidate = await db.ClimateCustomerAccesses.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.ClientUnitId == client && row.LoginHash == hash)
            .Select(row => new { row.Id, row.CompanyId, row.BranchId }).SingleOrDefaultAsync(ct);
        if (candidate is null) return null;
        await using var owned = await StartTransactionAsync(ct);
        if (!await DbScope.LockActiveBranchAsync(db, candidate.CompanyId, candidate.BranchId, ct)) return null;
        var row = await Scoped(db.ClimateCustomerAccesses, candidate.CompanyId, candidate.BranchId)
            .SingleOrDefaultAsync(row => row.Id == candidate.Id && row.ClientUnitId == client && row.LoginHash == hash, ct);
        var now = DateTimeOffset.UtcNow;
        if (!Eligible(row, now) || row!.LoginExpires is null || row.LoginExpires <= now || !await AvailableAsync(row, ct)) return null;
        row.ActivatedAt ??= now;
        row.LastLogin = now;
        ClearCode(row);
        if (DocumentShareTokens.IsCode(previous))
        {
            var priorHash = DocumentShareTokens.Hash(previous!);
            await Scoped(db.ClimateCustomerSessions, row.CompanyId, row.BranchId)
                .Where(session => session.ClientUnitId == client && session.Hash == priorHash && !session.Revoked)
                .ExecuteUpdateAsync(change => change.SetProperty(session => session.Revoked, true), ct);
        }
        await Scoped(db.ClimateCustomerSessions, row.CompanyId, row.BranchId)
            .Where(session => session.AccessId == row.Id && (session.Expires <= now || session.Revoked)).ExecuteDeleteAsync(ct);
        var secret = DocumentShareTokens.Create();
        var expires = now.AddHours(8);
        db.ClimateCustomerSessions.Add(new() { Hash = DocumentShareTokens.Hash(secret), CompanyId = row.CompanyId, BranchId = row.BranchId,
            ClientUnitId = client, AccessId = row.Id, Expires = expires });
        PublicAudit(row, "clima.espaco_entrar");
        await db.SaveChangesAsync(ct);
        if (owned is not null) await owned.CommitAsync(ct);
        return new(secret, expires);
    }

    public async Task SignOutAsync(Guid client, string? token, CancellationToken ct)
    {
        EnsureProduct();
        if (!DocumentShareTokens.IsCode(token)) return;
        var hash = DocumentShareTokens.Hash(token!);
        var candidate = await SessionRows(client, hash).AsNoTracking().Select(row => new { row.CompanyId, row.BranchId }).SingleOrDefaultAsync(ct);
        if (candidate is null) return;
        await using var owned = await StartTransactionAsync(ct);
        if (!await DbScope.LockActiveBranchAsync(db, candidate.CompanyId, candidate.BranchId, ct)) return;
        var row = await SessionRows(client, hash).SingleOrDefaultAsync(ct);
        if (row is null) return;
        row.Revoked = true;
        var member = await Scoped(db.ClimateCustomerAccesses, row.CompanyId, row.BranchId)
            .SingleAsync(item => item.ClientUnitId == client && item.Id == row.AccessId, ct);
        PublicAudit(member, "clima.espaco_sair");
        await db.SaveChangesAsync(ct);
        if (owned is not null) await owned.CommitAsync(ct);
    }

    private IQueryable<ClimateCustomerSession> SessionRows(Guid client, string hash) =>
        db.ClimateCustomerSessions.IgnoreQueryFilters().Where(row => row.ClientUnitId == client && row.Hash == hash && !row.Revoked);

    private async Task LockManagementAsync(Guid client, CancellationToken ct)
    {
        Require();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        await CustomerAsync(client, ct);
    }

    private Task<ClimateCustomerHeader?> ReadCustomerAsync(Guid company, Guid branch, Guid client, CancellationToken ct) =>
        (from unit in Scoped(db.ClientUnits, company, branch).AsNoTracking()
         join customer in db.Clients.IgnoreQueryFilters().AsNoTracking() on new { unit.CompanyId, Id = unit.ClientId } equals new { customer.CompanyId, customer.Id }
         join location in db.Branches.IgnoreQueryFilters().AsNoTracking() on new { unit.CompanyId, Id = unit.BranchId } equals new { location.CompanyId, location.Id }
         join owner in db.Companies.IgnoreQueryFilters().AsNoTracking() on unit.CompanyId equals owner.Id
         where unit.Id == client && unit.Active && location.Active
         select new ClimateCustomerHeader(unit.Id, customer.Name, owner.Name, location.Name)).SingleOrDefaultAsync(ct);

    private async Task<bool> AvailableAsync(ClimateCustomerAccess row, CancellationToken ct) =>
        await ReadCustomerAsync(row.CompanyId, row.BranchId, row.ClientUnitId, ct) is not null
        && await AvailablePlaceAsync(row.CompanyId, row.BranchId, row.ClientUnitId, row.PlaceId, ct);

    private Task<bool> AvailablePlaceAsync(Guid company, Guid branch, Guid client, Guid? place, CancellationToken ct) => !place.HasValue
        ? Task.FromResult(true)
        : Scoped(db.ClimatePlaces, company, branch).AsNoTracking().AnyAsync(row => row.Id == place && row.ClientUnitId == client && row.Active, ct);

    private static bool Eligible(ClimateCustomerAccess? row, DateTimeOffset now) =>
        row is { RevokedAt: null } && (row.ActivatedAt.HasValue || row.InviteExpires > now);

    private static string? Email(string? supplied)
    {
        var value = supplied?.Trim().ToLowerInvariant();
        return DocumentShareTokens.IsEmail(value) ? value : null;
    }

    private static int PageNumber(int page) => Math.Clamp(page, 1, 10000);

    private static void ClearCode(ClimateCustomerAccess row)
    {
        row.LoginHash = null;
        row.LoginExpires = null;
    }

    private Task RevokeSessionsAsync(ClimateCustomerAccess row, CancellationToken ct) =>
        Scoped(db.ClimateCustomerSessions, row.CompanyId, row.BranchId).Where(session => session.AccessId == row.Id && !session.Revoked)
            .ExecuteUpdateAsync(change => change.SetProperty(session => session.Revoked, true), ct);

    private void QueueInvitation(ClimateCustomerAccess row, string? origin, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(origin)) throw new InvalidData("Configure o endereço público para enviar o convite por e-mail.");
        var href = origin + product.Prefix + LoginPath(row.ClientUnitId);
        IdentityOutbox.Add(db, protection, new(row.Email, "Convite para o Espaço do Cliente · Tonni Climatização",
            $"Olá, {row.Name}. Seu acesso foi autorizado. Abra {href} e solicite o link de entrada com este e-mail.\r\nAtive seu acesso em até sete dias."), row.InviteExpires, now);
    }

    private void PublicAudit(ClimateCustomerAccess row, string action) =>
        db.Audit.Add(new Audit { CompanyId = row.CompanyId, BranchId = row.BranchId, EntityId = row.Id, ActorId = Guid.Empty,
            Action = action, Result = "permitido", Created = DateTimeOffset.UtcNow });

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> StartTransactionAsync(CancellationToken ct) =>
        db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
}
