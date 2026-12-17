using System.Data;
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
    public async Task WorkerTransferClosesOriginAndPreservesOccupationalHistory()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var product = Products.Find("sst")!;
        var protection = new EphemeralDataProtectionProvider();
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product, protection);
        var transfers = new SstWorkerTransfers(db, structure, admin, audit, protection);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var ppe = new SstPpe(db, structure, admin, audit);
        var relationships = new SstRelationships(db, structure, admin, audit, new ArchiveTestStore(), new FileVerification(null, 0, false));
        var exams = new SstExams(db, admin, audit, structure, relationships, work);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        const string cpf = "111.444.777-35";
        var admitted = SstPpe.Today.AddYears(-2);
        var employer = await company.AddClientAsync(new("Empregador transferência " + stamp, null, "Endereço de teste", "", ""), ct);
        var otherEmployer = await company.AddClientAsync(new("Outro empregador " + stamp, null, "Endereço de teste", "", ""), ct);
        var source = await Site(employer, "Origem");
        var destination = await Site(employer, "Destino");
        var otherSite = await Site(otherEmployer, "Destino de outro empregador");
        var sourceRole = await Role(source, "Função de origem");
        var targetRole = await Role(destination, "Função de destino");
        var otherRole = await Role(otherSite, "Função de outro empregador");
        var first = await Worker("Pessoa fictícia A", "A", cpf);
        var contractor = await structure.SaveAsync(SstStructure.ThirdParties, null,
            new() { Parent = employer, Name = "Prestadora de origem", TaxId = "12.ABC.345/0001-67" }, ct);
        var destinationContractor = await structure.SaveAsync(SstStructure.ThirdParties, null,
            new() { Parent = otherEmployer, Name = "Prestadora de destino", TaxId = "12.ABC.346/0001-68" }, ct);
        var second = await Worker("Pessoa fictícia B", "B", thirdParty: contractor);
        var group = await structure.SaveAsync(SstStructure.Groups, null,
            new() { Parent = source, Name = "GHE de origem", Environment = "Oficina", Roles = [sourceRole], Workers = [first, second] }, ct);
        var input = new SstTransferInput(source, destination, "Mudança de local", [
            new(first, 1, targetRole, stamp + "C", "Próprio", null),
            new(second, 1, targetRole, stamp + "D", "Terceiro", null)
        ]);
        Assert.Equal(2, (await transfers.CandidatesAsync(source, "Pessoa fictícia", 1, ct)).Total);
        await Assert.ThrowsAsync<InvalidData>(() => transfers.PreviewAsync(input with { Destination = source }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => transfers.PreviewAsync(input with { Destination = otherSite, Lines = [input.Lines![0] with { Role = otherRole }] }, ct));
        var crossEmployer = await transfers.PreviewAsync(input with { Destination = otherSite,
            Lines = [input.Lines![0] with { Role = otherRole, Admission = SstPpe.Today }] }, ct);
        Assert.Equal(SstPpe.Today, Assert.Single(crossEmployer.Workers).Admission);
        var outsourcedCrossing = input.Lines![1] with { Role = otherRole, Admission = SstPpe.Today };
        var crossInput = input with { Destination = otherSite, Lines = [outsourcedCrossing] };
        await Assert.ThrowsAsync<InvalidData>(() => transfers.PreviewAsync(crossInput, ct));
        await Assert.ThrowsAsync<InvalidData>(() => transfers.PreviewAsync(crossInput with { Lines = [outsourcedCrossing with { ThirdPartyId = contractor }] }, ct));
        Assert.Equal("Prestadora de destino", Assert.Single((await transfers.PreviewAsync(crossInput with
            { Lines = [outsourcedCrossing with { ThirdPartyId = destinationContractor }] }, ct)).Workers).ThirdPartyName);
        Assert.Null(Assert.Single((await transfers.PreviewAsync(crossInput with
            { Lines = [outsourcedCrossing with { ThirdPartyId = Guid.Empty }] }, ct)).Workers).ThirdPartyName);
        await Assert.ThrowsAsync<InvalidData>(() => transfers.PreviewAsync(input with { Lines = [input.Lines![0], input.Lines[1] with { Registration = stamp + "A" }] }, ct));
        Assert.Equal(2, (await transfers.CandidatesAsync(source, null, 1, ct)).Total);

        var orderId = await work.CreateAsync(new("Ordem fictícia da origem", employer, null, SstPpe.Today, SstWorkerId: first, SstGroupId: group), ct);
        var error = await Assert.ThrowsAsync<InvalidData>(() => transfers.PreviewAsync(input, ct));
        Assert.Contains("ordens", error.Message);
        var order = await db.Orders.SingleAsync(row => row.Id == orderId, ct);
        order.Closed = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        var doctor = await relationships.SavePersonAsync(null, new("Médica fictícia", "Medicina", "CRM " + stamp, "Ocupacional", SstPpe.Today.AddMonths(4), employer), ct);
        var examId = await exams.SaveAsync(null, new(first, null, doctor, SstExams.Periodic, SstPpe.Today, "Origem", "Exame fictício"), ct);
        error = await Assert.ThrowsAsync<InvalidData>(() => transfers.PreviewAsync(input, ct));
        Assert.Contains("agenda de exames", error.Message);
        var exam = await db.SstExams.SingleAsync(row => row.Id == examId, ct);
        exam.Status = SstExams.Performed;
        exam.PerformedOn = SstPpe.Today;
        await db.SaveChangesAsync(ct);

        var stock = await ppe.SaveLotAsync(null, new("Luva fictícia", "100", stamp, SstPpe.Today.AddMonths(1)), ct);
        await ppe.MoveStockAsync(stock, new(5, "Entrada fictícia", 1, Guid.NewGuid()), ct);
        var delivery = new SstPpeDeliveryInput(first, stock, 1, SstPpe.Today, null, false, null);
        var deliveryId = await ppe.SaveDeliveryAsync(null, delivery, ct);
        error = await Assert.ThrowsAsync<InvalidData>(() => transfers.PreviewAsync(input, ct));
        Assert.Contains("EPI", error.Message);
        await ppe.SaveDeliveryAsync(deliveryId, delivery with { Confirm = true, Version = 1, Receiver = "Pessoa fictícia A" }, ct);

        var preview = await transfers.PreviewAsync(input, ct);
        var changedRole = (await structure.GetAsync(SstStructure.Roles, targetRole, ct)).Form;
        await structure.SaveAsync(SstStructure.Roles, targetRole, changedRole with { Name = "Nova função de destino" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => transfers.ConfirmAsync(preview.Token, ct));
        Assert.True((await structure.GetAsync(SstStructure.Workers, first, ct)).Active);
        Assert.True((await structure.GetAsync(SstStructure.Workers, second, ct)).Active);

        preview = await transfers.PreviewAsync(input, ct);
        var result = await transfers.ConfirmAsync(preview.Token, ct);
        var rows = result.Workers!;
        Assert.Equal(2, result.Count);
        Assert.Matches(@"^[A-Z]{2}\d{3}$", result.Code);
        Assert.Equal(result.Id, (await transfers.ConfirmAsync(preview.Token, ct)).Id);
        Assert.Equal(rows.Select(row => row.DestinationWorker), (await transfers.ReadAsync(result.Id, ct)).Workers!.Select(row => row.DestinationWorker));
        var firstResult = Assert.Single(rows, row => row.SourceWorker == first);
        var secondResult = Assert.Single(rows, row => row.SourceWorker == second);
        Assert.Equal("Prestadora de origem", secondResult.ThirdPartyName);
        Assert.Equal(contractor, (await structure.GetAsync(SstStructure.Workers, second, ct)).Form.ThirdPartyId);
        Assert.Equal(contractor, (await structure.GetAsync(SstStructure.Workers, secondResult.DestinationWorker, ct)).Form.ThirdPartyId);
        var old = await structure.GetAsync(SstStructure.Workers, first, ct);
        var current = await structure.GetAsync(SstStructure.Workers, firstResult.DestinationWorker, ct);
        Assert.False(old.Active);
        Assert.Equal(stamp.ToUpperInvariant() + "A", old.Code);
        Assert.True(current.Active);
        Assert.Equal((destination, targetRole, admitted), (current.Form.Parent, current.Form.Role, current.Form.AdmittedOn));
        var tablet = (await ppe.FindTabletWorkersAsync(cpf, ct)).Workers;
        Assert.Equal(firstResult.DestinationWorker, Assert.Single(tablet, worker => worker.CanReceive).Id);
        Assert.Equal(first, Assert.Single(tablet, worker => !worker.CanReceive).Id);
        Assert.Equal(firstResult.DestinationWorker, Assert.Single(await transfers.RelationsAsync(first, ct)).OtherWorker);
        Assert.Equal(first, Assert.Single(await transfers.RelationsAsync(firstResult.DestinationWorker, ct)).OtherWorker);
        Assert.Equal((source, first), await db.SstExams.AsNoTracking().Where(row => row.Id == examId)
            .Select(row => new ValueTuple<Guid, Guid>(row.EstablishmentId, row.WorkerId)).SingleAsync(ct));
        Assert.Equal(first, (await db.SstOrderExposures.AsNoTracking().SingleAsync(row => row.OrderId == orderId, ct)).WorkerId);
        Assert.Equal(first, (await db.SstPpeDeliveries.AsNoTracking().SingleAsync(row => row.Id == deliveryId, ct)).WorkerId);
        Assert.True(await db.SstGroupWorkers.AnyAsync(row => row.WorkerId == first && row.GroupId == group, ct));
        Assert.False(await db.SstGroupWorkers.AnyAsync(row => row.WorkerId == firstResult.DestinationWorker, ct));
        await Assert.ThrowsAsync<InvalidData>(() => structure.SetActiveAsync(SstStructure.Workers, first, old.Form.Version, true, ct));

        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techService = For(technician);
        await Assert.ThrowsAsync<AccessDenied>(() => techService.PreviewAsync(input, ct));
        Assert.Equal(result.Id, (await techService.ReadAsync(result.Id, ct)).Id);
        var otherBranch = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Administrator);
        var other = await SignIn(db, "admin", otherBranch.CompanyId, otherBranch.BranchId);
        await Assert.ThrowsAsync<MissingRecord>(() => For(other).ReadAsync(result.Id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => For(other).ConfirmAsync(preview.Token, ct));
        await transaction.RollbackAsync(ct);

        SstWorkerTransfers For(Access actor) => new(db, new(db, actor, new(db, actor), product, protection), actor, new(db, actor), protection);
        Task<Guid> Site(Guid parent, string name) => structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = parent, Name = name, Responsible = "Equipe" }, ct);
        Task<Guid> Role(Guid parent, string name) => structure.SaveAsync(SstStructure.Roles, null, new() { Parent = parent, Name = name, Sector = "Operação" }, ct);
        Task<Guid> Worker(string name, string code, string? lookup = null, Guid? thirdParty = null) => structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = source, Role = sourceRole, Name = name, Code = stamp + code, AdmittedOn = admitted, LookupCpf = lookup,
                Employment = thirdParty.HasValue ? SstStructure.ThirdPartyEmployment : SstStructure.DirectEmployment, ThirdPartyId = thirdParty }, ct);
    }
}
