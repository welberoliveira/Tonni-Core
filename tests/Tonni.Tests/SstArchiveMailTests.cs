using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstArchiveSchedulesMailOncePerRevisionAndConfiguredRecipient()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var original = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var membership = await db.Memberships.SingleOrDefaultAsync(row => row.AccountId == original.User.Id && row.BranchId == admin.BranchId, ct);
        if (membership is null)
        {
            membership = new Membership { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = original.User.Id };
            db.Memberships.Add(membership);
        }
        membership.Active = true;
        membership.Role = Roles.Technician;
        membership.Permissions = [Permission.Operations, Permission.Reports];
        var address = await db.Credentials.SingleAsync(row => row.AccountId == original.User.Id, ct);
        address.EmailVerified = true;
        await db.SaveChangesAsync(ct);
        var audit = new AccessService(db, admin);
        var archive = new SstArchive(db, admin, audit, new(db, admin, audit, product), new ArchiveTestStore(), new(null, 0, false));
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador de teste " + stamp, null, "Teste", "", ""), ct);
        Assert.Contains(await archive.RecipientOptionsAsync(ct), option => option.Id == original.User.Id);
        var recipients = new HashSet<Guid> { admin.User.Id, original.User.Id };
        var policy = new SstArchiveRuleInput(employer, "E-mail de teste " + stamp, "Laudo", SstArchive.EmployerScope,
            AttachmentRequired: false, ValidityDays: 10, ReminderDays: 25, Recipients: [.. recipients]);
        await Assert.ThrowsAsync<InvalidData>(() => archive.SaveRuleAsync(null, policy with { Recipients = [Guid.NewGuid()] }, ct));
        var rule = await archive.SaveRuleAsync(null, policy, ct);
        Assert.True(recipients.SetEquals((await archive.RuleAsync(rule, ct)).Recipients!));
        var today = SstTrainings.Today;
        var input = new SstArchiveInput(Guid.NewGuid(), employer, null, null, "Título interno " + stamp, "Laudo", today, null);
        var document = await archive.SaveAsync(null, input, null, ct);
        Assert.Equal(document, await archive.SaveAsync(null, input, null, ct));
        var version = (await archive.DetailAsync(document, ct)).Record.Version;
        var initialRevision = await db.SstArchiveRevisions.SingleAsync(row => row.DocumentId == document, ct);
        var initial = await db.SstArchiveMails.Where(row => row.RevisionId == initialRevision.Id).ToArrayAsync(ct);
        Assert.Equal(2, initial.Length);
        Assert.All(initial, mail => Assert.Equal(today.AddDays(10), mail.Due));
        var first = initial.Single(row => row.AccountId == admin.User.Id);
        var firstJob = await db.Jobs.SingleAsync(row => row.Id == first.Id, ct);
        Assert.Equal("{}", firstJob.Payload);
        Assert.True(firstJob.Available < DateTimeOffset.UtcNow);
        await archive.SaveAsync(document, input with { Operation = Guid.NewGuid(), Version = version, Title = input.Title + " revisado" }, null, ct);
        var currentRevision = await db.SstArchiveRevisions.SingleAsync(row => row.DocumentId == document && row.Number == 2, ct);
        var current = await db.SstArchiveMails.Where(row => row.RevisionId == currentRevision.Id).ToArrayAsync(ct);
        Assert.Equal(2, current.Length);
        Assert.True(recipients.SetEquals(current.Select(row => row.AccountId)));
        var history = (await archive.DetailAsync(document, ct)).Mail!;
        Assert.Equal(4, history.Count);
        Assert.All(history, row => Assert.Equal("Agendado", row.Status));

        var bypass = await archive.RuleAsync(rule, ct);
        await archive.SaveRuleAsync(rule, bypass.Input with { Recipients = [] }, ct);
        var detached = await archive.RuleAsync(rule, ct);
        Assert.Empty(detached.Recipients!);
        var another = await archive.SaveAsync(null, input with { Operation = Guid.NewGuid() }, null, ct);
        Assert.Empty((await archive.DetailAsync(another, ct)).Mail!);
        await transaction.RollbackAsync(ct);
    }
}
