using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstArchiveRulesApplyToRevisionsAndRequireAnIndependentDecision()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var storage = new ArchiveTestStore();
        SstArchive For(Access access)
        {
            var audit = new AccessService(db, access);
            return new(db, access, audit, new(db, access, audit, product), storage, new(null, 0, false));
        }
        var administration = For(admin);
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var marker = Guid.NewGuid().ToString("N")[..8];
        var employer = await company.AddClientAsync(new("Empregador fictício " + marker, null, "Endereço de teste", "", ""), ct);
        var otherEmployer = await company.AddClientAsync(new("Outro empregador " + marker, null, "Endereço de teste", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = employer, Name = "Estabelecimento de teste", Responsible = "Pessoa fictícia" }, ct);
        var position = await structure.SaveAsync(SstStructure.Roles, null, new()
            { Parent = site, Name = "Função fictícia", Sector = "Setor fictício" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = position, Code = marker, Name = "Terceiro fictício", Employment = "Terceiro" }, ct);
        var today = SstTrainings.Today;
        var settings = new SstArchiveRuleInput(employer, "Validade de laudo " + marker, "Laudo", SstArchive.ThirdPartyScope,
            AttachmentDays: 3, ValidityRequired: true, ValidityDays: 90, ReminderDays: 40, ApprovalRequired: true,
            RecurrenceStart: today, RecurrenceMonths: 1);
        await Assert.ThrowsAsync<InvalidData>(() => administration.SaveRuleAsync(null, settings with { RecurrenceMonths = null }, ct));
        var rule = await administration.SaveRuleAsync(null, settings, ct);
        await Assert.ThrowsAsync<InvalidData>(() => administration.SaveRuleAsync(null, settings, ct));
        var current = await administration.RuleAsync(rule, ct);
        Assert.Equal(rule, Assert.Single((await administration.RulesAsync(current.Code, employer, SstArchive.ThirdPartyScope, false, 1, ct)).Rows).Record.Id);
        var copy = await administration.SaveRuleAsync(null, current.Input with { Employer = otherEmployer, Version = 0 }, ct);
        Assert.Equal(otherEmployer, (await administration.RuleAsync(copy, ct)).Record.EmployerId);
        var ordinary = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var membership = await db.Memberships.SingleOrDefaultAsync(row => row.AccountId == ordinary.User.Id && row.BranchId == admin.BranchId, ct);
        if (membership is null)
        {
            membership = new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = ordinary.User.Id };
            db.Memberships.Add(membership);
        }
        membership.Active = true;
        membership.Role = Roles.Technician;
        membership.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);
        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var author = For(technician);
        await Assert.ThrowsAsync<AccessDenied>(() => author.RuleAsync(rule, ct));
        var input = new SstArchiveInput(Guid.NewGuid(), employer, site, worker, "Laudo fictício " + marker, "Laudo", today, null);
        await Assert.ThrowsAsync<InvalidData>(() => author.SaveAsync(null, input with { EndsOn = today.AddDays(91) }, null, ct));
        var id = await author.SaveAsync(null, input, null, ct);
        Assert.Equal(id, await author.SaveAsync(null, input, null, ct));
        var draft = await author.DetailAsync(id, ct);
        var first = Assert.Single(draft.Versions);
        Assert.Equal(SstArchive.MissingAttachment, draft.Record.Status);
        Assert.Equal(today.AddDays(90), first.EndsOn);
        Assert.Equal(today.AddDays(3), first.Rule!.AttachBy);
        Assert.Equal(today.AddMonths(1), first.Rule.RenewOn);
        Assert.False(first.CanDownload);
        await Assert.ThrowsAsync<MissingRecord>(() => author.FileAsync(id, 1, false, ct));

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<InvalidData>(() => administration.ReviewRevisionAsync(id, new(draft.Record.Version, true, null), ct));
        await administration.SaveRuleAsync(rule, current.Input with { Name = "Prazo atualizado " + marker, ValidityDays = 60 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => administration.SaveRuleAsync(rule, current.Input, ct));
        Assert.Equal(1, (await administration.DetailAsync(id, ct)).Versions[0].Rule!.Version);
        var pdf = PdfReport.Create("Documento de teste", ["Arquivo fictício"]);
        Upload UploadPdf() => new("teste.pdf", new MemoryStream(pdf), pdf.Length);
        var selfReviewed = await administration.SaveAsync(null, input with { Operation = Guid.NewGuid() }, UploadPdf(), ct);
        await Assert.ThrowsAsync<AccessDenied>(() => administration.ReviewRevisionAsync(selfReviewed, new(1, true, null), ct));
        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        Assert.False((await author.DetailAsync(selfReviewed, ct)).Versions[0].CanDownload);
        await Assert.ThrowsAsync<MissingRecord>(() => author.FileAsync(selfReviewed, 1, false, ct));
        var revision = draft.Record.Input(Guid.NewGuid()) with { EndsOn = null };
        await author.SaveAsync(id, revision, UploadPdf(), ct);
        var submitted = await author.DetailAsync(id, ct);
        Assert.Equal(SstArchive.PendingReview, submitted.Record.Status);
        Assert.Equal(today.AddDays(60), submitted.Record.EndsOn);
        Assert.Equal(2, submitted.Versions[0].Rule!.Version);
        Assert.Equal(1, submitted.Versions[1].Rule!.Version);
        Assert.Equal(pdf, (await author.FileAsync(id, 2, false, ct)).Bytes);
        var notices = new AccountNotices(db, technician, new WorkService(db, technician, new(db, technician), product), archive: author);
        Assert.Contains(await notices.ListAsync(null, ct), notice => notice.Kind == "arquivo-vigencia" && notice.Path.EndsWith(id.ToString("D")));

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<InvalidData>(() => administration.ReviewRevisionAsync(id, new(submitted.Record.Version, false, ""), ct));
        Assert.Equal(SstArchive.PendingReview, (await administration.DetailAsync(id, ct)).Record.Status);
        await administration.ReviewRevisionAsync(id, new(submitted.Record.Version, false, "Ajustar informação fictícia."), ct);
        var returned = await administration.DetailAsync(id, ct);
        Assert.Equal(SstArchive.Returned, returned.Record.Status);
        Assert.Equal("Ajustar informação fictícia.", returned.Versions[0].Rule!.Reason);
        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await author.SaveAsync(id, returned.Record.Input(Guid.NewGuid()) with { Title = input.Title + " revisto" }, null, ct);
        var resubmitted = await author.DetailAsync(id, ct);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await administration.ReviewRevisionAsync(id, new(resubmitted.Record.Version, true, null), ct);
        var approved = await administration.DetailAsync(id, ct);
        Assert.Equal(SstArchive.Current, approved.Record.Status);
        Assert.True(approved.Versions[0].Rule!.Approved);
        Assert.False(approved.Versions[1].Rule!.Approved);
        Assert.Equal(pdf, (await administration.FileAsync(id, 3, false, ct)).Bytes);
        var savedRule = await administration.RuleAsync(rule, ct);
        await administration.SetRuleActiveAsync(rule, savedRule.Record.Version, false, ct);
        Assert.Single((await administration.RulesAsync(current.Code, employer, null, true, 1, ct)).Rows);
        await Assert.ThrowsAsync<InvalidData>(() => administration.SaveAsync(null, input with { Operation = Guid.NewGuid() }, null, ct));

        var sibling = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Administrator && SstArchive.CanUse(row));
        var outside = For(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.RuleAsync(rule, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReviewRevisionAsync(id, new(approved.Record.Version, true, null), ct));
        await transaction.RollbackAsync(ct);
    }
}
