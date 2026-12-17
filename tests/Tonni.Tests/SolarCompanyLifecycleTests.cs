using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [SolarCompanyExportFact]
    public async Task SolarCompanyClosureSuspendsEveryBranchAndAllowsAnAdministratorToRestoreUntilTheDeadline()
    {
        const string close = "solar.empresa_encerrar";
        const string restore = "solar.empresa_reativar";
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, Products.Find("energia-solar")!);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var company = new Company { Name = "Encerramento solar fictício " + stamp };
        var other = new Company { Name = "Empresa solar independente " + stamp };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial fictícia" };
        var archived = new Branch { CompanyId = company.Id, Name = "Filial arquivada", Active = false };
        var otherBranch = new Branch { CompanyId = other.Id, Name = "Outra matriz", Headquarters = true };
        var matrixAdmin = (await SignIn(db, "admin")).User.Id;
        var branchAdmin = (await SignIn(db, "tecnico")).User.Id;
        var tech = NewUser("Técnico");
        var support = NewUser("Suporte", isSupport: true);
        db.AddRange(company, other, matrix, branch, archived, otherBranch);
        foreach (var unit in new[] { matrix, branch, archived, otherBranch })
            db.Memberships.Add(new Membership { CompanyId = unit.CompanyId, BranchId = unit.Id, AccountId = matrixAdmin,
                Role = Roles.Administrator, Permissions = Permission.Standard });
        db.Memberships.AddRange(new Membership { CompanyId = company.Id, BranchId = branch.Id, AccountId = branchAdmin,
                Role = Roles.Administrator, Permissions = Permission.Standard },
            new Membership { CompanyId = company.Id, BranchId = matrix.Id, AccountId = tech,
                Role = Roles.Technician, Permissions = [Permission.Operations] });
        await db.SaveChangesAsync(ct);

        var ticks = DateTimeOffset.UtcNow.UtcTicks;
        var clock = new LifecycleClock(new DateTimeOffset(ticks - ticks % TimeSpan.TicksPerMicrosecond + 5, TimeSpan.Zero));
        var adminAccess = await As(matrixAdmin, company.Id, matrix.Id);
        var lifecycle = Lifecycle(adminAccess);
        var savedClient = await new CompanyService(db, adminAccess, new(db, adminAccess))
            .AddClientAsync(new("Cliente solar fictício " + stamp, null, "Rua fictícia, 12", "", ""), ct);
        var objects = new ArchiveTestStore();
        var ticket = await Support(adminAccess).OpenAsync(new("Chamado da empresa fictícia", "Dúvida de uso", "Normal", "Histórico preservado"), [], ct);
        var job = new QueuedJob { CompanyId = company.Id, BranchId = branch.Id, Kind = SolarCompanyExports.JobKind, Available = clock.Current };
        db.Jobs.Add(job);
        await db.SaveChangesAsync(ct);

        var localAdmin = await As(branchAdmin, company.Id, branch.Id);
        Assert.False(localAdmin.CanManageCompany);
        await Assert.ThrowsAsync<AccessDenied>(() => Lifecycle(localAdmin).CloseAsync(1, "ENCERRAR", ct));
        var techAccess = await As(tech, company.Id, matrix.Id);
        await Assert.ThrowsAsync<AccessDenied>(() => Lifecycle(techAccess).CloseAsync(1, "ENCERRAR", ct));
        adminAccess = await As(matrixAdmin, company.Id, matrix.Id);
        lifecycle = Lifecycle(adminAccess);
        var original = await lifecycle.ReadAsync(ct);
        await Assert.ThrowsAsync<InvalidData>(() => lifecycle.CloseAsync(original.Version, "cancelar", ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => lifecycle.CloseAsync(original.Version - 1, "ENCERRAR", ct));
        Assert.True(await DbScope.LockActiveBranchAsync(db, company.Id, branch.Id, ct));
        await lifecycle.CloseAsync(original.Version, "ENCERRAR", ct);
        await lifecycle.CloseAsync(original.Version, "ENCERRAR", ct);

        var suspended = await As(matrixAdmin, company.Id, matrix.Id);
        Assert.Null(suspended.Current);
        Assert.DoesNotContain(suspended.Units, row => row.CompanyId == company.Id);
        Assert.Contains(suspended.Units, row => row.CompanyId == other.Id && row.Active);
        Assert.False(await DbScope.LockActiveBranchAsync(db, company.Id, matrix.Id, ct));
        Assert.False(await DbScope.LockActiveBranchAsync(db, company.Id, branch.Id, ct));
        Assert.True(await DbScope.LockActiveBranchAsync(db, other.Id, otherBranch.Id, ct));
        Assert.Null((await db.Jobs.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.Id == job.Id, ct)).Done);
        Assert.True(await db.ClientUnits.IgnoreQueryFilters().AnyAsync(row => row.Id == savedClient && row.CompanyId == company.Id, ct));

        var agent = await As(support);
        Assert.True(agent.Support);
        await Assert.ThrowsAsync<MissingRecord>(() => Support(agent).GetAsync(ticket, true, ct));
        Assert.Empty(await Lifecycle(agent).ListSuspendedAsync(ct));
        var workerAccess = await As(tech, company.Id, matrix.Id);
        Assert.Null(workerAccess.Current);
        Assert.Empty(await Lifecycle(workerAccess).ListSuspendedAsync(ct));
        await Assert.ThrowsAsync<MissingRecord>(() => Lifecycle(workerAccess).RestoreAsync(company.Id, original.Version + 1, ct));

        var receiver = await As(branchAdmin, company.Id, branch.Id);
        Assert.Null(receiver.Current);
        var recover = Lifecycle(receiver);
        var record = Assert.Single(await recover.ListSuspendedAsync(ct), row => row.Company == company.Id);
        Assert.True(recover.CanRestore(record));
        Assert.Equal(TimeSpan.FromDays(30), record.RestoreUntil - record.ClosedAt);
        Assert.Equal(branch.Id, await recover.RestoreAsync(company.Id, record.Version, ct));
        Assert.Equal(branch.Id, await recover.RestoreAsync(company.Id, record.Version, ct));
        Assert.Equal(branch.Id, (await As(branchAdmin, company.Id, branch.Id)).BranchId);
        Assert.True(await DbScope.LockActiveBranchAsync(db, company.Id, branch.Id, ct));
        Assert.False(await DbScope.LockActiveBranchAsync(db, company.Id, archived.Id, ct));
        Assert.Equal(ticket, (await Support(await As(support)).GetAsync(ticket, true, ct)).Header.Ticket.Id);
        Assert.Single(await db.Audit.IgnoreQueryFilters().Where(row => row.CompanyId == company.Id && row.Action == close).ToListAsync(ct));
        Assert.Single(await db.Audit.IgnoreQueryFilters().Where(row => row.CompanyId == company.Id && row.Action == restore).ToListAsync(ct));

        lifecycle = Lifecycle(await As(matrixAdmin, company.Id, matrix.Id));
        var reopened = await lifecycle.ReadAsync(ct);
        await lifecycle.CloseAsync(reopened.Version, "ENCERRAR", ct);
        receiver = await As(branchAdmin, company.Id, branch.Id);
        recover = Lifecycle(receiver);
        record = Assert.Single(await recover.ListSuspendedAsync(ct), row => row.Company == company.Id);
        clock.Current = record.RestoreUntil!.Value;
        Assert.False(recover.CanRestore(record));
        await Assert.ThrowsAsync<InvalidData>(() => recover.RestoreAsync(company.Id, record.Version, ct));
        Assert.False(await DbScope.LockActiveBranchAsync(db, company.Id, branch.Id, ct));
        await transaction.RollbackAsync(ct);

        Guid NewUser(string label, bool isSupport = false)
        {
            var id = Guid.NewGuid();
            var login = "solar-encerramento-" + id.ToString("N");
            db.Accounts.Add(new Account { Id = id, Issuer = "teste-local", Subject = login, Name = label });
            db.Credentials.Add(new Credential { AccountId = id, Login = login, PasswordHash = "ficticio", Support = isSupport });
            return id;
        }

        async Task<Access> As(Guid actor, Guid? tenant = null, Guid? unit = null)
        {
            var access = new Access();
            await new AccessService(db, access).ResolveLocalAsync(actor, true, tenant, unit, ct);
            return access;
        }

        SolarCompanyLifecycle Lifecycle(Access access) => new(db, access, new(db, access), clock);
        SupportService Support(Access access) => new(db, access, new(db, access), objects, new FileVerification(null, 3310, false));
    }

    private sealed class LifecycleClock(DateTimeOffset current) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = current;
        public override DateTimeOffset GetUtcNow() => Current;
    }
}
