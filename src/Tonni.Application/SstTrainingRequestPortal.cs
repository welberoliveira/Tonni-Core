using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstTrainingPassInput(Guid Establishment, int Days = 7, int Version = 0, Guid Operation = default);
public sealed record SstTrainingPassRow(Guid Id, Guid EstablishmentId, string Establishment, DateTimeOffset Created, DateTimeOffset Expires,
    DateTimeOffset? Revoked, Guid? TrainingId, int Version)
{
    public string Status => TrainingId.HasValue ? "Usado" : Revoked.HasValue ? "Revogado" : Expires <= DateTimeOffset.UtcNow ? "Vencido" : "Disponível";
    public bool CanChange => Status == "Disponível";
}
public sealed record SstTrainingPassSaved(Guid Id, string? Code);
public sealed record SstTrainingRequestForm(string Establishment, string Ticket);
public sealed record SstTrainingPublicInput(string? Name, string? Title, DateOnly? Day, string? Note);

public sealed class SstTrainingRequestPortal(TonniDb db, Access access, AccessService audit, SstStructure structure,
    SstTrainings training, IDataProtectionProvider protection, Product product)
{
    public const string Path = "/treinamentos/solicitacoes/codigos";
    public const string PublicPath = "/solicitar-treinamento";
    public const int PageSize = 25;
    private ITimeLimitedDataProtector Tickets => protection.CreateProtector("Tonni.SST.SolicitacaoTreinamento.v1").ToTimeLimitedDataProtector();

    private IQueryable<SstTrainingRequestPass> Local => db.SstTrainingRequestPasses.Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private IQueryable<SstTrainingPassRow> Describe(IQueryable<SstTrainingRequestPass> records) =>
        from row in records
        join site in db.SstEstablishments.AsNoTracking() on row.EstablishmentId equals site.Id
        select new SstTrainingPassRow(row.Id, site.Id, site.Name, row.Created, row.Expires, row.Revoked, row.TrainingId, row.Version);

    public async Task<SstTrainingPassRow[]> ListAsync(Guid? site, int page, CancellationToken ct)
    {
        training.RequireAdmin();
        var rows = Local.AsNoTracking();
        if (site.HasValue) rows = rows.Where(row => row.EstablishmentId == site);
        return await Describe(rows.OrderByDescending(row => row.Created).ThenBy(row => row.Id)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1)).ToArrayAsync(ct);
    }

    public async Task<SstTrainingPassRow> DetailAsync(Guid id, CancellationToken ct)
    {
        training.RequireAdmin();
        return await Describe(Local.AsNoTracking().Where(row => row.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
    }

    public async Task<SstTrainingPassSaved> SaveAsync(Guid? id, SstTrainingPassInput input, CancellationToken ct)
    {
        training.RequireAdmin();
        await using var scope = await SstPortalRules.BeginWriteAsync(db, ct);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var now = DateTimeOffset.UtcNow;
        if (input.Days is < 1 or > 30) throw new InvalidData("Informe uma validade entre 1 e 30 dias.");
        if (id is Guid existing)
        {
            var row = await FindLocalAsync(existing, ct);
            SstPortal.CheckVersion(row.Version, input.Version);
            CheckAvailable(row, now);
            if (input.Establishment != row.EstablishmentId) throw new InvalidData("O estabelecimento é definido na emissão.");
            await structure.ActiveEstablishmentAsync(row.EstablishmentId, ct);
            row.Expires = now.AddDays(input.Days);
            row.Version++;
            audit.Log(existing, "sst.treinamento_codigo_editar");
            await db.SaveChangesAsync(ct);
            if (scope is not null) await scope.CommitAsync(ct);
            return new(existing, null);
        }
        var operation = input.Operation == Guid.Empty ? Guid.NewGuid() : input.Operation;
        if (await Local.AnyAsync(row => row.Id == operation, ct)) return new(operation, null);
        var site = await structure.ActiveEstablishmentAsync(input.Establishment, ct);
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        db.SstTrainingRequestPasses.Add(new()
        {
            Id = operation, CompanyId = access.CompanyId, BranchId = access.BranchId, EstablishmentId = site.Id, IssuerId = access.User.Id,
            CodeHash = SstPortal.Hash(code), Created = now, Expires = now.AddDays(input.Days)
        });
        audit.Log(operation, "sst.treinamento_codigo_emitir");
        await db.SaveChangesAsync(ct);
        if (scope is not null) await scope.CommitAsync(ct);
        return new(operation, code);
    }

    public async Task RevokeAsync(Guid id, int version, CancellationToken ct)
    {
        training.RequireAdmin();
        await using var scope = await SstPortalRules.BeginWriteAsync(db, ct);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var row = await FindLocalAsync(id, ct);
        if (row.Revoked.HasValue) return;
        SstPortal.CheckVersion(row.Version, version);
        var now = DateTimeOffset.UtcNow;
        CheckAvailable(row, now);
        row.Revoked = now;
        row.Version++;
        audit.Log(id, "sst.treinamento_codigo_revogar");
        await db.SaveChangesAsync(ct);
        if (scope is not null) await scope.CommitAsync(ct);
    }

    public async Task<SstTrainingRequestForm> OpenAsync(string? code, CancellationToken ct)
    {
        code = code?.Trim();
        if (code is not { Length: 48 } || !code.All(char.IsAsciiHexDigit)) throw Unavailable();
        var hash = SstPortal.Hash(code.ToUpperInvariant());
        var row = await FindPublicAsync(hash, ct);
        CheckAvailable(row, DateTimeOffset.UtcNow);
        var scope = await EligibleScopeAsync(row, ct);
        return new(scope.Site.Name, Tickets.Protect(hash, TimeSpan.FromMinutes(20)));
    }

    public async Task<SstTrainingRequestForm> ResumeAsync(string? ticket, CancellationToken ct)
    {
        var row = await FindPublicAsync(ReadTicket(ticket), ct);
        CheckAvailable(row, DateTimeOffset.UtcNow);
        return new((await EligibleScopeAsync(row, ct)).Site.Name, ticket!);
    }

    public async Task<string> SubmitAsync(string? ticket, SstTrainingPublicInput input, CancellationToken ct)
    {
        var hash = ReadTicket(ticket);
        var initial = await FindPublicAsync(hash, ct);
        await using var scope = await SstPortalRules.BeginWriteAsync(db, ct);
        if (!await DbScope.LockActiveBranchAsync(db, initial.CompanyId, initial.BranchId, ct)) throw Unavailable();
        var row = await db.SstTrainingRequestPasses.IgnoreQueryFilters().SingleOrDefaultAsync(item =>
            item.Id == initial.Id && item.CodeHash == hash && item.CompanyId == initial.CompanyId && item.BranchId == initial.BranchId, ct)
            ?? throw Unavailable();
        var now = DateTimeOffset.UtcNow;
        if (row.Revoked.HasValue || row.Expires <= now) throw Unavailable();
        var (site, issuer) = await EligibleScopeAsync(row, ct);
        var records = db.SstTrainings.IgnoreQueryFilters().Where(item => item.CompanyId == row.CompanyId && item.BranchId == row.BranchId);
        if (row.TrainingId is Guid submitted)
        {
            var number = await records.Where(item => item.Id == submitted && item.EstablishmentId == row.EstablishmentId)
                .Select(item => item.Number).SingleAsync(ct);
            return RecordCode.Format(number, SstTrainings.Prefix);
        }
        var name = CompanyService.Text(input.Name, "Seu nome", 150);
        var title = CompanyService.Text(input.Title, "Treinamento desejado", 150);
        var note = CompanyService.Text(input.Note, "Motivo ou observação", 1000, false);
        if (input.Day < SstTrainings.Today) throw new InvalidData("Informe uma data desejada a partir de hoje.");
        var created = new SstTraining
        {
            CompanyId = row.CompanyId, BranchId = row.BranchId, EstablishmentId = site.Id, Establishment = site.Name,
            OperationId = Guid.NewGuid(), ResponsibleId = row.IssuerId, Responsible = issuer[..Math.Min(150, issuer.Length)],
            Number = SstPortal.Next(await records.MaxAsync(item => (int?)item.Number, ct)),
            Title = title, Day = input.Day ?? SstTrainings.Today, Status = SstTrainings.Requested
        };
        SstTrainings.RecordRequest(created, title, input.Day, note, name, now);
        db.SstTrainings.Add(created);
        row.TrainingId = created.Id;
        row.Version++;
        db.Audit.Add(new()
        {
            CompanyId = row.CompanyId, BranchId = row.BranchId, EntityId = created.Id, Created = now,
            Action = "sst.treinamento_solicitar_portal", Result = "permitido", Detail = "Código emitido por " + row.IssuerId.ToString("D")
        });
        await db.SaveChangesAsync(ct);
        if (scope is not null) await scope.CommitAsync(ct);
        return SstTrainings.Code(created);
    }

    private async Task<(SstEstablishment Site, string Issuer)> EligibleScopeAsync(SstTrainingRequestPass row, CancellationToken ct)
    {
        var site = await db.SstEstablishments.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(item =>
            item.Id == row.EstablishmentId && item.CompanyId == row.CompanyId && item.BranchId == row.BranchId && item.Active
            && db.ClientUnits.IgnoreQueryFilters().Any(unit => unit.Id == item.ClientUnitId && unit.CompanyId == row.CompanyId
                && unit.BranchId == row.BranchId && unit.Active)
            && db.Branches.IgnoreQueryFilters().Any(branch => branch.Id == row.BranchId && branch.CompanyId == row.CompanyId && branch.Active), ct)
            ?? throw Unavailable();
        var issuer = await (from member in db.Memberships.IgnoreQueryFilters().AsNoTracking()
                            join account in db.Accounts.IgnoreQueryFilters().AsNoTracking() on member.AccountId equals account.Id
                            where member.AccountId == row.IssuerId && member.CompanyId == row.CompanyId && member.BranchId == row.BranchId
                                && member.Active && member.ThirdPartyId == null && member.Role == Roles.Administrator && account.Active
                            select new { account.Name, member.Permissions }).SingleOrDefaultAsync(ct);
        if (issuer is null || !issuer.Permissions.Contains(Permission.Operations)) throw Unavailable();
        return (site, issuer.Name);
    }

    private async Task<SstTrainingRequestPass> FindLocalAsync(Guid id, CancellationToken ct) =>
        await Local.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task<SstTrainingRequestPass> FindPublicAsync(string hash, CancellationToken ct)
    {
        if (product.Slug != "sst") throw new MissingRecord();
        return await db.SstTrainingRequestPasses.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row => row.CodeHash == hash, ct)
            ?? throw Unavailable();
    }

    private string ReadTicket(string? ticket)
    {
        if (ticket is not { Length: >= 20 and <= 750 }) throw Unavailable();
        try { return Tickets.Unprotect(ticket); }
        catch (CryptographicException) { throw Unavailable(); }
    }

    private static void CheckAvailable(SstTrainingRequestPass row, DateTimeOffset now)
    {
        if (row.Revoked.HasValue || row.TrainingId.HasValue || row.Expires <= now) throw Unavailable();
    }

    private static InvalidData Unavailable() => new("O código de solicitação está indisponível. Peça um novo código ao responsável pelo treinamento.");
}
