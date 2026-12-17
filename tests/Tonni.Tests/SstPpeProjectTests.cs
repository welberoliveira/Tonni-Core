using System.Data;
using System.Text;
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
    public async Task SstPpeProjectSheetPreservesProjectsAndFollowsOnlyRecordedWorkerTransfers()
    {
        var product = Products.Find("sst")!;
        await using var db = Open("sst");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var today = SstPpe.Today;
        var tag = Guid.NewGuid().ToString("N")[..8];
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var protection = new EphemeralDataProtectionProvider();
        var structure = new SstStructure(db, admin, audit, product, protection);
        var store = new ArchiveTestStore();
        var relationships = new SstRelationships(db, structure, admin, audit, store, new FileVerification(null, 0, false));
        var ppe = new SstPpe(db, structure, admin, audit);
        var archive = new SstArchive(db, admin, audit, structure, store, new(null, 0, false));
        var signatures = new SstPpeSignatures(db, admin, audit, new(db, admin, audit, protection, product), protection, product);
        var sheets = new SstPpeSheets(ppe, archive, signatures);

        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador fictício " + tag, null, "Rua fictícia", "", ""), ct);
        var source = await Site("Estabelecimento de origem");
        var destination = await Site("Estabelecimento de destino");
        var sourceRole = await Role(source);
        var destRole = await Role(destination);
        var before = await Worker(source, sourceRole, "A");
        var coworker = await Worker(destination, destRole, "B");
        var originProject = await Project(source, "Projeto de origem");
        var destinationProject = await Project(destination, "Projeto de destino");
        var parallelProject = await Project(destination, "Outro projeto no mesmo estabelecimento");
        var employerProject = await Project(null, "Projeto do empregador");
        var stock = await ppe.SaveLotAsync(null, new("Luva fictícia " + tag, "12345", tag, null), ct);
        await ppe.MoveStockAsync(stock, new(10, "Entrada fictícia", 1, Guid.NewGuid()), ct);
        var delivery = new SstPpeDeliveryInput(before, stock, 1, today, null, true, "Pessoa fictícia", Operation: Guid.NewGuid(), Project: originProject);
        await Assert.ThrowsAsync<InvalidData>(() => ppe.SaveDeliveryAsync(null, delivery with { Project = destinationProject }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => ppe.SaveDeliveryAsync(null, delivery with { Day = today.AddYears(-3) }, ct));
        var origin = await ppe.SaveDeliveryAsync(null, delivery, ct);
        Assert.Equal(origin, await ppe.SaveDeliveryAsync(null, delivery, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => ppe.SaveDeliveryAsync(null, delivery with { Project = employerProject }, ct));
        var initialProject = await relationships.ProjectAsync(originProject, ct);
        await relationships.SaveProjectAsync(originProject, initialProject.Record.ToInput() with { Name = "Origem revisada" }, null, ct);
        Assert.Contains("Projeto de origem", (await ppe.DeliveryAsync(origin, ct)).ProjectLabel);

        var transfer = new SstWorkerTransfers(db, structure, admin, audit, protection);
        var plan = await transfer.PreviewAsync(new(source, destination, "Transferência fictícia",
            [new(before, 1, destRole, tag + "C", SstStructure.DirectEmployment, null)]), ct);
        var after = Assert.Single((await transfer.ConfirmAsync(plan.Token, ct)).Workers!).DestinationWorker;
        var kit = await ppe.SaveKitAsync(null, new("Kit fictício " + tag, [new(stock, 1)]), ct);
        var kitInput = new SstPpeKitIssueInput(Guid.NewGuid(), 1, after, today, "Pessoa fictícia", destinationProject);
        var kitIssue = await ppe.IssueKitAsync(kit, kitInput, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => ppe.IssueKitAsync(kit, kitInput with { Project = parallelProject }, ct));
        var atDestination = Assert.Single((await ppe.KitIssueAsync(kitIssue, ct)).Deliveries);
        Assert.Equal(destinationProject, atDestination.ProjectId);

        var samePerson = await ppe.SaveDeliveryAsync(null, delivery with { Worker = after, Project = parallelProject, Operation = Guid.NewGuid() }, ct);
        var differentPerson = await ppe.SaveDeliveryAsync(null, delivery with { Worker = coworker, Project = parallelProject, Operation = Guid.NewGuid() }, ct);
        var noProject = await ppe.SaveDeliveryAsync(null, delivery with { Worker = after, Project = null, Operation = Guid.NewGuid() }, ct);
        var scope = new SstPpeSheet(destination, [after], false, default, today, today, Project: destinationProject);
        Assert.Equal(after, Assert.Single(await sheets.WorkersAsync(default, false, ct, destinationProject, destination)).Id);
        Assert.Equal(atDestination.Id, Assert.Single((await sheets.PreviewAsync(scope, false, ct)).Deliveries).Id);
        Assert.Empty((await sheets.PreviewAsync(scope with { Material = SstPpe.OtherMaterials }, false, ct)).Deliveries);
        var extended = scope with { OtherProjects = true };
        var expected = new[] { origin, atDestination.Id, samePerson, noProject }.Order();
        Assert.Equal(expected, (await sheets.PreviewAsync(extended, false, ct)).Deliveries.Select(row => row.Id).Order());
        var all = (await sheets.PreviewAsync(extended with { All = true, Workers = [] }, false, ct)).Deliveries;
        Assert.Equal(expected, all.Select(row => row.Id).Order());
        Assert.DoesNotContain(all, row => row.Id == differentPerson);
        var pdf = Encoding.Latin1.GetString((await sheets.PdfAsync(extended, false, ct)).Content);
        Assert.Contains("Projeto de origem", pdf);
        Assert.Contains("Projeto de destino", pdf);
        Assert.DoesNotContain("Origem revisada", pdf);
        await Assert.ThrowsAsync<InvalidData>(() => sheets.PreviewAsync(extended with { Workers = [coworker] }, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => sheets.PreviewAsync(extended with { Establishment = source }, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => sheets.PreviewAsync(extended with { Project = null, Establishment = null }, false, ct));
        var legacy = scope with { Project = null, Establishment = source, Workers = [before] };
        Assert.Empty((await sheets.PreviewAsync(legacy, false, ct)).Deliveries);
        Assert.Equal(origin, Assert.Single((await sheets.PreviewAsync(legacy with { Inactivity = new(false, true) }, false, ct)).Deliveries).Id);

        var elsewhere = await db.Branches.AsNoTracking().Where(row => row.CompanyId == admin.CompanyId && row.Id != admin.BranchId)
            .Select(row => row.Id).FirstAsync(ct);
        var other = await SignIn(db, "admin", admin.CompanyId, elsewhere);
        var otherAudit = new AccessService(db, other);
        var outside = new SstPpe(db, new(db, other, otherAudit, product), other, otherAudit);
        await Assert.ThrowsAsync<InvalidData>(() => outside.SheetRowsAsync(extended, false, ct));

        await tx.RollbackAsync(ct);

        Task<Guid> Site(string name) => structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = name, Responsible = "Responsável fictício" }, ct);
        Task<Guid> Role(Guid site) => structure.SaveAsync(SstStructure.Roles, null,
            new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        Task<Guid> Worker(Guid site, Guid role, string suffix) => structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = site, Role = role, Name = "Pessoa fictícia", Code = tag + suffix, Employment = SstStructure.DirectEmployment }, ct);
        async Task<Guid> Project(Guid? site, string name)
        {
            var project = await relationships.SaveProjectAsync(null, new(employer, site, null, name, null,
                "Responsável fictício", today.AddYears(-1), null, null), null, ct);
            await relationships.ChangeProjectAsync(project, new(1, SstRelationships.Current, null), ct);
            return project;
        }
    }
}
