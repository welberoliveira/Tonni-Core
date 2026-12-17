using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstArchiveAppliesCipaRulesAndPreservesCycleAccessAndScope()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var person = new Account { Issuer = "tonni-local:sst", Subject = "cipa-" + stamp, Name = "Técnica fictícia" };
        var permissions = new[] { Permission.Operations, Permission.Reports };
        db.AddRange(person, new Credential { AccountId = person.Id, Login = person.Subject, PasswordHash = IdentitySecurity.HashPassword(Guid.NewGuid().ToString()) },
            new Membership { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = person.Id, Role = Roles.Technician, Permissions = permissions });
        await db.SaveChangesAsync(ct);
        var existingTech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var membership = await db.Memberships.SingleOrDefaultAsync(row => row.AccountId == existingTech.User.Id && row.BranchId == admin.BranchId, ct);
        if (membership is null)
        {
            membership = new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = existingTech.User.Id };
            db.Memberships.Add(membership);
        }
        membership.Active = true;
        membership.Role = Roles.Technician;
        membership.Permissions = permissions;
        await db.SaveChangesAsync(ct);

        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var employer = await company.AddClientAsync(new("Empregador fictício " + stamp, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = employer, Name = "Local da CIPA " + stamp, Responsible = "Responsável fictício" }, ct);
        var otherSite = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = employer, Name = "Outro local " + stamp, Responsible = "Responsável fictício" }, ct);
        var administration = For(admin);
        var today = SstTrainings.Today;
        var siteRule = await administration.SaveRuleAsync(null, new(employer, "Regra de local " + stamp, "Segurança", SstArchive.SiteScope,
            AttachmentRequired: false, ValidityDays: 30), ct);
        var cipaRule = await administration.SaveRuleAsync(null, new(employer, "Regra da CIPA " + stamp, "Segurança", SstArchive.CipaScope,
            AttachmentDays: 2, ValidityDays: 14, ApprovalRequired: true), ct);

        var owner = new Access();
        var ownerAudit = new AccessService(db, owner);
        await ownerAudit.ResolveLocalAsync(person.Id, true, admin.CompanyId, admin.BranchId, ct);
        var author = For(owner);
        var cipa = new SstCipa(db, owner, product, ownerAudit,
            new(db, product, new EphemeralDataProtectionProvider(), TimeProvider.System), storage, verifier);
        var cycle = await cipa.SaveAsync(null, new()
        {
            Operation = Guid.NewGuid(), Establishment = site, Title = "Ciclo fictício " + stamp, Commission = "Comissão fictícia",
            NoticeDay = today, RegistrationStart = today.AddDays(1), RegistrationEnd = today.AddDays(15), ElectionDay = today.AddDays(16),
            Opens = new(8, 0), Closes = new(17, 0), Seats = 1, Alternates = 1
        }, null, ct);
        Assert.Equal(cycle, Assert.Single(await author.CipaChoicesAsync(true, ct, cycle)).Id);
        var input = new SstArchiveInput(Guid.NewGuid(), employer, site, null, "Documento fictício " + stamp, "Segurança", today, null, Cipa: cycle);
        await Assert.ThrowsAsync<InvalidData>(() => author.SaveAsync(null, input with { Site = otherSite }, null, ct));
        var id = await author.SaveAsync(null, input, null, ct);
        Assert.Equal(id, await author.SaveAsync(null, input, null, ct));
        var detail = await author.DetailAsync(id, ct);
        Assert.Equal((cycle, SstArchive.CipaScope, SstArchive.MissingAttachment), (detail.Record.CipaId, detail.Record.Scope, detail.Record.Status));
        Assert.Equal(today.AddDays(14), detail.Record.EndsOn);
        await Assert.ThrowsAsync<InvalidData>(() => author.SaveAsync(id, detail.Record.Input(Guid.NewGuid()) with { Cipa = null }, null, ct));
        var pdf = PdfReport.Create("Documento fictício", ["Arquivo privado de teste"]);
        await author.SaveAsync(id, detail.Record.Input(Guid.NewGuid()), new("cipa.pdf", new MemoryStream(pdf), pdf.Length), ct);
        var revisited = await author.DetailAsync(id, ct);
        Assert.Equal(SstArchive.PendingReview, revisited.Record.Status);
        Assert.Equal(new[] { 2, 1 }, revisited.Versions.Select(row => row.Revision));
        Assert.All(revisited.Versions, row => Assert.Equal("Regra da CIPA " + stamp, row.Rule!.Name));
        Assert.Equal(pdf, (await author.FileAsync(id, 2, false, ct)).Bytes);

        var stranger = For(await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId));
        Assert.Empty(await stranger.CipaChoicesAsync(false, ct, cycle));
        Assert.Empty((await stranger.ListAsync(new(Cipa: cycle), 1, ct)).Rows);
        Assert.Equal(0, (await stranger.DashboardAsync(new(Cipa: cycle), ct)).Total);
        await Assert.ThrowsAsync<MissingRecord>(() => stranger.DetailAsync(id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => stranger.FileAsync(id, 2, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => stranger.SaveAsync(null, input with { Operation = Guid.NewGuid() }, null, ct));

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await administration.ReviewRevisionAsync(id, new(revisited.Record.Version, true, null), ct);
        var approved = await administration.DetailAsync(id, ct);
        Assert.True(approved.Versions[0].Rule!.Approved);
        Assert.Equal(cipaRule, await db.SstArchiveAppliedRules.Where(row => row.RuleName == approved.Versions[0].Rule!.Name)
            .Select(row => row.RuleId).Distinct().SingleAsync(ct));
        Assert.Equal(id, Assert.Single((await administration.ListAsync(new(Cipa: cycle, Scope: SstArchive.CipaScope), 1, ct)).Rows).Id);
        Assert.Equal(new SstArchiveCount(SstArchive.CipaScope, SstArchive.Current, 1),
            Assert.Single((await administration.DashboardAsync(new(Cipa: cycle), ct)).Counts));
        var regular = await administration.SaveAsync(null, input with { Operation = Guid.NewGuid(), Cipa = null }, null, ct);
        Assert.Equal(today.AddDays(30), (await administration.DetailAsync(regular, ct)).Record.EndsOn);
        Assert.Equal(siteRule, await db.SstArchiveAppliedRules.Where(row => row.RuleName == "Regra de local " + stamp).Select(row => row.RuleId).SingleAsync(ct));
        var invalid = await Assert.ThrowsAsync<MySqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE sst_arquivo_digital SET establishment_id = {otherSite} WHERE id = {id}", ct));
        Assert.Equal(1452, invalid.Number);
        var sibling = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && SstArchive.CanUse(row));
        var outside = For(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        Assert.Empty(await outside.CipaChoicesAsync(false, ct, cycle));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.FileAsync(id, 2, false, ct));
        await transaction.RollbackAsync(ct);

        SstArchive For(Access access)
        {
            var trace = new AccessService(db, access);
            return new(db, access, trace, new(db, access, trace, product), storage, verifier);
        }
    }
}
