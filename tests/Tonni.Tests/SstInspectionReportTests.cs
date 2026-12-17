using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task InspectionReportUsesTheSelectedSectorAndPinnedChecklistWithScopedActions()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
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
        var (structure, inspections, prevention) = Services(admin);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, new(db, admin))
            .AddClientAsync(new("Empregador do relatório " + stamp, null, "Endereço de teste", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = client, Name = "Unidade de teste", Responsible = "Equipe" }, ct);
        var firstRole = await Role("Manutenção", "Operador");
        var secondRole = await Role("Manutenção", "Auxiliar");
        var officeRole = await Role("Escritório", "Analista");
        var onSite = await Group("GHE de manutenção", [firstRole, secondRole]);
        var outside = await Group("GHE de escritório", [officeRole]);
        var checklist = await inspections.SaveChecklistAsync(null, new("Inspeção " + stamp, "Inspeção de campo", "Proteção instalada?", false), ct);
        var day = SstTrainings.Today;
        var selected = await Inspect(onSite, "Pátio de manutenção", admin.User.Id, day, "Não");
        var technicianInspection = await Inspect(onSite, "Bancada auxiliar", technician.User.Id, day, "Sim");
        await Inspect(outside, "Sala de escritório", admin.User.Id, day, "Sim");
        await Inspect(onSite, "Histórico fora do período", admin.User.Id, day.AddDays(-8), "Sim");
        var draft = new SstInspectionInput { Establishment = site, Group = onSite, Checklist = checklist, Responsible = admin.User.Id,
            Kind = "Checklist", Location = "Inspeção em andamento", Day = day.AddDays(-15) };
        var pending = await inspections.SaveAsync(null, draft, null, ct);
        await inspections.SaveChecklistAsync(checklist, new("Inspeção revisada " + stamp, "Inspeção de campo", "Pergunta da revisão nova?", false, 1), ct);

        var firstAction = await Action("Corrigir proteção", admin.User.Id);
        await prevention.SaveAsync(SstPrevention.Actions, firstAction, new()
        {
            Source = selected, Name = "Corrigir proteção", Assignee = admin.User.Id, Deadline = day,
            State = "Em andamento", Version = 1
        }, ct);
        await Action("Verificar instalação", technician.User.Id);

        var filter = new SstInspectionReportFilter(site, "Manutenção", checklist, day.AddDays(-2), day, "concluidas", true, "Aberto");
        var options = await inspections.ReportOptionsAsync(ct);
        Assert.Single(options.Sectors, sector => sector.Establishment == site && sector.Name == "Manutenção");
        var report = await inspections.ReportAsync(filter, false, ct);
        Assert.Equal(new[] { selected, technicianInspection }.Order(), report.Inspections.Select(item => item.Inspection.Record.Id).Order());
        var inspected = Assert.Single(report.Inspections, item => item.Inspection.Record.Id == selected);
        Assert.Equal(1, inspected.Inspection.Checklist!.Revision);
        Assert.Equal("Proteção instalada?", Assert.Single(inspected.Inspection.Questions));
        Assert.Equal("Não", inspected.Inspection.Answers[1]);
        Assert.Equal("Verificar instalação", Assert.Single(inspected.Actions).Title);
        Assert.Empty((await inspections.ReportAsync(filter with { IncludeActions = false }, true, ct))
            .Inspections.SelectMany(item => item.Actions));
        Assert.Single((await inspections.ReportAsync(filter with { State = "desvios" }, false, ct)).Inspections);
        Assert.Empty((await inspections.ReportAsync(filter with { From = day.AddDays(1), To = day.AddDays(1) }, false, ct)).Inspections);
        await Assert.ThrowsAsync<InvalidData>(() => inspections.ReportAsync(filter with { Sector = "Setor inexistente" }, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => inspections.ReportAsync(filter with { From = day.AddDays(1) }, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => inspections.ReportAsync(filter with { State = "Encerrada" }, false, ct));

        var scopedTechnician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techReport = await Services(scopedTechnician).Inspections.ReportAsync(filter with { ActionState = null }, false, ct);
        Assert.Equal("Verificar instalação", Assert.Single(techReport.Inspections.SelectMany(item => item.Actions)).Title);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        membership.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        var withoutReports = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<AccessDenied>(() => Services(withoutReports).Inspections.ReportAsync(filter, true, ct));
        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Administrator);
        var other = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        await Assert.ThrowsAsync<InvalidData>(() => Services(other).Inspections.ReportAsync(filter, true, ct));

        var secondary = await inspections.SaveChecklistAsync(null, new("Segundo modelo " + stamp, "Inspeção de campo", "Acesso livre?", false), ct);
        var otherService = Services(other).Inspections;
        var otherChecklist = await otherService.SaveChecklistAsync(null, new("Outra filial " + stamp, "Inspeção de campo", "Sinalização visível?", false), ct);
        SstChecklistSelection[] batch = [new(checklist, 2), new(secondary, 1)];
        await Assert.ThrowsAsync<AccessDenied>(() => Services(scopedTechnician).Inspections.SetChecklistsActiveAsync(batch, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => inspections.SetChecklistsActiveAsync([batch[0], batch[0]], false, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => inspections.SetChecklistsActiveAsync([batch[0], new(otherChecklist, 1)], false, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inspections.SetChecklistsActiveAsync([batch[0], new(secondary, 2)], false, ct));
        Assert.True((await inspections.ChecklistAsync(checklist, null, ct)).Template.Active);
        Assert.True((await inspections.ChecklistAsync(secondary, null, ct)).Template.Active);
        Assert.True((await otherService.ChecklistAsync(otherChecklist, null, ct)).Template.Active);

        Assert.Equal(2, await inspections.SetChecklistsActiveAsync(batch, false, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inspections.SetChecklistsActiveAsync(batch, false, ct));
        SstChecklistSelection[] archived = [new(checklist, 3), new(secondary, 2)];
        Assert.Equal(0, await inspections.SetChecklistsActiveAsync(archived, false, ct));
        Assert.DoesNotContain(await inspections.TemplateOptionsAsync(ct), model => model.Id == checklist || model.Id == secondary);
        await Assert.ThrowsAsync<InvalidData>(() => inspections.SaveAsync(null, draft, null, ct));

        await inspections.SaveAsync(pending, draft with { Version = 1, Complete = true, Answers = new() { [1] = "Sim" } }, null, ct);
        var completed = await inspections.ReadAsync(pending, ct);
        Assert.Equal(1, completed.Record.ChecklistRevision);
        Assert.NotNull(completed.Record.Completed);
        Assert.Equal("Proteção instalada?", Assert.Single(completed.Questions));
        var historical = await inspections.ExportAsync(pending, ct);
        Assert.DoesNotContain("Pergunta da revis", System.Text.Encoding.Latin1.GetString(historical.Content));
        Assert.Contains("Prote", System.Text.Encoding.Latin1.GetString(historical.Content));

        Assert.Equal(2, await inspections.SetChecklistsActiveAsync(archived, true, ct));
        Assert.Equal([2, 1], await inspections.RevisionNumbersAsync(checklist, ct));
        Assert.Equal("Pergunta da revisão nova?", Assert.Single((await inspections.ChecklistAsync(checklist, null, ct)).Questions));

        var tomorrow = day.AddDays(1);
        var upcoming = draft with { Day = tomorrow, Location = "Inspeção futura da matriz" };
        var scheduled = await inspections.SaveAsync(null, upcoming, null, ct);
        var technicianScheduled = await inspections.SaveAsync(null,
            upcoming with { Responsible = technician.User.Id, Location = "Inspeção futura do técnico" }, null, ct);
        var archivedScheduled = await inspections.SaveAsync(null, upcoming with { Location = "Inspeção futura arquivada" }, null, ct);
        await inspections.SetActiveAsync(archivedScheduled, false, 1, ct);
        var dueToday = await inspections.SaveAsync(null, upcoming with { Day = day, Location = "Inspeção de hoje em aberto" }, null, ct);
        await inspections.SaveAsync(null, upcoming with { Day = null, Location = "Inspeção sem programação" }, null, ct);
        await inspections.SaveAsync(null, upcoming with { Kind = "Visual", Checklist = null, Location = "Vistoria de outro tipo" }, null, ct);

        var scheduledFilter = SstInspections.ScheduledFilter;
        var scheduledRows = await inspections.ListAsync(null, site, "Checklist", scheduledFilter, false, 1, ct, day, tomorrow);
        Assert.Equal(new[] { scheduled, technicianScheduled }.Order(), scheduledRows.Select(item => item.Record.Id).Order());
        Assert.All(scheduledRows, row => Assert.Equal("Programada", row.Situation));
        Assert.Equal("Em andamento", (await inspections.ReadAsync(dueToday, ct)).Situation);
        Assert.Equal("Arquivada", (await inspections.ReadAsync(archivedScheduled, ct)).Situation);
        var totals = Assert.Single(await inspections.TotalsAsync(site, day, tomorrow, ct), row => row.Kind == "Checklist");
        Assert.Equal(3, totals.Open);
        Assert.Equal(2, totals.Scheduled);
        var openRows = await inspections.ListAsync(null, site, "Checklist", "em-andamento", false, 1, ct, day, tomorrow);
        Assert.Equal(totals.Open, openRows.Count);
        var scheduledByTechnician = await Services(scopedTechnician).Inspections.ListAsync(null, site, null, scheduledFilter, false, 1, ct);
        Assert.Equal(technicianScheduled, Assert.Single(scheduledByTechnician).Record.Id);
        Assert.Empty(await otherService.ListAsync(null, null, null, scheduledFilter, false, 1, ct));

        var scheduledReport = await inspections.ReportAsync(filter with
        {
            State = scheduledFilter, From = day, To = tomorrow, IncludeActions = false, Kind = "Checklist"
        }, true, ct);
        Assert.Equal("Programadas", scheduledReport.State);
        Assert.Equal(scheduledRows.Select(item => item.Record.Id).Order(),
            scheduledReport.Inspections.Select(item => item.Inspection.Record.Id).Order());
        await Assert.ThrowsAsync<InvalidData>(() => inspections.SaveAsync(scheduled,
            upcoming with { Version = 1, Complete = true, Answers = new() { [1] = "Sim" } }, null, ct));
        await inspections.SaveAsync(scheduled, upcoming with { Version = 1, Day = day }, null, ct);
        Assert.Equal(technicianScheduled, Assert.Single(await inspections.ListAsync(null, site, "Checklist", scheduledFilter, false, 1, ct)).Record.Id);
        await transaction.RollbackAsync(ct);

        Task<Guid> Role(string sector, string name) => structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Sector = sector, Name = name }, ct);
        Task<Guid> Group(string name, Guid[] roles) => structure.SaveAsync(SstStructure.Groups, null, new()
        { Parent = site, Name = name, Environment = "Ambiente", Roles = roles }, ct);
        Task<Guid> Inspect(Guid group, string location, Guid owner, DateOnly date, string answer) => inspections.SaveAsync(null, new()
        {
            Establishment = site, Group = group, Checklist = checklist, Responsible = owner, Kind = "Checklist", Location = location, Day = date,
            Complete = true, Answers = new() { [1] = answer }, Deviation = answer == "Não" ? "Falta proteção na máquina" : null
        }, null, ct);
        Task<Guid> Action(string title, Guid owner) => prevention.SaveAsync(SstPrevention.Actions, null, new()
        { Source = selected, Name = title, Assignee = owner, Deadline = day, State = "Aberto" }, ct);
        (SstStructure Structure, SstInspections Inspections, SstPrevention Prevention) Services(Access user)
        {
            var audit = new AccessService(db, user);
            var workspace = new SstStructure(db, user, audit, Products.Find("sst")!);
            var store = new ArchiveTestStore();
            var verifier = new FileVerification(null, 0, false);
            var actions = new SstPrevention(db, user, audit, Products.Find("sst")!, store, verifier);
            return (workspace, new(db, workspace, actions, user, audit, store, verifier), actions);
        }
    }
}
