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
    public async Task DeviationCategoriesAndMonthlyGoalsDriveTheScopedDashboardAndCsv()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var membership = await db.Memberships.SingleOrDefaultAsync(row => row.AccountId == technician.User.Id && row.BranchId == admin.BranchId, ct);
        if (membership is null)
        {
            membership = new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = technician.User.Id };
            db.Memberships.Add(membership);
        }
        membership.Active = true;
        membership.Role = Roles.Technician;
        membership.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var (config, inspections, dashboard, structure) = Services(admin);
        var company = new CompanyService(db, admin, new(db, admin));
        var employer = await company.AddClientAsync(new("Empregador " + suffix, null, "Endereço fictício", "", ""), ct);
        var contractor = await company.AddClientAsync(new("Prestadora " + suffix, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = employer, Name = "Local fictício " + suffix, Responsible = "Pessoa fictícia" }, ct);
        var categoryInput = new SstDeviationCategoryInput(Guid.NewGuid(), "Equipamentos " + suffix);
        var category = await config.SaveCategoryAsync(null, categoryInput, ct);
        Assert.Equal(category, await config.SaveCategoryAsync(null, categoryInput, ct));
        await Assert.ThrowsAsync<InvalidData>(() => config.SaveCategoryAsync(null, categoryInput with { Operation = Guid.NewGuid() }, ct));
        var child = await config.SaveCategoryAsync(null, new(Guid.NewGuid(), "Proteção", category), ct);
        var option = await config.CategoryAsync(child, ct);
        Assert.Matches("^DV[0-9]{3,}$", option.Code);
        Assert.Equal(categoryInput.Name + " · Proteção", option.Label);
        await Assert.ThrowsAsync<InvalidData>(() => config.SaveCategoryAsync(null, new(Guid.NewGuid(), "Nível inválido", child), ct));
        await config.SaveCategoryAsync(child, new(Guid.NewGuid(), "Proteção de máquina", category, 1), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => config.SaveCategoryAsync(child, new(Guid.NewGuid(), "Alteração antiga", category, 1), ct));

        var day = SstTrainings.Today;
        var inspectionTargets = new int?[12];
        var deviationTargets = new int?[12];
        inspectionTargets[day.Month - 1] = 2;
        deviationTargets[day.Month - 1] = 2;
        var input = new SstDeviationGoalInput { Operation = Guid.NewGuid(), Auditor = technician.User.Id, Leader = admin.User.Id,
            Establishment = site, Year = day.Year, Route = "Rota " + suffix, Inspections = inspectionTargets, Deviations = deviationTargets };
        await Assert.ThrowsAsync<InvalidData>(() => config.SaveGoalAsync(null, input with { Leader = technician.User.Id }, ct));
        var goal = await config.SaveGoalAsync(null, input, ct);
        Assert.Equal(goal, await config.SaveGoalAsync(null, input, ct));
        await Assert.ThrowsAsync<InvalidData>(() => config.SaveGoalAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        var goalRow = await config.GoalAsync(goal, ct);
        Assert.Equal(input.Inspections, goalRow.Input(Guid.NewGuid()).Inspections);
        await config.SaveGoalAsync(goal, goalRow.Input(Guid.NewGuid()) with { Route = input.Route + " atualizada" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => config.SaveGoalAsync(goal, goalRow.Input(Guid.NewGuid()), ct));

        var reportScope = new SstDeviationFilter(day, day, Site: site);
        var baseInspection = new SstInspectionInput { Establishment = site, Kind = "Visual", Location = "Área fictícia " + suffix,
            Day = day, Responsible = technician.User.Id, Operation = Guid.NewGuid(), Complete = true };
        var classified = baseInspection with { Deviation = "=Exemplo de proteção", DeviationCategory = child, ObservedEmployment = "Terceiro",
            ObservedContractor = contractor };
        await Assert.ThrowsAsync<InvalidData>(() => inspections.SaveAsync(null, classified with { ObservedEmployment = "Próprio" }, null, ct));
        await Assert.ThrowsAsync<InvalidData>(() => inspections.SaveAsync(null, classified with { DeviationCategory = Guid.NewGuid() }, null, ct));
        var draft = await inspections.SaveAsync(null, classified with { Complete = false }, null, ct);
        await inspections.SaveAsync(draft, baseInspection with { Operation = Guid.NewGuid(), Version = 1, Deviation = classified.Deviation }, null, ct);
        var persisted = await inspections.ReadAsync(draft, ct);
        Assert.Equal((child, contractor), (persisted.Record.DeviationCategoryId, persisted.Record.ObservedContractorId));
        Assert.Equal("Proteção de máquina", persisted.DeviationCategory);
        await inspections.SaveAsync(null, baseInspection with { Operation = Guid.NewGuid() }, null, ct);
        await inspections.SaveAsync(null, baseInspection with { Operation = Guid.NewGuid(), Deviation = "Ocorrência anterior sem categoria",
            Responsible = admin.User.Id, ObservedEmployment = "Próprio" }, null, ct);
        var report = await dashboard.ReadAsync(reportScope, 1, ct);
        Assert.Equal((3, 2, 66.7m), (report.Total.Inspections, report.Total.Deviations, report.Total.Rate));
        Assert.Equal(2, report.Categories.Length);
        Assert.Equal(1, Assert.Single(report.Categories, row => row.Id == child).Monthly[0]);
        var person = Assert.Single(report.Auditors, row => row.Person == technician.User.Id);
        var lead = Assert.Single(report.Leaders);
        Assert.Equal((2, 100m, 50m), (person.Inspections.Realized, person.Inspections.Percent, person.Deviations.Percent));
        Assert.Equal(person.Deviations, lead.Deviations);
        Assert.Equal(admin.User.Id, lead.Person);
        var scoped = reportScope with { Category = category, Route = input.Route + " atualizada", Employment = "Terceiro", Contractor = contractor,
            Leader = admin.User.Id, PrincipalSite = site };
        Assert.Equal(draft, Assert.Single((await dashboard.ReadAsync(scoped, 1, ct)).Entries).Id);
        Assert.Empty((await dashboard.ReadAsync(scoped with { PrincipalSite = Guid.NewGuid() }, 1, ct)).Entries);
        Assert.Empty((await dashboard.ReadAsync(scoped with { ExactCategory = true }, 1, ct)).Entries);
        var csv = Encoding.UTF8.GetString((await dashboard.ExportAsync(scoped, "registros", ct)).Content);
        Assert.Contains(persisted.Code, csv);
        Assert.Contains("'=Exemplo de proteção", csv);
        Assert.DoesNotContain("Ocorrência anterior sem categoria", csv);

        await Assert.ThrowsAsync<InvalidData>(() => config.SetCategoryActiveAsync(category, false, 1, ct));
        await config.SetCategoryActiveAsync(child, false, 2, ct);
        await config.SetCategoryActiveAsync(category, false, 1, ct);
        Assert.Equal(draft, Assert.Single((await dashboard.ReadAsync(scoped, 1, ct)).Entries).Id);
        Assert.DoesNotContain(await config.CategoryOptionsAsync(null, ct), row => row.Record.Id == child);
        await Assert.ThrowsAsync<InvalidData>(() => config.SetCategoryActiveAsync(child, true, 3, ct));
        await config.SetCategoryActiveAsync(category, true, 2, ct);
        await config.SetCategoryActiveAsync(child, true, 3, ct);
        await config.SetGoalActiveAsync(goal, false, 2, ct);
        Assert.Null(Assert.Single((await dashboard.ReadAsync(reportScope, 1, ct)).Auditors, row => row.Person == technician.User.Id).Deviations.Target);
        await config.SetGoalActiveAsync(goal, true, 3, ct);

        var (restricted, _, ownDashboard, _) = Services(await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.GoalAsync(goal, ct));
        var own = await ownDashboard.ReadAsync(reportScope, 1, ct);
        Assert.Equal(technician.User.Id, Assert.Single(own.Auditors).Person);
        Assert.Equal(draft, Assert.Single(own.Entries).Id);
        var sibling = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Administrator);
        var (outside, _, outsideDashboard, _) = Services(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.CategoryAsync(child, ct));
        Assert.Empty((await outsideDashboard.ReadAsync(reportScope, 1, ct)).Entries);
        await transaction.RollbackAsync(ct);

        (SstDeviationConfiguration, SstInspections, SstDeviationReports, SstStructure) Services(Access user)
        {
            var trace = new AccessService(db, user);
            var objects = new ArchiveTestStore();
            var verifier = new FileVerification(null, 0, false);
            var workspace = new SstStructure(db, user, trace, product);
            var prevention = new SstPrevention(db, user, trace, product, objects, verifier);
            var configuration = new SstDeviationConfiguration(db, user, trace, workspace, prevention);
            var inspectionService = new SstInspections(db, workspace, prevention, user, trace, objects, verifier);
            return (configuration, inspectionService, new(db, user, trace, inspectionService, configuration), workspace);
        }
    }
}
