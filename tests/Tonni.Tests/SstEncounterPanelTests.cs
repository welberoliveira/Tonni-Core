using System.Data;
using System.Text.Json;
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
    public async Task SstEncounterPanelScopesCpfBatchEsocialAndReceivables()
    {
        await using var db = Open("sst");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var ordinary = await SignIn(db, "admin");
        var admin = await TestWithClinicalGrant(db, ordinary);
        var key = new EphemeralDataProtectionProvider();
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product, key);
        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var relationships = new SstRelationships(db, structure, admin, audit, storage, verifier);
        var panel = Service(admin);
        var stamp = "Painel fictício " + Guid.NewGuid().ToString("N")[..8];
        var today = SstTrainings.Today;
        const string cpf = "12345678909";
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new(stamp, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = client, Name = "Unidade fictícia", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = role, Name = "Primeira pessoa fictícia", Code = stamp + "1", Employment = "Próprio", LookupCpf = cpf }, ct);
        var anotherWorker = await structure.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = role, Name = "Segunda pessoa fictícia", Code = stamp + "2", Employment = "Próprio" }, ct);
        var clinician = await relationships.SavePersonAsync(null, new("Médica fictícia", "Medicina", "CRM " + stamp, "Ocupacional", today.AddMonths(2), client), ct);
        await Assert.ThrowsAsync<AccessDenied>(() => Service(ordinary).CreateCpfFilterAsync(cpf, ct));
        await Assert.ThrowsAsync<InvalidData>(() => panel.CreateCpfFilterAsync("111", ct));
        var token = await panel.CreateCpfFilterAsync(cpf, ct);
        Assert.DoesNotContain(cpf, token);
        Assert.False(await db.Audit.AnyAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId
            && row.Action == "sst.prontuario_buscar_cpf" && row.Detail != null && row.Detail.Contains(cpf), ct));

        var first = await panel.SaveAsync(null, new(worker, null, clinician, stamp + " antigo", today.AddDays(-7), "Registro fictício",
            Labels: "Rotina, Retorno, rotina"), null, ct);
        var second = await panel.SaveAsync(null, new(anotherWorker, null, clinician, stamp + " recente", today, "Outro registro fictício",
            Labels: "Retorno"), null, ct);
        var subset = new SstEncounterFilter(null, null, site, stamp, null, today, today, Label: "Retorno", CpfFilter: token);
        Assert.Empty((await panel.ListAsync(subset, 1, ct)).Rows);
        var historical = Assert.Single((await panel.ListAsync(subset with { EntireHistory = true }, 1, ct)).Rows);
        Assert.Equal(first, historical.Id);
        Assert.Equal("Rotina, Retorno", historical.Labels);
        Assert.Equal(stamp, historical.Employer);
        Assert.Equal(second, Assert.Single((await panel.ListAsync(subset with { CpfFilter = null, WorkerName = "Segunda" }, 1, ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => panel.ListAsync(subset with { CpfFilter = "inválido" }, 1, ct));
        await Assert.ThrowsAsync<InvalidData>(() => panel.ListAsync(subset with { CpfFilter = null, EntireHistory = true }, 1, ct));
        await Assert.ThrowsAsync<InvalidData>(() => panel.ChangeBatchAsync(new([new(first, 1), new(first, 1)], SstEncounters.InQueue), ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => panel.ChangeBatchAsync(new([new(first, 1), new(second, 2)], SstEncounters.InQueue), ct));
        Assert.Equal(SstEncounters.Triage, (await panel.ReadAsync(first, ct)).Record.Status);
        Assert.Equal(2, await panel.ChangeBatchAsync(new([new(first, 1), new(second, 1)], SstEncounters.InQueue), ct));
        var queue = await panel.ListAsync(new(null, null, site, stamp, SstEncounters.InQueue, null, null), 1, ct);
        Assert.Equal(2, queue.Counts[SstEncounters.InQueue]);
        Assert.Equal(2, queue.Rows.Count);
        await Assert.ThrowsAsync<InvalidData>(() => panel.ChangeBatchAsync(new([new(first, 2), new(second, 2)], SstEncounters.Final), ct));
        Assert.Equal(2, await panel.ChangeBatchAsync(new([new(first, 2), new(second, 2)], SstEncounters.Active), ct));
        var malformedCharge = new SstEncounterCharge(Guid.NewGuid(), 3, 120.50m, today.AddDays(5), "Pix");
        await Assert.ThrowsAsync<InvalidData>(() => panel.BillAsync(first, malformedCharge, ct));
        await panel.ChangeAsync(first, new(3, SstEncounters.Final, null), ct);
        var charge = malformedCharge with { Version = 4 };
        await Assert.ThrowsAsync<InvalidData>(() => panel.BillAsync(first, charge with { Amount = 10.355m }, ct));
        var bill = await panel.BillAsync(first, charge, ct);
        Assert.Equal(bill, await panel.BillAsync(first, charge, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => panel.BillAsync(first, charge with { Operation = Guid.NewGuid() }, ct));
        var receipts = new WorkshopReceivables(db, admin, audit, product);
        var registered = await receipts.GetAsync(bill, ct);
        Assert.Equal("Pix", registered.Header.ExpectedMethod);
        Assert.Equal(120.50m, Assert.Single(registered.Parts).Amount);
        Assert.DoesNotContain("Primeira pessoa", registered.Header.Description);
        await receipts.ReceiveAsync(bill, new(Guid.NewGuid(), registered.Header.Version, WorkshopPayables.Today, 50, "Pix", "Teste fictício", 1), ct);
        var billed = (await panel.ReadAsync(first, ct)).Billing;
        Assert.NotNull(billed);
        Assert.Equal(50, billed.Received);
        Assert.Contains((await panel.ListAsync(subset with { EntireHistory = true }, 1, ct)).Rows, item => item.Billing?.Id == bill);

        var source = await CheckMedicalSourceAsync(db, admin, product, new(db, admin), client, site, worker, stamp + "1", today, ct);
        var linked = await panel.SaveAsync(null, new(worker, source.Order, clinician, stamp + " vinculado", today, "Atendimento vinculado fictício"), null, ct);
        var prepared = (await panel.ReadAsync(linked, ct)).Esocial;
        Assert.NotNull(prepared);
        Assert.Equal(source.Evidence, prepared.Aso);
        Assert.Empty(prepared.Events);
        var ev = new SstEsocialEvent { CompanyId = admin.CompanyId, BranchId = admin.BranchId, EmployerId = client, SourceId = source.Evidence,
            OrderId = source.Order, CreatorId = admin.User.Id, OperationId = Guid.NewGuid(), Kind = SstEsocialSources.Medical, Environment = IntegrationCatalog.Testing };
        db.SstEsocialEvents.Add(ev);
        db.SstEsocialEventRevisions.Add(new() { CompanyId = ev.CompanyId, BranchId = ev.BranchId, EventId = ev.Id,
            ReviewerId = admin.User.Id, Status = SstEsocialEvents.Accepted, Updated = DateTimeOffset.UtcNow, SourceSnapshot = JsonSerializer.Serialize(source) });
        await db.SaveChangesAsync(ct);
        var currentResult = Assert.Single((await panel.ReadAsync(linked, ct)).Esocial!.Events);
        Assert.Equal(ev.Id, currentResult.Id);
        Assert.True(currentResult.CurrentAso);
        var priorAso = await db.IssuedStageDocuments.SingleAsync(item => item.OrderId == source.Order && item.Id != source.Evidence, ct);
        var priorEvent = new SstEsocialEvent { CompanyId = ev.CompanyId, BranchId = ev.BranchId, EmployerId = client, SourceId = priorAso.Id,
            OrderId = ev.OrderId, CreatorId = ev.CreatorId, OperationId = Guid.NewGuid(), Kind = ev.Kind, Environment = IntegrationCatalog.Production };
        db.SstEsocialEvents.Add(priorEvent);
        db.SstEsocialEventRevisions.Add(new() { CompanyId = ev.CompanyId, BranchId = ev.BranchId, EventId = priorEvent.Id,
            ReviewerId = admin.User.Id, Status = SstEsocialEvents.Accepted, Updated = DateTimeOffset.UtcNow, SourceSnapshot = JsonSerializer.Serialize(source) });
        await db.SaveChangesAsync(ct);
        Assert.False(Assert.Single((await panel.ReadAsync(linked, ct)).Esocial!.Events, item => item.Environment == IntegrationCatalog.Production).CurrentAso);

        var grant = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.BranchId == admin.BranchId, ct);
        grant.Permissions = grant.Permissions.Where(permission => permission != Permission.Finance).ToArray();
        await db.SaveChangesAsync(ct);
        var noFinance = Service(await SignIn(db, "admin", admin.CompanyId, admin.BranchId));
        Assert.DoesNotContain("\"Billing\"", JsonSerializer.Serialize(await noFinance.ReadAsync(first, ct)));
        await Assert.ThrowsAsync<AccessDenied>(() => noFinance.BillAsync(first, charge, ct));
        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var outside = Service(await TestWithClinicalGrant(db, await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId)));
        await Assert.ThrowsAsync<InvalidData>(() => outside.ListAsync(subset with { Site = null }, 1, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ChangeBatchAsync(new([new(second, 3)], SstEncounters.InQueue), ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync(first, ct));

        SstEncounters Service(Access scope)
        {
            var log = new AccessService(db, scope);
            return new(db, scope, log, new(db, scope, log, product, key), new(db, scope, log, product), storage, verifier, key);
        }
    }
}
