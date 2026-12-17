using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [RentalPlanBillingFact]
    public async Task RentalClosureAllowsWithdrawalThenClosesOnlyTheRequestedCompanyAtTheDeadline()
    {
        var product = Products.Find("locacao")!;
        await using var db = OpenPlanBilling();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var normal = await SignIn(db, "admin");
        var technician = await SignIn(db, "tecnico");
        var company = new Company { Name = "Empresa fictícia para encerramento" };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz para encerramento", City = "Belo Horizonte", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial para encerramento", City = "Contagem" };
        db.Companies.Add(company);
        db.Branches.AddRange(matrix, branch);
        db.Memberships.AddRange(
            new Membership { CompanyId = company.Id, BranchId = matrix.Id, AccountId = normal.User.Id, Role = Roles.Administrator, Permissions = Permission.Standard },
            new Membership { CompanyId = company.Id, BranchId = branch.Id, AccountId = normal.User.Id, Role = Roles.Administrator, Permissions = Permission.Standard },
            new Membership { CompanyId = company.Id, BranchId = matrix.Id, AccountId = technician.User.Id, Role = Roles.Technician });
        var publication = new RentalPublication { CompanyId = company.Id, BranchId = branch.Id, Active = true };
        db.RentalPublications.Add(publication);
        await db.SaveChangesAsync(ct);

        var start = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var clock = new ReceivableClock(start);
        var input = new RentalClosureContext(company.Id, matrix.Id, Guid.NewGuid(), "ENCERRAR");
        var localTechnician = await SignIn(db, "tecnico", company.Id, matrix.Id);
        await Assert.ThrowsAsync<AccessDenied>(() => new RentalAccountClosure(db, localTechnician, new(db, localTechnician), clock).RequestAsync(input, ct));
        var branchAdmin = await SignIn(db, "admin", company.Id, branch.Id);
        await Assert.ThrowsAsync<AccessDenied>(() => new RentalAccountClosure(db, branchAdmin, new(db, branchAdmin), clock).ReadAsync(ct));
        var admin = await SignIn(db, "admin", company.Id, matrix.Id);
        var audit = new AccessService(db, admin);
        var service = new RentalAccountClosure(db, admin, audit, clock);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.RequestAsync(input with { Company = normal.CompanyId }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.RequestAsync(input with { Confirmation = "encerrar" }, ct));

        var first = await service.RequestAsync(input, ct);
        Assert.Equal(first, await service.RequestAsync(input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.RequestAsync(input with { Operation = Guid.NewGuid() }, ct));
        var pending = Assert.IsType<RentalClosureRequest>((await service.ReadAsync(ct)).Pending);
        Assert.Equal(start.AddDays(30), pending.EffectiveAt);
        Assert.Equal(normal.User.Id, pending.RequestedBy);
        var firstJob = await db.Jobs.IgnoreQueryFilters().SingleAsync(row => row.CompanyId == company.Id && row.Kind == RentalAccountClosure.JobKind, ct);
        Assert.Equal(pending.EffectiveAt, firstJob.Available);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CompleteAsync(firstJob, ct));

        clock.Current = pending.EffectiveAt.AddSeconds(-1);
        var withdrawal = new RentalClosureWithdrawal(company.Id, matrix.Id, first, pending.Version);
        await service.WithdrawAsync(withdrawal, ct);
        await service.WithdrawAsync(withdrawal, ct);
        var cancelled = await service.ReadAsync(ct);
        Assert.Null(cancelled.Pending);
        var history = Assert.Single(cancelled.History);
        Assert.Equal(clock.Current, history.WithdrawnAt);
        Assert.Equal(admin.User.Id, history.WithdrawnBy);

        var next = await service.RequestAsync(input with { Operation = Guid.NewGuid() }, ct);
        var nextRow = Assert.IsType<RentalClosureRequest>((await service.ReadAsync(ct)).Pending);
        var nextJob = await db.Jobs.IgnoreQueryFilters().SingleAsync(row => row.CompanyId == company.Id && row.Kind == RentalAccountClosure.JobKind
            && row.Id != firstJob.Id, ct);
        var pricing = new RentalPricing(db, admin, audit, product);
        var clients = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var catalog = new RentalPublicCatalog(db, admin, audit, product, pricing, new(db, admin, audit, work, clients, pricing));
        Assert.Empty((await catalog.PublicCatalogAsync(publication.Id, null, 1, ct)).Items);

        clock.Current = nextRow.EffectiveAt;
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.WithdrawAsync(new(company.Id, matrix.Id, next, nextRow.Version), ct));
        Assert.Null(await service.CompleteAsync(firstJob, ct));
        Assert.Equal(next, await service.CompleteAsync(nextJob, ct));
        Assert.Null(await service.CompleteAsync(nextJob, ct));
        Assert.Equal(clock.Current, company.RentalClosedAt);
        Assert.NotNull(await db.Branches.IgnoreQueryFilters().SingleAsync(row => row.Id == branch.Id, ct));
        Assert.Equal(4, await db.Audit.IgnoreQueryFilters().CountAsync(row => row.CompanyId == company.Id
            && row.Action.StartsWith("locacao.encerramento_"), ct));

        var refreshed = await SignIn(db, "admin");
        Assert.DoesNotContain(refreshed.Units, unit => unit.CompanyId == company.Id);
        Assert.Contains(refreshed.Units, unit => unit.CompanyId == normal.CompanyId);
        await Assert.ThrowsAsync<MissingRecord>(() => catalog.PublicCatalogAsync(publication.Id, null, 1, ct));
        var billing = new RentalPlanBilling(db, new EphemeralDataProtectionProvider());
        await Assert.ThrowsAsync<MissingRecord>(() => billing.ConfigureAsync(company.Id,
            new("Plano fictício", new(2026, 12, 1), null, 0), "Teste", ct));
        await Assert.ThrowsAsync<MissingRecord>(() => billing.IssueAsync(company.Id,
            new("qa-encerramento", new(2026, 12, 1), new(2026, 12, 20), 100m), null, "Teste", ct));
    }
}
