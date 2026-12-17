using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityTechnicianDirectoryProtectsCpfAndKeepsMembershipDataScoped()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var protector = new EphemeralDataProtectionProvider();
        var audit = new AccessService(db, admin);
        var team = new TeamAdministration(db, admin, audit, product, protector);
        var current = Assert.Single(await team.SecurityTechniciansAsync(admin.BranchId, "tecnico", true, 0, 25, ct),
            row => row.Name == technician.User.Name && row.Login == "tecnico");
        await Assert.ThrowsAsync<InvalidData>(() => team.UpdateSecurityTechnicianAsync(current.Id, new(current.Version, "123", "000.000.000-00"), ct));

        var company = new CompanyService(db, admin, audit);
        var branchId = await company.AddBranchAsync("Filial fictícia " + Guid.NewGuid().ToString("N")[..9], "Contagem", ct);
        admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var secondLink = new Membership { CompanyId = admin.CompanyId, BranchId = branchId, AccountId = technician.User.Id,
            Role = Roles.Technician, Permissions = [Permission.Operations] };
        db.Memberships.Add(secondLink);
        await db.SaveChangesAsync(ct);
        team = new TeamAdministration(db, admin, new(db, admin), product, protector);

        await team.UpdateSecurityTechnicianAsync(current.Id, new(current.Version, "(31) 99999-0000", "529.982.247-25"), ct);
        var updated = await team.SecurityTechnicianAsync(current.Id, ct);
        Assert.Equal("***.***.*47-25", updated.Cpf);
        Assert.Equal("+5531999990000", updated.Mobile);
        var durable = await db.Memberships.AsNoTracking().SingleAsync(row => row.Id == current.Id, ct);
        Assert.NotNull(durable.SecurityTechnicianCpfProtected);
        Assert.DoesNotContain("52998224725", durable.SecurityTechnicianCpfProtected);
        Assert.Equal("52998224725", protector.CreateProtector("Tonni.Seguranca.Tecnico.Cpf.v1", admin.CompanyId.ToString("D"),
            updated.Branch.ToString("D"), updated.Id.ToString("D")).Unprotect(durable.SecurityTechnicianCpfProtected));
        Assert.DoesNotContain("CpfEnding", JsonSerializer.Serialize(updated));
        Assert.Null((await team.SecurityTechnicianAsync(secondLink.Id, ct)).Cpf);
        Assert.Null((await team.SecurityTechnicianAsync(secondLink.Id, ct)).Mobile);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => team.UpdateSecurityTechnicianAsync(current.Id, new(current.Version, "+5531999990000"), ct));

        var nonAdmin = await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var denied = new TeamAdministration(db, nonAdmin, new(db, nonAdmin), product, protector);
        await Assert.ThrowsAsync<AccessDenied>(() => denied.SecurityTechnicianAsync(current.Id, ct));
        await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var member = await team.MemberAsync(current.Id, ct);
        await team.UpdateMemberAsync(current.Id, new(member.Role, member.Permissions, false, member.Version, "Teste fictício"), ct);
        var inactive = Assert.Single(await team.SecurityTechniciansAsync(admin.BranchId, "tecnico", false, 0, 25, ct), row => row.Id == current.Id);
        Assert.Equal(updated.Cpf, inactive.Cpf);
        await team.UpdateSecurityTechnicianAsync(current.Id, new(inactive.Version, ClearCpf: true), ct);
        var cleared = await team.SecurityTechnicianAsync(current.Id, ct);
        Assert.Null(cleared.Cpf);
        Assert.Null(cleared.Mobile);
        Assert.All(await db.Audit.Where(row => row.EntityId == current.Id && row.Action.StartsWith("seguranca.tecnico_")).ToListAsync(ct),
            row => Assert.Null(row.Detail));
        await transaction.RollbackAsync(ct);
    }
}
