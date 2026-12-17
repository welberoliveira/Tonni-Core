using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RoleDirectoryFiltersByEstablishmentAndReconcilesTheActiveWorkerCount()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var admin = await SignIn(db, "admin");
        var trace = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, trace, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, admin, trace).AddClientAsync(new("Empregador " + stamp, null, "Rua de teste", "", ""), ct);
        var site = await Site("Oficina " + stamp);
        var otherSite = await Site("Escritório " + stamp);
        var selected = await Role(site, "Técnico de manutenção", "3141-10");
        var otherRole = await Role(site, "Técnico de montagem", "3141.10");
        for (var number = 1; number <= 4; number++) await Role(site, $"Função auxiliar {number}", $"3141-0{number}");
        var archivedRole = await Role(site, "Técnico antigo", "314110");
        await structure.SetActiveAsync(SstStructure.Roles, archivedRole, 1, false, ct);
        var outsideRole = await Role(otherSite, "Técnico de manutenção", "314110");

        var first = await Worker(site, selected, "Pessoa de teste A", "01");
        var second = await Worker(site, selected, "Pessoa de teste B", "02");
        var archivedWorker = await Worker(site, selected, "Pessoa de teste arquivada", "03");
        await structure.SetActiveAsync(SstStructure.Workers, archivedWorker, 1, false, ct);
        await Worker(site, otherRole, "Pessoa de outra função", "04");
        await Worker(otherSite, outsideRole, "Pessoa de outro local", "05");

        var filter = new SstRoleDirectoryFilter(null, site, "Oficina", null, null, "ativos", "nome", 1, 5);
        var page = await structure.RoleDirectoryAsync(filter, ct);
        Assert.Equal((1, 5, 6, 2), (page.First, page.Last, page.Total, page.Pages));
        Assert.Single((await structure.RoleDirectoryAsync(filter with { Page = int.MaxValue }, ct)).Items);
        var results = await structure.RoleDirectoryAsync(filter with { Cbo = "3141/10", Name = "manutenção" }, ct);
        var role = Assert.Single(results.Items);
        Assert.Equal((selected, 2), (role.Id, role.ActiveWorkerCount));
        Assert.Equal("Oficina " + stamp, role.EstablishmentName);
        Assert.DoesNotContain(results.Items, row => row.Id == outsideRole);
        Assert.Equal(2, (await structure.GetAsync(SstStructure.Roles, selected, ct)).ActiveWorkerCount);
        Assert.Equal(7, (await structure.RoleDirectoryAsync(filter with { State = "todos" }, ct)).Total);
        Assert.Equal(archivedRole, Assert.Single((await structure.RoleDirectoryAsync(filter with { State = "arquivados" }, ct)).Items).Id);
        await Assert.ThrowsAsync<InvalidData>(() => structure.RoleDirectoryAsync(filter with { Cbo = "%" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => structure.RoleDirectoryAsync(filter with { Size = 3 }, ct));

        var activeWorkers = await structure.ListAsync(SstStructure.Workers, null, site, false, 1, ct, workerRole: selected);
        Assert.Equal(new[] { first, second }.Order(), activeWorkers.Select(item => item.Id).Order());
        Assert.Equal(archivedWorker, Assert.Single(await structure.ListAsync(SstStructure.Workers, null, site, true, 1, ct, workerRole: selected)).Id);
        await Assert.ThrowsAsync<InvalidData>(() => structure.SetActiveAsync(SstStructure.Roles, selected, 1, false, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => structure.WorkerRoleOptionAsync(selected, otherSite, ct));
        var worker = await structure.GetAsync(SstStructure.Workers, first, ct);
        await structure.SaveAsync(SstStructure.Workers, first, worker.Form with { Role = otherRole }, ct);
        Assert.Equal(1, Assert.Single((await structure.RoleDirectoryAsync(filter with { Name = "manutenção" }, ct)).Items).ActiveWorkerCount);
        Assert.Equal(second, Assert.Single(await structure.ListAsync(SstStructure.Workers, null, site, false, 1, ct, workerRole: selected)).Id);

        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Administrator);
        var outside = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var scoped = new SstStructure(db, outside, new(db, outside), product);
        Assert.Empty((await scoped.RoleDirectoryAsync(filter, ct)).Items);
        Assert.Empty(await scoped.ListAsync(SstStructure.Workers, null, site, false, 1, ct, workerRole: selected));
        await Assert.ThrowsAsync<MissingRecord>(() => scoped.WorkerRoleOptionAsync(selected, null, ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> Site(string name) => structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = name, Responsible = "Equipe" }, ct);
        Task<Guid> Role(Guid parent, string name, string cbo) => structure.SaveAsync(SstStructure.Roles, null,
            new() { Parent = parent, Name = name, Sector = "Manutenção", Cbo = cbo }, ct);
        Task<Guid> Worker(Guid parent, Guid role, string name, string suffix) => structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = parent, Role = role, Name = name, Code = stamp + suffix, Employment = "Próprio" }, ct);
    }
}
