using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstOccupationalViewsFollowEmployerSiteExternalEnvironmentAndRealAllocations()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var product = Tonni.Modules.Products.Find("sst")!;
        var structure = new SstStructure(db, admin, audit, product);
        var prevention = new SstPrevention(db, admin, audit, product, new ArchiveTestStore(), new(null, 0, false));
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employerGroup = "Grupo fictício " + stamp;
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Empresa fictícia " + stamp, null,
            "Endereço de teste", "", "", employerGroup), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = client, Name = "Estabelecimento de teste", Responsible = "Responsável fictício" }, ct);
        var other = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = client, Name = "Outro estabelecimento", Responsible = "Responsável fictício" }, ct);
        var external = await structure.SaveAsync(SstStructure.ExternalEnvironments, null, new()
            { Parent = site, Name = "Ambiente de teste", ExternalKind = "Obra" }, ct);
        var otherExternal = await structure.SaveAsync(SstStructure.ExternalEnvironments, null, new()
            { Parent = other, Name = "Ambiente de outro estabelecimento", ExternalKind = "Contrato" }, ct);
        var externalRow = await structure.GetAsync(SstStructure.ExternalEnvironments, external, ct);
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", externalRow.Code!);

        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Operador", Sector = "Área de teste" }, ct);
        var allocated = await structure.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = role, Code = stamp + "1", Name = "Pessoa alocada", Employment = "Próprio" }, ct);
        var unallocated = await structure.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = role, Code = stamp + "2", Name = "Pessoa sem alocação", Employment = "Próprio" }, ct);
        var groupInput = new SstStructureInput { Parent = site, Name = "Grupo de teste", Environment = "Área externa", Roles = [role], Workers = [allocated] };
        await Assert.ThrowsAsync<InvalidData>(() => structure.SaveAsync(SstStructure.Groups, null, groupInput with { ExternalEnvironmentId = otherExternal }, ct));
        var ghe = await structure.SaveAsync(SstStructure.Groups, null, groupInput with { ExternalEnvironmentId = external }, ct);
        await structure.SaveAsync(SstStructure.Groups, null, groupInput with { Name = "Segundo GHE", Environment = "Área interna" }, ct);
        var risk = await prevention.SaveAsync(SstPrevention.Risks, null, new()
            { Source = ghe, Name = "Risco fictício", Category = "Acidente" }, ct);

        var filter = new SstOccupationalFilter(employerGroup, client, site, null);
        var choices = await structure.OccupationalOptionsAsync(filter, ct);
        Assert.Equal(client, Assert.Single(choices.Employers).Id);
        Assert.Equal(external, Assert.Single(choices.ExternalEnvironments).Id);
        var overview = await structure.OccupationalViewAsync(filter, false, ct);
        Assert.Equal(2, overview.Groups.Count);
        Assert.Equal(2, overview.WorkerCount);
        Assert.Equal(unallocated, Assert.Single(Assert.Single(overview.UnassignedRoles).Workers).Id);
        var filtered = await structure.OccupationalViewAsync(filter with { ExternalEnvironment = external }, true, ct);
        var group = Assert.Single(filtered.Groups);
        Assert.Equal(ghe, group.Id);
        Assert.Equal(allocated, Assert.Single(Assert.Single(group.Roles).Workers).Id);
        Assert.Equal(risk, Assert.Single(group.Risks).Id);
        Assert.Empty(filtered.UnassignedRoles);
        Assert.DoesNotContain("cpf", JsonSerializer.Serialize(filtered), StringComparison.OrdinalIgnoreCase);

        await Assert.ThrowsAsync<MissingRecord>(() => structure.OccupationalViewAsync(filter with { ExternalEnvironment = otherExternal }, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => structure.SetActiveAsync(SstStructure.ExternalEnvironments, external, externalRow.Form.Version, false, ct));
        Assert.Single(await structure.ExportExternalEnvironmentsAsync(site, null, false, [external], ct));
        await Assert.ThrowsAsync<MissingRecord>(() => structure.ExportExternalEnvironmentsAsync(site, null, false, [otherExternal], ct));
        var existing = await structure.GetAsync(SstStructure.Groups, ghe, ct);
        await structure.SaveAsync(SstStructure.Groups, ghe, existing.Form with { ExternalEnvironmentId = Guid.Empty }, ct);
        await structure.SetActiveAsync(SstStructure.ExternalEnvironments, external, externalRow.Form.Version, false, ct);
        Assert.Empty((await structure.OccupationalOptionsAsync(filter, ct)).ExternalEnvironments);
        Assert.True(await db.Audit.AnyAsync(row => row.EntityId == site && row.Action == "sst.estrutura_exportar", ct));
        await transaction.RollbackAsync(ct);
    }
}
