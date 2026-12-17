using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalClosureContext(Guid Company, Guid Branch, Guid Operation, string? Confirmation);
public sealed record RentalClosureWithdrawal(Guid Company, Guid Branch, Guid Id, int Version);
public sealed record RentalClosureStatus(DateTimeOffset Now, RentalClosureRequest? Pending, RentalClosureRequest[] History);

public sealed class RentalAccountClosure(TonniDb db, Access access, AccessService audit, TimeProvider clock)
{
    public const string Path = "/ajustes/encerramento";
    public const string Title = "Encerramento da conta";
    public const string JobKind = "locacao.encerrar_conta";
    public const int WithdrawalDays = 30;

    public static bool MayManage(Access access) => !access.Support
        && access.Current is { Administrator: true, IsHeadquarters: true, Active: true };

    public async Task<RentalClosureStatus> ReadAsync(CancellationToken ct)
    {
        var unit = RequireAdministrator();
        var requests = Requests(unit.CompanyId, unit.BranchId).AsNoTracking();
        var pending = await requests.SingleOrDefaultAsync(row => row.WithdrawnAt == null && row.CompletedAt == null, ct);
        var history = await requests.OrderByDescending(row => row.RequestedAt).ThenByDescending(row => row.Id).Take(20).ToArrayAsync(ct);
        return new(clock.GetUtcNow(), pending, history);
    }

    public async Task<Guid> RequestAsync(RentalClosureContext input, CancellationToken ct)
    {
        var unit = RequireAdministrator();
        EnsureContext(unit, input.Company, input.Branch);
        if (input.Operation == Guid.Empty || !string.Equals(input.Confirmation?.Trim(), "ENCERRAR", StringComparison.Ordinal))
            throw new InvalidData("Digite ENCERRAR para confirmar o pedido.");
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAdministratorAsync(unit, ct);
        var requests = Requests(unit.CompanyId, unit.BranchId);
        var prior = await requests.SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (prior is not null)
        {
            if (prior.RequestedBy != access.User.Id) throw new ConcurrentEdit();
            return prior.Id;
        }

        if (await requests.AnyAsync(row => row.WithdrawnAt == null && row.CompletedAt == null, ct))
            throw new ConcurrentEdit("Já existe um pedido de encerramento em andamento.");

        var now = clock.GetUtcNow();
        var row = new RentalClosureRequest
        {
            Id = input.Operation, CompanyId = unit.CompanyId, BranchId = unit.BranchId,
            RequestedBy = access.User.Id, RequestedAt = now, EffectiveAt = now.AddDays(WithdrawalDays)
        };
        db.RentalClosureRequests.Add(row);
        db.Jobs.Add(new()
        {
            CompanyId = unit.CompanyId, BranchId = unit.BranchId, Kind = JobKind,
            Payload = System.Text.Json.JsonSerializer.Serialize(row.Id), Available = row.EffectiveAt
        });
        audit.Log(row.Id, "locacao.encerramento_solicitar");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return row.Id;
    }

    public async Task WithdrawAsync(RentalClosureWithdrawal input, CancellationToken ct)
    {
        var unit = RequireAdministrator();
        EnsureContext(unit, input.Company, input.Branch);
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAdministratorAsync(unit, ct);
        var row = await Requests(unit.CompanyId, unit.BranchId).SingleOrDefaultAsync(item => item.Id == input.Id, ct)
            ?? throw new MissingRecord();
        if (row.WithdrawnBy == access.User.Id && row.Version == input.Version + 1) return;
        var now = clock.GetUtcNow();
        if (row.Version != input.Version || row.WithdrawnAt.HasValue || row.CompletedAt.HasValue || now >= row.EffectiveAt)
            throw new ConcurrentEdit("O pedido já mudou ou o prazo para desistir terminou.");
        row.WithdrawnAt = now;
        row.WithdrawnBy = access.User.Id;
        row.Version++;
        audit.Log(row.Id, "locacao.encerramento_desistir");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
    }

    public async Task<Guid?> CompleteAsync(QueuedJob job, CancellationToken ct)
    {
        if (db.ProductSlug != "locacao" || job.Kind != JobKind) throw new AccessDenied();
        var id = System.Text.Json.JsonSerializer.Deserialize<Guid>(job.Payload);
        if (id == Guid.Empty) throw new InvalidData("Pedido de encerramento inválido.");
        if (!await DbScope.LockOpenRentalCompanyAsync(db, job.CompanyId, ct, exclusive: true)) return null;
        var row = await Requests(job.CompanyId, job.BranchId).SingleOrDefaultAsync(item => item.Id == id, ct);
        if (row is null || row.WithdrawnAt.HasValue || row.CompletedAt.HasValue) return null;
        var now = clock.GetUtcNow();
        if (now < row.EffectiveAt) throw new InvalidOperationException("Prazo de desistência em andamento.");
        var company = await db.Companies.IgnoreQueryFilters().SingleAsync(item => item.Id == job.CompanyId, ct);
        company.RentalClosedAt = now;
        row.CompletedAt = now;
        row.Version++;
        db.Audit.Add(new()
        {
            CompanyId = row.CompanyId, BranchId = row.BranchId, ActorId = row.RequestedBy, EntityId = row.Id,
            Action = "locacao.encerramento_concluir", Result = "permitido", Detail = "Processamento automático", Created = now
        });
        await db.SaveChangesAsync(ct);
        return id;
    }

    private AllowedUnit RequireAdministrator()
    {
        if (db.ProductSlug != "locacao") throw new MissingRecord();
        if (!MayManage(access)) throw new AccessDenied();
        return access.Unit;
    }

    private async Task LockAdministratorAsync(AllowedUnit unit, CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, unit.CompanyId, unit.BranchId, ct)
            || !await DbScope.BranchAdministratorAsync(db, unit.CompanyId, unit.BranchId, access.User.Id, ct))
            throw new AccessDenied();
    }

    private static void EnsureContext(AllowedUnit unit, Guid company, Guid branch)
    {
        if (unit.CompanyId != company || unit.BranchId != branch)
            throw new ConcurrentEdit("Reabra o formulário na empresa e na matriz em que começou.");
    }

    private IQueryable<RentalClosureRequest> Requests(Guid company, Guid branch) => db.RentalClosureRequests.IgnoreQueryFilters()
        .Where(row => row.CompanyId == company && row.BranchId == branch);
}
