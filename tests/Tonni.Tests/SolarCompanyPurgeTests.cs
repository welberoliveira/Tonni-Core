using System.Data;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [SolarCompanyExportFact]
    public async Task SolarPurgeRemovesOnlyExpiredCompanyDataAfterStorageFinishes()
    {
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, Products.Find("energia-solar")!);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var now = DateTimeOffset.UtcNow;
        var code = Guid.NewGuid().ToString("N");
        var actor = new Account { Issuer = "teste-local", Subject = code, Name = "Pessoa fictícia" };
        var closed = new Company { Name = "Empresa vencida " + code, SolarClosedAt = now.AddDays(-31) };
        var grace = new Company { Name = "Empresa em restauração " + code, SolarClosedAt = now.AddDays(-29) };
        var active = new Company { Name = "Empresa ativa " + code };
        var closedBranch = new Branch { CompanyId = closed.Id, Name = "Matriz vencida", Headquarters = true };
        var graceBranch = new Branch { CompanyId = grace.Id, Name = "Matriz em restauração", Headquarters = true };
        var activeBranch = new Branch { CompanyId = active.Id, Name = "Matriz ativa", Headquarters = true };
        var example = new Credential { AccountId = actor.Id, Login = "exclusao-" + code, PasswordHash = "ficticio" };
        db.AddRange(actor, example, closed, grace, active, closedBranch, graceBranch, activeBranch);
        db.AccountPreferences.Add(new AccountPreference { AccountId = actor.Id, PreferredBranchId = closedBranch.Id });
        db.Memberships.AddRange(new[] { closedBranch, activeBranch }.Select(unit => new Membership
        {
            CompanyId = unit.CompanyId, BranchId = unit.Id, AccountId = actor.Id, Role = Roles.Administrator, Permissions = Permission.Standard
        }));

        var first = new CompanyIntegration { CompanyId = closed.Id, BranchId = closedBranch.Id, CreatedBy = actor.Id,
            CreateOperation = Guid.NewGuid(), Connector = "ficticio", Environment = "teste", Updated = now };
        db.Integrations.Add(first);
        var initialCheck = new IntegrationCheck { CompanyId = closed.Id, BranchId = closedBranch.Id, IntegrationId = first.Id,
            ActorId = actor.Id, OperationId = Guid.NewGuid(), Requested = now };
        var secondCheck = new IntegrationCheck { CompanyId = closed.Id, BranchId = closedBranch.Id, IntegrationId = first.Id,
            ActorId = actor.Id, OperationId = Guid.NewGuid(), Requested = now, PreviousId = initialCheck.Id };
        db.IntegrationChecks.AddRange(initialCheck, secondCheck);
        db.IntegrationAttempts.Add(new IntegrationAttempt { CompanyId = closed.Id, BranchId = closedBranch.Id, IntegrationId = first.Id,
            CheckId = secondCheck.Id, Number = 1, Time = now });
        db.Audit.Add(new Audit { CompanyId = closed.Id, BranchId = closedBranch.Id, ActorId = actor.Id, Action = "solar.empresa_encerrar", Created = now });
        var companyMail = new IdentityMail { CompanyId = closed.Id, Payload = "convite protegido fictício", Available = now, Expires = now.AddDays(1) };
        var accountMail = new IdentityMail { Payload = "recuperação protegida fictícia", Available = now, Expires = now.AddDays(1) };
        db.IdentityMails.AddRange(companyMail, accountMail);
        var ticket = new Ticket { CompanyId = closed.Id, BranchId = closedBranch.Id, AuthorId = actor.Id, Subject = "Chamado fictício",
            Created = now, Updated = now };
        var message = new TicketMessage { CompanyId = closed.Id, BranchId = closedBranch.Id, TicketId = ticket.Id, AuthorId = actor.Id,
            Sequence = 1, Text = "Mensagem fictícia", Created = now };
        var file = new TicketFile { CompanyId = closed.Id, BranchId = closedBranch.Id, MessageId = message.Id,
            ObjectKey = $"{active.Id:N}/{activeBranch.Id:N}/{Guid.NewGuid():N}", Name = "anexo.txt", MediaType = "text/plain", Length = 10 };
        db.AddRange(ticket, message, file);
        await db.SaveChangesAsync(ct);

        var purge = new SolarCompanyPurge(db, TimeProvider.System);
        var eligible = await purge.FindExpiredAsync(ct);
        Assert.Contains(closed.Id, eligible);
        Assert.DoesNotContain(grace.Id, eligible);
        Assert.DoesNotContain(active.Id, eligible);
        var calls = 0;
        Task Remove(Guid id, CancellationToken _)
        {
            Assert.Equal(closed.Id, id);
            calls++;
            return Task.CompletedTask;
        }

        Assert.False(await purge.PurgeAsync(active.Id, Remove, ct));
        Assert.False(await purge.PurgeAsync(grace.Id, Remove, ct));
        var invalid = await Assert.ThrowsAsync<MySqlException>(() => purge.PurgeAsync(closed.Id, Remove, ct));
        Assert.Equal(1644, invalid.Number);
        Assert.Contains("chave fora do prefixo autorizado", invalid.Message);
        Assert.Equal(0, calls);
        file.ObjectKey = $"{closed.Id:N}/{closedBranch.Id:N}/{Guid.NewGuid():N}";
        await db.SaveChangesAsync(ct);

        await Assert.ThrowsAsync<IOException>(() => purge.PurgeAsync(closed.Id, (_, _) =>
            throw new IOException("armazenamento indisponível"), ct));
        Assert.True(await db.Companies.IgnoreQueryFilters().AnyAsync(row => row.Id == closed.Id, ct));
        Assert.False(await db.SolarCompanyPurgeReceipts.AnyAsync(row => row.Id == closed.Id, ct));
        Assert.True(await db.Files.IgnoreQueryFilters().AnyAsync(row => row.Id == file.Id, ct));

        Assert.True(await purge.PurgeAsync(closed.Id, Remove, ct));
        Assert.False(await purge.PurgeAsync(closed.Id, Remove, ct));
        Assert.Equal(1, calls);

        Assert.False(await db.Companies.IgnoreQueryFilters().AnyAsync(row => row.Id == closed.Id, ct));
        Assert.True(await db.Companies.IgnoreQueryFilters().AnyAsync(row => row.Id == grace.Id && row.SolarClosedAt != null, ct));
        Assert.True(await db.Companies.IgnoreQueryFilters().AnyAsync(row => row.Id == active.Id && row.SolarClosedAt == null, ct));
        Assert.False(await db.Branches.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == closed.Id, ct));
        Assert.False(await db.IntegrationChecks.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == closed.Id, ct));
        Assert.False(await db.Audit.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == closed.Id, ct));
        Assert.False(await db.Files.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == closed.Id, ct));
        Assert.False(await db.IdentityMails.AnyAsync(row => row.Id == companyMail.Id, ct));
        Assert.True(await db.IdentityMails.AnyAsync(row => row.Id == accountMail.Id, ct));
        Assert.True(await db.Memberships.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == active.Id && row.AccountId == actor.Id, ct));
        Assert.True(await db.Credentials.AsNoTracking().AnyAsync(row => row.AccountId == actor.Id, ct));
        var preference = await db.AccountPreferences.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.AccountId == actor.Id, ct);
        Assert.Null(preference.PreferredBranchId);
        Assert.Equal(2, preference.Version);
        Assert.True(await db.SolarCompanyPurgeReceipts.AnyAsync(row => row.Id == closed.Id && row.Completed >= now.AddSeconds(-1), ct));
        await transaction.RollbackAsync(ct);
    }
}
