using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstGroupBatchChangesAreScopedReviewedAndAtomic()
    {
        await using var db = Open("sst");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var product = Products.Find("sst")!;
        var structure = new SstStructure(db, admin, audit, product);
        var prevention = new SstPrevention(db, admin, audit, product, new ArchiveTestStore(), new(null, 0, false));
        var protection = new EphemeralDataProtectionProvider();
        var batches = new SstGroupBatches(db, structure, prevention, admin, audit, protection);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Empresa fictícia " + stamp, null, "Endereço de teste", "", ""), ct);
        var site = await Site("Estabelecimento de origem");
        var destination = await Site("Estabelecimento de destino");
        var otherSite = await Site("Estabelecimento fora do projeto");
        var external = await structure.SaveAsync(SstStructure.ExternalEnvironments, null, new()
            { Parent = site, Name = "Obra fictícia", ExternalKind = "Obra", Address = "Área rural" }, ct);
        var baseRole = await Role("Operador");
        var helper = await Role("Auxiliar");
        var specialist = await Role("Especialista");
        var worker = await structure.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = baseRole, Code = stamp + "A", Name = "Trabalhador fictício", Employment = "Próprio" }, ct);
        var first = await Group("Grupo Alfa", [baseRole, helper], [worker]);
        var second = await Group("Grupo Beta", [baseRole], []);
        await structure.SaveAsync(SstStructure.Groups, null, new()
            { Parent = otherSite, Name = "Grupo Gama", Environment = "Sala técnica", Roles = [await Role("Operador", otherSite)] }, ct);
        var projectName = "Projeto " + stamp;
        db.SstProjects.Add(new SstProject { CompanyId = admin.CompanyId, BranchId = admin.BranchId, ClientUnitId = client,
            EstablishmentId = site, Name = projectName, OperationId = Guid.NewGuid(), Number = 61329, Status = "Vigente" });
        await db.SaveChangesAsync(ct);
        var directory = await structure.GroupDirectoryAsync(new(null, null, "Alfa", "Sala auxiliar", "Auxiliar", projectName,
            false, "estabelecimento", 1, 5), ct);
        var listing = Assert.Single(directory.Items);
        Assert.Equal(first, listing.Id);
        Assert.Equal(1, listing.Workers);
        Assert.Equal(2, listing.Roles);
        Assert.Equal(projectName, Assert.Single(listing.Projects!));
        var byEnvironment = await structure.GroupDirectoryAsync(new(null, site, null, "Obra fictícia", null, null, false, null, 1, 5), ct);
        Assert.Equal(2, byEnvironment.Total);

        var groupIds = new[] { first, second };
        var add = new SstGroupBatchInput(SstGroupBatches.AddRoles, groupIds, [helper]);
        Assert.DoesNotContain((await batches.OptionsAsync(add, null, ct)).Items, item => item.Id == baseRole);
        Assert.Contains((await batches.OptionsAsync(add, null, ct)).Items, item => item.Id == helper);
        var stale = await batches.PreviewAsync(add, ct);
        var helperRow = await structure.GetAsync(SstStructure.Roles, helper, ct);
        await structure.SaveAsync(SstStructure.Roles, helper, helperRow.Form with { Notes = "Revisão de demonstração" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => batches.ConfirmAsync(stale.Token, ct));
        Assert.Equal(1, await Apply(add));
        Assert.Equal(2, await Apply(new(SstGroupBatches.AddRoles, groupIds, [specialist])));
        var removeRole = new SstGroupBatchInput(SstGroupBatches.RemoveRoles, groupIds, [baseRole]);
        var dependency = await Assert.ThrowsAsync<InvalidData>(() => batches.PreviewAsync(removeRole, ct));
        Assert.Contains("trabalhadores vinculados", dependency.Message);
        Assert.Equal(2, await Apply(removeRole with { Items = [helper] }));

        var source = await Risk(first, "Ruído", "Barreira fictícia");
        var exclusive = await Risk(first, "Iluminação", "Medida alternativa");
        var addRisk = new SstGroupBatchInput(SstGroupBatches.AddRisks, groupIds, [source]);
        Assert.Contains((await batches.OptionsAsync(addRisk, "Ruído", ct)).Items, item => item.Id == source);
        Assert.Equal(1, await Apply(addRisk));
        var copiedRisk = await db.SstRisks.AsNoTracking().SingleAsync(row => row.GroupId == second && row.Active, ct);
        Assert.Equal("Barreira fictícia", copiedRisk.Control);
        Assert.Equal((byte)2, copiedRisk.Probability);
        Assert.Equal("Mensal", copiedRisk.Monitoring);
        Assert.Equal((byte)2, copiedRisk.RiskPriority);
        var removeRisk = new SstGroupBatchInput(SstGroupBatches.RemoveRisks, groupIds, [source]);
        var common = Assert.Single((await batches.OptionsAsync(removeRisk, null, ct)).Items);
        Assert.Contains("Ruído", common.Label);
        Assert.DoesNotContain("Iluminação", common.Label);
        await Assert.ThrowsAsync<InvalidData>(() => batches.PreviewAsync(removeRisk with { Items = [exclusive] }, ct));
        var pgr = await prevention.SaveAsync(SstPrevention.Programs, null, new() { Source = second, Responsible = "Equipe de teste" }, ct);
        var blocked = await Assert.ThrowsAsync<InvalidData>(() => batches.PreviewAsync(removeRisk with { Items = [common.Id] }, ct));
        Assert.Contains("PGR ativo", blocked.Message);
        await prevention.SetActiveAsync(SstPrevention.Programs, pgr, 1, false, ct);
        Assert.Equal(2, await Apply(removeRisk with { Items = [common.Id] }));
        Assert.Equal(2, await db.SstRisks.CountAsync(row => (row.Id == source || row.Id == copiedRisk.Id) && !row.Active, ct));

        var copy = new SstGroupBatchInput(SstGroupBatches.Copy, groupIds, [destination]);
        Assert.Equal(2, await Apply(copy));
        var copies = await db.SstGroups.AsNoTracking().Where(group => group.EstablishmentId == destination).ToArrayAsync(ct);
        Assert.Equal(2, copies.Length);
        var child = Assert.Single(copies, row => row.Name == "Grupo Alfa");
        Assert.Equal("Sala auxiliar", child.AdditionalEnvironments);
        Assert.NotNull(child.ExternalEnvironmentId);
        Assert.All(copies, item => Assert.Equal(child.ExternalEnvironmentId, item.ExternalEnvironmentId));
        Assert.Equal(2, await db.SstRoles.CountAsync(row => row.EstablishmentId == destination, ct));
        Assert.False(await db.SstGroupWorkers.AnyAsync(row => row.GroupId == child.Id, ct));
        var copiedInventory = await db.SstRisks.SingleAsync(row => row.GroupId == child.Id, ct);
        Assert.Equal("Iluminação", copiedInventory.Hazard);
        Assert.Equal("Mensal", copiedInventory.Monitoring);
        Assert.Equal((byte)2, copiedInventory.RiskPriority);
        await Assert.ThrowsAsync<InvalidData>(() => batches.PreviewAsync(copy, ct));
        var outsideUnit = admin.Units.First(unit => unit.CompanyId != admin.CompanyId || unit.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", outsideUnit.CompanyId, outsideUnit.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var outsideBatches = new SstGroupBatches(db, new(db, outside, outsideAudit, product),
            new(db, outside, outsideAudit, product, new ArchiveTestStore(), new(null, 0, false)), outside, outsideAudit, protection);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideBatches.OptionsAsync(copy, null, ct));
        await tx.RollbackAsync(ct);

        Task<Guid> Site(string name) => structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = client, Name = name, Responsible = "Responsável fictício" }, ct);
        Task<Guid> Role(string name, Guid? parent = null) => structure.SaveAsync(SstStructure.Roles, null,
            new() { Parent = parent ?? site, Name = name, Sector = "Operação" }, ct);
        Task<Guid> Group(string name, Guid[] roles, Guid[] workers) => structure.SaveAsync(SstStructure.Groups, null, new()
            { Parent = site, Name = name, Environment = "Sala técnica", AdditionalEnvironments = "Sala auxiliar", Roles = roles,
                Workers = workers, ExternalEnvironmentId = external }, ct);
        Task<Guid> Risk(Guid group, string name, string control) => prevention.SaveAsync(SstPrevention.Risks, null, new()
            { Source = group, Name = name, Category = "Físico", Control = control, Probability = 2, Severity = 3, Monitoring = "Mensal", RiskPriority = 2 }, ct);
        async Task<int> Apply(SstGroupBatchInput input)
        {
            var preview = await batches.PreviewAsync(input, ct);
            var result = await batches.ConfirmAsync(preview.Token, ct);
            Assert.Equal(result, await batches.ConfirmAsync(preview.Token, ct));
            return result;
        }
    }
}
