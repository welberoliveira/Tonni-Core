using System.Data;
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
    public async Task ThirdPartyDocumentsUseEmployerRulesAndKeepRevisionsPrivate()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var clients = new CompanyService(db, admin, audit);
        var store = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var archive = For(admin);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await Employer("Principal");
        var anotherEmployer = await Employer("Secundário");
        var party = await Contractor(employer, "Prestador principal");
        var wrongParty = await Contractor(anotherEmployer, "Prestador secundário");
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Local fictício", Responsible = "Responsável de teste" }, ct);
        var today = SstTrainings.Today;
        var rule = await archive.SaveRuleAsync(null, new(employer, "Regra do prestador " + stamp, "Licenças", SstArchive.ThirdPartyScope,
            AttachmentDays: 2, ValidityDays: 45, ApprovalRequired: true), ct);
        await archive.SaveRuleAsync(null, new(employer, "Regra geral " + stamp, "Licenças", SstArchive.EmployerScope,
            ValidityDays: 10), ct);
        var person = new Account { Issuer = "tonni-local:sst", Subject = "teste-arquivo-terceiro-" + stamp, Name = "Autora fictícia" };
        db.Accounts.Add(person);
        db.Credentials.Add(new() { AccountId = person.Id, Login = person.Subject, PasswordHash = IdentitySecurity.HashPassword(Guid.NewGuid().ToString()) });
        db.Memberships.Add(new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = person.Id,
            Role = Roles.Technician, Permissions = [Permission.Operations, Permission.Reports] });
        await db.SaveChangesAsync(ct);
        var technician = new Access();
        await new AccessService(db, technician).ResolveLocalAsync(person.Id, true, admin.CompanyId, admin.BranchId, ct);
        var writer = For(technician);
        var input = new SstArchiveInput(Guid.NewGuid(), employer, null, null, "Licença de teste " + stamp, "Licenças", today, null, ThirdParty: party);
        await Assert.ThrowsAsync<InvalidData>(() => writer.SaveAsync(null, input with { ThirdParty = wrongParty }, null, ct));
        await Assert.ThrowsAsync<InvalidData>(() => writer.SaveAsync(null, input with { Site = site }, null, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => writer.SaveAsync(null, input with { Category = SstArchive.Health, Clinical = true }, null, ct));

        var id = await writer.SaveAsync(null, input, null, ct);
        Assert.Equal(id, await writer.SaveAsync(null, input, null, ct));
        var pending = await writer.DetailAsync(id, ct);
        Assert.Equal(party, pending.Record.ThirdPartyId);
        Assert.Equal(SstArchive.ThirdPartyScope, pending.Record.Scope);
        Assert.Equal(SstArchive.MissingAttachment, pending.Record.Status);
        Assert.Equal(today.AddDays(45), pending.Record.EndsOn);
        Assert.Equal(today.AddDays(2), pending.Versions[0].Rule!.AttachBy);
        await Assert.ThrowsAsync<InvalidData>(() => writer.SaveAsync(id, pending.Record.Input(Guid.NewGuid()) with { ThirdParty = null }, null, ct));

        var pdf = PdfReport.Create("Licença fictícia", ["Documento de teste"]);
        await writer.SaveAsync(id, pending.Record.Input(Guid.NewGuid()), new("licenca.pdf", new MemoryStream(pdf), pdf.Length), ct);
        var withAttachment = await writer.DetailAsync(id, ct);
        Assert.Equal(SstArchive.PendingReview, withAttachment.Record.Status);
        Assert.Equal(pdf, (await writer.FileAsync(id, 2, preview: true, ct)).Bytes);
        await Assert.ThrowsAsync<AccessDenied>(() => writer.ReviewRevisionAsync(id, new(withAttachment.Record.Version, true, null), ct));
        await archive.ReviewRevisionAsync(id, new(withAttachment.Record.Version, true, null), ct);
        var approved = await archive.DetailAsync(id, ct);
        Assert.Equal(SstArchive.Current, approved.Record.Status);
        Assert.Equal(new[] { 2, 1 }, approved.Versions.Select(revision => revision.Revision));
        Assert.All(approved.Versions, revision => Assert.Equal("Regra do prestador " + stamp, revision.Rule!.Name));
        Assert.Equal(rule, await db.SstArchiveAppliedRules.AsNoTracking().Where(row => row.RuleName == approved.Versions[0].Rule!.Name)
            .Select(row => row.RuleId).Distinct().SingleAsync(ct));
        Assert.Equal(id, Assert.Single((await archive.ListAsync(new(Search: "Prestador principal " + stamp, Scope: SstArchive.ThirdPartyScope, ThirdParty: party), 1, ct)).Rows).Id);
        Assert.Empty((await archive.ListAsync(new(ThirdParty: wrongParty), 1, ct)).Rows);
        Assert.Equal(new SstArchiveCount(SstArchive.ThirdPartyScope, SstArchive.Current, 1),
            Assert.Single((await archive.DashboardAsync(new(ThirdParty: party), ct)).Counts));

        var wrongEmployerConstraint = await Assert.ThrowsAsync<MySqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE sst_arquivo_digital SET third_party_id={wrongParty} WHERE id={id}", ct));
        Assert.Equal(1452, wrongEmployerConstraint.Number);
        var competingScopeConstraint = await Assert.ThrowsAsync<MySqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE sst_arquivo_digital SET establishment_id={site} WHERE id={id}", ct));
        Assert.Equal(3819, competingScopeConstraint.Number);

        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && SstArchive.CanUse(unit));
        var outside = For(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        Assert.Empty((await outside.ListAsync(new(ThirdParty: party), 1, ct)).Rows);
        Assert.Equal(0, (await outside.DashboardAsync(new(ThirdParty: party), ct)).Total);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.DetailAsync(id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.FileAsync(id, 2, preview: false, ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> Employer(string name) => clients.AddClientAsync(new(name + " " + stamp, null, "Rua fictícia", "", ""), ct);
        Task<Guid> Contractor(Guid parent, string name) => structure.SaveAsync(SstStructure.ThirdParties, null,
            new() { Parent = parent, Name = name + " " + stamp, TaxId = "12.ABC.345/0001-67" }, ct);
        SstArchive For(Access actor)
        {
            var trace = new AccessService(db, actor);
            return new(db, actor, trace, new(db, actor, trace, product), store, verifier);
        }
    }
}
