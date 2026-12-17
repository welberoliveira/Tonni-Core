using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstExamActivityUsesOneScopeForIndicatorsRowsAndLatestFinancialValues()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var verifier = new FileVerification(null, 0, false);
        var people = new SstRelationships(db, structure, admin, audit, new ArchiveTestStore(), verifier);
        var service = new SstExams(db, admin, audit, structure, people, new WorkService(db, admin, audit, product));
        var today = SstTrainings.Today;
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador fictício " + stamp, null, "Endereço de teste", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Unidade fictícia", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        var alice = await WorkerAsync("Primeira pessoa");
        var bob = await WorkerAsync("Segunda pessoa");
        var otherWorker = await WorkerAsync("Fora do grupo");
        var group = await structure.SaveAsync(SstStructure.Groups, null, new()
            { Parent = site, Name = "Grupo selecionado", Environment = "Operação", Roles = [role], Workers = [alice, bob] }, ct);
        var doctor = await people.SavePersonAsync(null, new("Médica fictícia", "Medicina", "CRM fictício " + stamp, "Ocupacional", today.AddMonths(4), employer), ct);
        var priced = await ExamAsync(alice, today.AddDays(-25), "Procedimento selecionado", SstExams.Performed, today.AddDays(-2));
        var free = await ExamAsync(bob, today.AddDays(-2), "Atendimento com valor zero", SstExams.Performed, today.AddDays(-2));
        await ExamAsync(alice, today.AddDays(-1), "Atendimento sem valor", SstExams.Performed, today.AddDays(-1));
        var pending = await ExamAsync(alice, today, "Aguardando realização", SstExams.Scheduled);
        await ExamAsync(bob, today, "Convocado", SstExams.Invited);
        await ExamAsync(bob, today, "Ausência", SstExams.Absent);
        await ExamAsync(otherWorker, today, "Fora do grupo", SstExams.Performed, today);
        await ExamAsync(bob, today.AddDays(-30), "Fora do período", SstExams.Performed, today.AddDays(-30));

        var first = new SstExamValueInput(Guid.NewGuid(), 0, 120.40m, "Importação de valor fictício");
        Assert.Equal(1, await service.SaveValueAsync(priced, first, ct));
        Assert.Equal(1, await service.SaveValueAsync(priced, first, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveValueAsync(priced, first with { Amount = 99 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveValueAsync(priced, new(Guid.NewGuid(), 1, 1.005m, "Teste de precisão"), ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveValueAsync(pending, new(Guid.NewGuid(), 0, 99), ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveValueAsync(priced, new(Guid.NewGuid(), 1, 135.40m), ct));
        Assert.Equal(2, await service.SaveValueAsync(priced, new(Guid.NewGuid(), 1, 135.40m, "Correção fictícia"), ct));
        Assert.Equal(1, await service.SaveValueAsync(free, new(Guid.NewGuid(), 0, 0), ct));
        var record = await service.ReadValueAsync(priced, ct);
        Assert.Equal(new decimal?[] { 135.40m, 120.40m }, record.History.Select(row => row.Amount));

        var filter = new SstExamFilter(null, null, site, group, null, SstExams.Periodic, SstExams.ActivityAll, today.AddDays(-10), today);
        var all = await service.ActivityAsync(filter, 1, ct);
        Assert.Equal((6, 3, 2, 2, 6), (all.Launched, all.Completed, all.Ongoing, all.Workers, all.Entries.Rows.Count));
        Assert.Equal(new SstExamActivityMoney(135.40m, 2), all.Money);
        Assert.Contains(all.Entries.Rows, row => row.Id == priced && row.Day < all.From && row.PerformedOn >= all.From);
        Assert.Equal(2, (await service.ActivityAsync(filter with { Status = SstExams.ActivityOngoing }, 1, ct)).Entries.Rows.Count);
        Assert.Equal(3, (await service.ActivityAsync(filter with { Status = SstExams.Performed }, 1, ct)).Entries.Rows.Count);
        var searched = await service.ActivityAsync(filter with { Search = "Procedimento selecionado" }, 1, ct);
        Assert.Equal(priced, Assert.Single(searched.Entries.Rows).Id);
        Assert.Equal(new SstExamActivityMoney(135.40m, 1), searched.Money);
        Assert.Empty((await service.ActivityAsync(filter, 2, ct)).Entries.Rows);
        Assert.Equal(3, await service.SaveValueAsync(priced, new(Guid.NewGuid(), 2, null, "Retirada fictícia"), ct));
        Assert.Equal(new SstExamActivityMoney(0, 1), (await service.ActivityAsync(filter, 1, ct)).Money);
        Assert.Null((await service.ReadValueAsync(priced, ct)).Amount);

        await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var techAudit = new AccessService(db, technician);
        var operations = new SstExams(db, technician, techAudit, new(db, technician, techAudit, product), people, new(db, technician, techAudit, product));
        Assert.False(operations.MayFinance);
        var nonFinancial = await operations.ActivityAsync(filter, 1, ct);
        Assert.DoesNotContain("\"Money\"", JsonSerializer.Serialize(nonFinancial));
        await Assert.ThrowsAsync<AccessDenied>(() => operations.ReadValueAsync(priced, ct));
        var someOtherUnit = admin.Units.First(unit => unit.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", someOtherUnit.CompanyId, someOtherUnit.BranchId);
        var otherAudit = new AccessService(db, outside);
        var other = new SstExams(db, outside, otherAudit, new(db, outside, otherAudit, product), people, new(db, outside, otherAudit, product));
        Assert.Empty((await other.ActivityAsync(filter, 1, ct)).Entries.Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => other.ReadValueAsync(priced, ct));

        Task<Guid> WorkerAsync(string name) => structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = site, Role = role, Name = name, Code = Guid.NewGuid().ToString("N"), Employment = "Próprio" }, ct);
        async Task<Guid> ExamAsync(Guid worker, DateOnly scheduled, string procedure, string status, DateOnly? performed = null)
        {
            var id = await service.SaveAsync(null, new(worker, null, doctor, SstExams.Periodic, scheduled, "Registro de teste", procedure), ct);
            var row = await db.SstExams.SingleAsync(item => item.Id == id, ct);
            row.Status = status;
            row.PerformedOn = performed;
            await db.SaveChangesAsync(ct);
            return id;
        }
    }
}
