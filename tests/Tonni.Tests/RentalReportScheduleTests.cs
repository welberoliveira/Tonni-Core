using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalReportSchedulesPersistOnePlanAndUseTheSamePeriodForReportExports()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de agendamento", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var reports = RentalReports(db, admin, product);
        var clock = new ScheduledReportClock(new(2026, 2, 1, 13, 0, 0, TimeSpan.Zero));
        var schedules = new RentalReportSchedules(db, admin, audit, product, reports, clock);
        var options = await schedules.OptionsAsync(ct);
        Assert.Equal(24, options.Reports.Count);
        Assert.Contains(options.Reports, item => item.Key == RentalManagementReports.WeeklyReport);
        Assert.DoesNotContain(options.Reports, item => item.Key == RentalManagementReports.Occupancy);
        Assert.DoesNotContain(options.Reports, item => item.Key == RentalManagementReports.CashForecast);
        var account = Assert.Single(options.Recipients, item => item.Id == admin.User.Id);
        Assert.Contains("***", account.Address);
        var input = new RentalReportScheduleInput("DRE mensal fictício", RentalManagementReports.Dre, RentalReportSchedules.Monthly,
            31, new(8, 0), "pdf", account.Id, Operation: Guid.NewGuid());
        var preview = await schedules.PreviewAsync(input, ct);
        Assert.Equal(new DateTimeOffset(2026, 2, 28, 11, 0, 0, TimeSpan.Zero), preview.Next);
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)), (preview.From, preview.To));
        Assert.True(preview.IncludesAmounts);

        var cash = new WorkshopCash(db, admin, audit, product);
        await cash.SaveAsync(null, new(Guid.NewGuid(), new(2026, 1, 12), WorkshopCash.EntryIn, "Receita fictícia", "", 273.40m), ct);
        var id = await schedules.SaveAsync(null, input, ct);
        Assert.Equal(id, await schedules.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => schedules.SaveAsync(null, input with { Name = "Outro agendamento" }, ct));
        var plan = await db.Jobs.SingleAsync(job => job.BranchId == branch && job.Kind == RentalReportSchedules.PlanJob, ct);
        Assert.Equal(preview.Next, plan.Available);
        Assert.Contains(id.ToString("D"), plan.Payload);
        clock.UtcNow = preview.Next;
        var next = await schedules.PreviewAsync(input, ct);
        Assert.Equal(new DateTimeOffset(2026, 3, 31, 11, 0, 0, TimeSpan.Zero), next.Next);
        var expected = await reports.ReadAsync(input.View, preview.From, preview.To, null, null, null, true, ct);
        Assert.Contains("273,40", Encoding.Latin1.GetString(RentalManagementReportOutput.Pdf(expected)));
        Assert.Empty((await schedules.ReadAsync(id, 1, ct)).Runs);

        var originalBranch = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var outside = new RentalReportSchedules(db, originalBranch, new(db, originalBranch), product, RentalReports(db, originalBranch, product), clock);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync(id, 1, ct));
        var tech = await SignIn(db, "tecnico");
        var denied = new RentalReportSchedules(db, tech, new(db, tech), product, RentalReports(db, tech, product), clock);
        await Assert.ThrowsAsync<AccessDenied>(() => denied.OptionsAsync(ct));
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task RentalReportSchedulesRecheckTheRecipientAndReplacePausedOccurrences()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de destinatários", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var reports = RentalReports(db, admin, product);
        var clock = new ScheduledReportClock(new(2026, 2, 22, 13, 30, 0, TimeSpan.Zero));
        var schedules = new RentalReportSchedules(db, admin, new(db, admin), product, reports, clock);
        var unique = Guid.NewGuid().ToString("N")[..10];
        var person = new Account { Name = "Destinatário fictício", Email = $"{unique}@example.invalid", Issuer = "teste", Subject = unique };
        db.Accounts.Add(person);
        var recipient = new Credential { AccountId = person.Id, Login = "agendado-" + unique, Email = person.Email, EmailVerified = true };
        var membership = new Membership { AccountId = person.Id, CompanyId = admin.CompanyId, BranchId = branch,
            Role = Roles.Administrator, Permissions = [Permission.Operations, Permission.Reports] };
        db.AddRange(recipient, membership);
        await db.SaveChangesAsync(ct);

        var input = new RentalReportScheduleInput("Locações semanais fictícias", RentalManagementReports.Booked, RentalReportSchedules.Weekly,
            5, new(8, 0), "csv", person.Id);
        await Assert.ThrowsAsync<AccessDenied>(() => schedules.PreviewAsync(input with { View = RentalManagementReports.Dre }, ct));
        var preview = await schedules.PreviewAsync(input, ct);
        Assert.Equal(new DateTimeOffset(2026, 2, 27, 11, 0, 0, TimeSpan.Zero), preview.Next);
        Assert.False(preview.IncludesAmounts);
        var id = await schedules.SaveAsync(null, input, ct);
        var obsolete = await db.Jobs.SingleAsync(job => job.BranchId == branch && job.Kind == RentalReportSchedules.PlanJob, ct);
        await schedules.ChangeStatusAsync(id, 1, false, ct);
        Assert.Null(await schedules.PlanAsync(obsolete, ct));
        Assert.False(Assert.Single((await schedules.ListAsync(null, true, 1, ct)).Items).Active);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => schedules.ChangeStatusAsync(id, 1, true, ct));
        var original = recipient.Email;
        recipient.Email = "alterado-" + original;
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<InvalidData>(() => schedules.ChangeStatusAsync(id, 2, true, ct));
        Assert.False((await schedules.ReadAsync(id, 1, ct)).Row.Active);
        recipient.Email = original;
        await db.SaveChangesAsync(ct);
        await schedules.ChangeStatusAsync(id, 2, true, ct);
        Assert.Null(await schedules.PlanAsync(obsolete, ct));
        var current = await schedules.ReadAsync(id, 1, ct);
        Assert.True(current.Row.Active);
        Assert.Equal(3, current.Input.Version);
        Assert.Equal(preview.Next, current.Row.NextAt);
        var filtered = await reports.ReadAsync(input.View, preview.From, preview.To, null, null, null, true, ct, includeAmounts: preview.IncludesAmounts);
        var csv = Encoding.UTF8.GetString(RentalManagementReportOutput.Csv(filtered));
        Assert.DoesNotContain("Valor combinado", csv);
        Assert.Contains("20/02/2026", csv);
        await transaction.RollbackAsync(ct);
    }

    private sealed class ScheduledReportClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}
