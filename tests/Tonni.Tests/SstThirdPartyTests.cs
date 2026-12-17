using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkerThirdPartyIsScopedAndDeliveriesKeepTheRecordedProvider()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var actor = await SignIn(db, "admin");
        var audit = new AccessService(db, actor);
        var service = new SstStructure(db, actor, audit, Products.Find("sst")!);
        var clients = new CompanyService(db, actor, audit);
        var ppe = new SstPpe(db, service, actor, audit);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await Employer("Principal ");
        var otherEmployer = await Employer("Alternativo ");
        var firstParty = await Contractor(employer, "Equipe anterior ", "12.ABC.345/0001-67");
        var newParty = await Contractor(employer, "Equipe sucessora ", "12.ABC.346/0001-68");
        var wrongParty = await Contractor(otherEmployer, "Equipe de outro empregador ", "12.ABC.345/0001-67");
        var site = await service.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Obra " + stamp, Responsible = "Equipe fictícia" }, ct);
        var role = await service.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Operador", Sector = "Oficina" }, ct);
        var input = new SstStructureInput
        {
            Parent = site, Role = role, Name = "Pessoa fictícia " + stamp, Code = "TR" + stamp,
            Employment = SstStructure.ThirdPartyEmployment, ThirdPartyId = firstParty
        };
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(SstStructure.Workers, null, input with { ThirdPartyId = wrongParty }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(SstStructure.Workers, null, input with { Employment = SstStructure.DirectEmployment }, ct));
        var worker = await service.SaveAsync(SstStructure.Workers, null, input, ct);
        var profile = await service.GetAsync(SstStructure.Workers, worker, ct);
        var workerFilter = new SstWorkerDirectoryFilter(null, site, null, null, null, null, null, null, "ativos", null, 1, 25, ThirdParty: firstParty);
        Assert.Equal(worker, Assert.Single((await service.WorkerDirectoryAsync(workerFilter, ct)).Items).Worker.Id);
        Assert.Empty((await service.WorkerDirectoryAsync(workerFilter with { ThirdParty = wrongParty }, ct)).Items);
        await Assert.ThrowsAsync<InvalidData>(() => service.SetActiveAsync(SstStructure.ThirdParties, firstParty, 1, false, ct));
        await service.SaveAsync(SstStructure.Workers, worker, profile.Form with { ThirdPartyId = null, Name = profile.Title + " atualizada" }, ct);
        Assert.Equal(firstParty, (await service.GetAsync(SstStructure.Workers, worker, ct)).Form.ThirdPartyId);

        var stock = await ppe.SaveLotAsync(null, new("Luva fictícia", "100", stamp, SstPpe.Today.AddMonths(1)), ct);
        await ppe.MoveStockAsync(stock, new(10, "Entrada fictícia", 1, Guid.NewGuid()), ct);
        var delivery = new SstPpeDeliveryInput(worker, stock, 1, SstPpe.Today, null, true, "Pessoa fictícia");
        var delivered = await ppe.SaveDeliveryAsync(null, delivery, ct);
        var draft = await ppe.SaveDeliveryAsync(null, delivery with { Confirm = false }, ct);
        Assert.Equal(profile.ThirdPartyName, (await ppe.DeliveryAsync(delivered, ct)).ThirdPartyName);
        var partyDetail = await service.GetAsync(SstStructure.ThirdParties, firstParty, ct);
        await service.SaveAsync(SstStructure.ThirdParties, firstParty, partyDetail.Form with { Name = "Prestadora com novo nome " + stamp }, ct);
        profile = await service.GetAsync(SstStructure.Workers, worker, ct);
        await service.SaveAsync(SstStructure.Workers, worker, profile.Form with { ThirdPartyId = newParty }, ct);
        await service.SetActiveAsync(SstStructure.ThirdParties, firstParty, 2, false, ct);
        await ppe.SaveDeliveryAsync(draft, delivery with { Version = 1 }, ct);
        var before = Assert.Single(await ppe.ListAsync(new(Worker: worker, ThirdParty: firstParty), 1, ct));
        var after = Assert.Single(await ppe.ListAsync(new(Worker: worker, ThirdParty: newParty), 1, ct));
        Assert.Equal((delivered, "Equipe anterior " + stamp), (before.Id, before.ThirdPartyName));
        Assert.Equal((draft, "Equipe sucessora " + stamp), (after.Id, after.ThirdPartyName));
        var report = await ppe.SummaryAsync(new(Worker: worker, ThirdParty: firstParty), ct);
        Assert.Equal((0, 1), (report.Pending, report.InUse));
        Assert.Empty((await service.WorkerDirectoryAsync(workerFilter, ct)).Items);
        var pdf = await ppe.ReceiptAsync(delivered, ct);
        Assert.NotEmpty(pdf.Content);

        var sibling = actor.Units.First(unit => unit.CompanyId == actor.CompanyId && unit.BranchId != actor.BranchId && unit.Administrator);
        var outsider = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var foreignAudit = new AccessService(db, outsider);
        var foreign = new SstStructure(db, outsider, foreignAudit, Products.Find("sst")!);
        Assert.Empty(await new SstPpe(db, foreign, outsider, foreignAudit).ListAsync(new(ThirdParty: firstParty), 1, ct));
        Assert.Empty((await foreign.WorkerDirectoryAsync(workerFilter, ct)).Items);
        Assert.DoesNotContain(await foreign.ThirdPartyOptionsAsync(null, true, ct), option => option.Id == firstParty);
        await transaction.RollbackAsync(ct);

        Task<Guid> Employer(string name) => clients.AddClientAsync(new(name + stamp, null, "Rua fictícia", "", ""), ct);
        Task<Guid> Contractor(Guid parent, string name, string taxId) => service.SaveAsync(SstStructure.ThirdParties, null,
            new() { Parent = parent, Name = name + stamp, TaxId = taxId }, ct);
    }

    [Fact]
    public async Task ThirdPartyDirectoryScopesRegistrationAndPreservesArchivedEmployers()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var actor = await SignIn(db, "admin");
        var service = new SstStructure(db, actor, new(db, actor), Products.Find("sst")!);
        var clients = new CompanyService(db, actor, new(db, actor));
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await Employer("Oficina");
        var anotherEmployer = await Employer("Escritório");
        var input = new SstStructureInput { Parent = employer, Name = "Terceiro " + stamp, TaxId = "111.444.777-35" };
        var individual = await service.SaveAsync(SstStructure.ThirdParties, null, input, ct);
        var company = await service.SaveAsync(SstStructure.ThirdParties, null,
            input with { Name = "Prestadora " + stamp, TaxId = "12.ABC.345/0001-67" }, ct);
        var sameDocumentOtherEmployer = await service.SaveAsync(SstStructure.ThirdParties, null,
            input with { Parent = anotherEmployer }, ct);

        var detail = await service.GetAsync(SstStructure.ThirdParties, individual, ct);
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", detail.Code!);
        Assert.Equal(detail.SequenceNumber, RecordCode.Parse(detail.Code!, "TR"));
        Assert.Equal("11144477735", detail.Form.TaxId);
        Assert.Equal("12ABC345000167", (await service.GetAsync(SstStructure.ThirdParties, company, ct)).Form.TaxId);
        var match = Assert.Single(await service.ListAsync(SstStructure.ThirdParties, stamp, employer, false, 1, ct, taxIdEnding: "7735"));
        Assert.Equal(individual, match.Id);
        Assert.Equal("•••••••7735", match.Form.TaxId);
        Assert.Equal(company, Assert.Single(await service.ListAsync(SstStructure.ThirdParties, "Prestadora", employer, false, 1, ct,
            taxIdEnding: "0167")).Id);
        Assert.Equal(sameDocumentOtherEmployer,
            Assert.Single(await service.ListAsync(SstStructure.ThirdParties, stamp, anotherEmployer, false, 1, ct)).Id);
        Assert.Equal(individual, Assert.Single(await service.ListAsync(SstStructure.ThirdParties, detail.Code, null, false, 1, ct)).Id);
        await Assert.ThrowsAsync<InvalidData>(() => service.ListAsync(SstStructure.ThirdParties, null, employer, false, 1, ct, taxIdEnding: input.TaxId));

        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(SstStructure.ThirdParties, null, input, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(SstStructure.ThirdParties, null, input with { TaxId = "123.456.789-11" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(SstStructure.ThirdParties, individual,
            input with { Parent = anotherEmployer, Version = detail.Form.Version }, ct));
        await service.SaveAsync(SstStructure.ThirdParties, individual, input with { Name = "Atualizado " + stamp, Version = detail.Form.Version }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync(SstStructure.ThirdParties, individual, detail.Form, ct));
        await Assert.ThrowsAsync<InvalidData>(() => clients.SetClientActiveAsync(employer, false, 1, ct));
        await service.SetActiveAsync(SstStructure.ThirdParties, individual, 2, false, ct);
        await service.SetActiveAsync(SstStructure.ThirdParties, company, 1, false, ct);
        Assert.Empty(await service.ListAsync(SstStructure.ThirdParties, stamp, employer, false, 1, ct));
        await clients.SetClientActiveAsync(employer, false, 1, ct);
        Assert.Contains(await service.ThirdPartyEmployersAsync(true, ct), choice => choice.Id == employer);
        Assert.DoesNotContain(await service.OptionsAsync(SstStructure.ThirdParties, ct), choice => choice.Id == employer);
        await Assert.ThrowsAsync<InvalidData>(() => service.SetActiveAsync(SstStructure.ThirdParties, individual, 3, true, ct));
        await clients.SetClientActiveAsync(employer, true, 2, ct);
        await service.SetActiveAsync(SstStructure.ThirdParties, individual, 3, true, ct);

        var sibling = actor.Units.First(unit => unit.CompanyId == actor.CompanyId && unit.BranchId != actor.BranchId && unit.Administrator);
        var outsider = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var otherBranch = new SstStructure(db, outsider, new(db, outsider), Products.Find("sst")!);
        await Assert.ThrowsAsync<MissingRecord>(() => otherBranch.GetAsync(SstStructure.ThirdParties, individual, ct));
        Assert.Empty(await otherBranch.ListAsync(SstStructure.ThirdParties, stamp, employer, false, 1, ct));
        await Assert.ThrowsAsync<InvalidData>(() => otherBranch.SaveAsync(SstStructure.ThirdParties, null, input, ct));
        var differentProduct = new SstStructure(db, actor, new(db, actor), Products.Find("climatizacao")!);
        Assert.Throws<MissingRecord>(() => differentProduct.Require(SstStructure.ThirdParties));
        Assert.False(await db.Audit.AnyAsync(row => row.BranchId == actor.BranchId && row.Detail != null
            && row.Detail.Contains("11144477735"), ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> Employer(string name) => clients.AddClientAsync(new(name + " " + stamp, null, "Rua fictícia", "", ""), ct);
    }
}
