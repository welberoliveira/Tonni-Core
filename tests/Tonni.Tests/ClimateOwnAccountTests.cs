using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateOwnAccountProvisionsOneIsolatedCompanyAndTracksInvitationVersions()
    {
        var product = Products.Find("climatizacao")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var admin = await SignIn(db, "admin");
        var protection = new EphemeralDataProtectionProvider();
        var service = new ClimateOwnAccounts(db, admin, new(db, admin), product, protection);
        var marker = Guid.NewGuid().ToString("N")[..8];
        const string origin = "http://127.0.0.1:5281";
        var input = new ClimateOwnAccountInput(Guid.NewGuid(), 0, "Negócio fictício " + marker, 3,
            "Pessoa fictícia", $"own-{marker}@example.invalid", "(31) 99999-0000", true);
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, input with { PlannedPoints = 0 }, origin, true, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, input with { WhatsApp = null }, origin, true, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, input with { Email = "inválido" }, origin, true, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, input, "https://host.example/subpasta", false, ct));
        Assert.Empty(db.ClimateOwnAccounts.Local);

        var id = await service.SaveAsync(null, input, origin, true, ct);
        Assert.Equal(id, await service.SaveAsync(null, input, origin, true, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync(null, input with { PlannedPoints = 4 }, origin, true, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync(null, input with { Operation = Guid.NewGuid() }, origin, true, ct));
        var response = await service.GetAsync(id, ct);
        Assert.Equal(("Aguardando aceite", 3, "5531999990000", true),
            (response.Situation, response.PlannedPoints, response.WhatsApp, response.WhatsAppConsent));
        var pending = await service.ListAsync(ClimateOwnAccounts.Pending, response.Code, 1, ct);
        Assert.Equal((1, 0, 0), (pending.Pending, pending.Active, pending.History));
        Assert.Equal(id, Assert.Single(pending.Rows).Id);

        var record = await db.ClimateOwnAccounts.SingleAsync(row => row.Id == id, ct);
        Assert.NotEqual(admin.CompanyId, record.TargetCompanyId);
        Assert.NotEqual(admin.BranchId, record.TargetBranchId);
        var tenant = await db.Companies.IgnoreQueryFilters().SingleAsync(row => row.Id == record.TargetCompanyId, ct);
        Assert.Equal(input.Business, tenant.Name);
        var matrix = await db.Branches.IgnoreQueryFilters().SingleAsync(row => row.CompanyId == tenant.Id, ct);
        Assert.True(matrix.Headquarters);
        Assert.Equal(record.TargetBranchId, matrix.Id);
        Assert.False(await db.Memberships.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == tenant.Id, ct));
        Assert.False(await db.Clients.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == tenant.Id, ct));
        Assert.Equal(ClimateReference.DefaultTypes.Count, await db.ClimateReferences.IgnoreQueryFilters()
            .CountAsync(row => row.CompanyId == tenant.Id && row.BranchId == matrix.Id, ct));
        var invitation = await db.Invitations.IgnoreQueryFilters().SingleAsync(row => row.Id == record.InvitationId, ct);
        Assert.Equal(Roles.Administrator, invitation.Role);
        Assert.Equal(input.Email, invitation.Email);
        Assert.Equal(Permission.Standard, invitation.Permissions);
        var firstHash = ReadQueuedHash();
        var preview = await ClimateOwnAccounts.PreviewInvitationAsync(db, firstHash, ct);
        Assert.Equal(new(input.Business!, admin.Unit.Company, input.Owner!, 3), preview);

        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(id, input with { Version = 1, Email = $"outro-{marker}@example.invalid" }, origin, true, ct));
        await service.SaveAsync(id, input with { Version = 1, PlannedPoints = 8, Renew = true }, origin, true, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.CancelAsync(id, 1, ct));
        Assert.Null(await ClimateOwnAccounts.PreviewInvitationAsync(db, firstHash, ct));
        var secondHash = invitation.TokenHash;
        Assert.Contains(db.IdentityMails.Local, mail =>
            IdentityOutbox.Read(protection, mail.Payload).Message.Contains("8 pontos previstos", StringComparison.Ordinal));
        Assert.Equal(8, (await ClimateOwnAccounts.PreviewInvitationAsync(db, secondHash, ct))!.PlannedPoints);

        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var readOnly = new ClimateOwnAccounts(db, technician, new(db, technician), product, protection);
        await Assert.ThrowsAsync<AccessDenied>(() => readOnly.SaveAsync(null, input, origin, true, ct));
        var outside = admin.Units.First(unit => unit.BranchId != admin.BranchId && unit.Administrator);
        var sibling = await SignIn(db, "admin", outside.CompanyId, outside.BranchId);
        var separate = new ClimateOwnAccounts(db, sibling, new(db, sibling), product, protection);
        Assert.Empty((await separate.ListAsync(ClimateOwnAccounts.Pending, response.Code, 1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => separate.GetAsync(id, ct));

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await service.CancelAsync(id, 2, ct);
        Assert.Null(await ClimateOwnAccounts.PreviewInvitationAsync(db, secondHash, ct));
        Assert.Empty((await service.ListAsync(ClimateOwnAccounts.Pending, response.Code, 1, ct)).Rows);
        Assert.Equal("Cancelada", Assert.Single((await service.ListAsync(ClimateOwnAccounts.History, response.Code, 1, ct)).Rows).Situation);
        var sourceMembership = await db.Memberships.IgnoreQueryFilters().SingleAsync(member => member.AccountId == admin.User.Id
            && member.CompanyId == admin.CompanyId && member.BranchId == admin.BranchId, ct);
        sourceMembership.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<AccessDenied>(() => service.SaveAsync(null, input with { Operation = Guid.NewGuid() }, origin, true, ct));
        await transaction.RollbackAsync(ct);

        string ReadQueuedHash()
        {
            var email = IdentityOutbox.Read(protection, Assert.Single(db.IdentityMails.Local).Payload);
            Assert.Equal(input.Email, email.Email);
            var address = email.Message.Split("/ativar?codigo=", StringSplitOptions.None)[1].Split(' ')[0].TrimEnd('.');
            Assert.Equal(64, address.Length);
            return IdentitySecurity.Hash(address);
        }
    }
}
