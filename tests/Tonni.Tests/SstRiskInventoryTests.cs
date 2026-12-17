using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstRiskInventoryUsesLocalEmployerGroupEmployerAndEstablishment()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var inventory = new SstPrevention(db, admin, audit, product, new ArchiveTestStore(), new(null, 0, false));
        var clients = new CompanyService(db, admin, audit);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var economicGroup = "Grupo fictício " + stamp;
        var first = await Employer("Empresa A", economicGroup);
        var second = await Employer("Empresa B", economicGroup);
        var independent = await Employer("Empresa C", "Outro grupo " + stamp);
        var main = await Site(first, "Unidade operacional");
        var satellite = await Site(first, "Unidade de apoio");
        var peer = await Site(second, "Unidade operacional");
        var other = await Site(independent, "Unidade operacional");
        var mainRisk = await AddRisk(main, "Setor A");
        var satelliteRisk = await AddRisk(satellite, "Setor A");
        var peerRisk = await AddRisk(peer, "Setor A");
        var otherRisk = await AddRisk(other, "Setor A");
        var options = await inventory.RiskInventoryChoicesAsync(ct);
        var mainSite = Assert.Single(options.Sites, site => site.Id == main);
        Assert.Equal(first, mainSite.Employer);
        Assert.Equal(economicGroup, mainSite.EmployerGroup);
        Assert.Equal(main, Assert.Single(options.Groups, group => group.Id == mainRisk.Group).Establishment);
        Assert.Equal(peer, Assert.Single(options.Groups, group => group.Id == peerRisk.Group).Establishment);

        var scope = new SstRiskInventoryFilter(Search: stamp, EmployerGroup: economicGroup);
        Assert.Equal(new[] { mainRisk.Id, satelliteRisk.Id, peerRisk.Id }.Order(), (await List(scope)).Select(row => row.Id).Order());
        Assert.Equal(otherRisk.Id, Assert.Single(await List(scope with { EmployerGroup = null, Employer = independent })).Id);
        var employerScope = scope with { Employer = first, Priority = 1, Monitoring = "Mensal", Cbo = "411005" };
        Assert.Equal(new[] { mainRisk.Id, satelliteRisk.Id }.Order(), (await List(employerScope)).Select(row => row.Id).Order());
        Assert.Equal(mainRisk.Id, Assert.Single(await List(employerScope with { Establishment = main })).Id);
        Assert.Equal(mainRisk.Id, Assert.Single(await inventory.MatrixAsync(employerScope with { Establishment = main }, ct)).Id);
        Assert.Equal(peerRisk.Id, Assert.Single(await List(new(Establishment: peer))).Id);
        Assert.Empty(await List(employerScope with { Establishment = peer }));
        Assert.Empty(await inventory.MatrixAsync(employerScope with { Group = peerRisk.Group }, ct));
        Assert.Empty(await List(scope with { Employer = independent }));
        Assert.Empty(await List(scope with { Establishment = Guid.NewGuid() }));

        await inventory.SetActiveAsync(SstPrevention.Risks, mainRisk.Id, 1, false, ct);
        var archived = await structure.GetAsync(SstStructure.Groups, mainRisk.Group, ct);
        await structure.SetActiveAsync(SstStructure.Groups, mainRisk.Group, archived.Form.Version, false, ct);
        Assert.Empty(await List(employerScope with { Establishment = main }));
        var historical = Assert.Single(await inventory.MatrixAsync(employerScope with { Establishment = main, Archived = true }, ct));
        Assert.False(historical.Active);
        Assert.Equal(mainRisk.Id, historical.Id);
        Assert.Contains((await inventory.RiskInventoryChoicesAsync(ct)).Groups, choice => choice.Id == mainRisk.Group);

        var branch = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var otherUser = await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var outside = new SstPrevention(db, otherUser, new(db, otherUser), product, new ArchiveTestStore(), new(null, 0, false));
        Assert.DoesNotContain((await outside.RiskInventoryChoicesAsync(ct)).Sites, site => site.Id == main);
        Assert.Empty(await outside.MatrixAsync(employerScope with { Establishment = main, Archived = true }, ct));
        await tx.RollbackAsync(ct);

        Task<Guid> Employer(string name, string group) => clients.AddClientAsync(new(name + " " + stamp, null, "Rua de teste", "", "", group), ct);
        Task<Guid> Site(Guid employer, string name) => structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = name, Responsible = "Responsável fictício" }, ct);
        async Task<(Guid Id, Guid Group)> AddRisk(Guid site, string name)
        {
            var role = await structure.SaveAsync(SstStructure.Roles, null,
                new() { Parent = site, Name = "Operador", Sector = "Operação", Cbo = "4110-05" }, ct);
            var group = await structure.SaveAsync(SstStructure.Groups, null,
                new() { Parent = site, Name = name, Environment = "Ambiente fictício", Roles = [role] }, ct);
            var id = await inventory.SaveAsync(SstPrevention.Risks, null,
                new() { Source = group, Name = "Risco de teste " + stamp, Category = "Físico", RiskPriority = 1, Monitoring = "Mensal" }, ct);
            return (id, group);
        }

        Task<IReadOnlyList<SstPreventionRow>> List(SstRiskInventoryFilter filter) =>
            inventory.ListAsync(SstPrevention.Risks, filter.Search, filter.Group, filter.Source, filter.Category, filter.Archived, 1, ct,
                site: filter.Establishment, cbo: filter.Cbo, monitoring: filter.Monitoring, riskPriority: filter.Priority,
                riskStatus: filter.Status, employerGroup: filter.EmployerGroup, employer: filter.Employer);
    }

    [Fact]
    public async Task SstRiskInventoryFiltersByOccupationMonitoringPriorityAndStatus()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var inventory = new SstPrevention(db, admin, audit, product, new ArchiveTestStore(), new(null, 0, false));
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador " + stamp, null, "Rua fictícia", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Estabelecimento de teste", Responsible = "Pessoa fictícia" }, ct);
        var supervisor = await Role("Operador", "1234-01");
        var secondRole = await Role("Segundo operador", "1234.01");
        var technician = await Role("Auxiliar", "5678-02");
        var first = await Group("Equipe de operação", [supervisor, secondRole]);
        var second = await Group("Equipe de apoio", [technician]);
        var weekly = await Risk(first, "Perigo A", "Semanal", 1);
        var monthly = await Risk(first, "Perigo B", "Mensal", 2);
        var legacy = await Risk(first, "Perigo C", null);
        var unrelated = await Risk(second, "Perigo D", "Semanal", 5);
        await Assert.ThrowsAsync<InvalidData>(() => Risk(second, "Perigo não gravado", "Diário"));
        await Assert.ThrowsAsync<InvalidData>(() => inventory.MatrixAsync(new(Cbo: "%"), ct));
        await Assert.ThrowsAsync<InvalidData>(() => inventory.MatrixAsync(new(Monitoring: "Diário"), ct));

        var filter = new SstRiskInventoryFilter(Search: stamp, Cbo: "123401", Monitoring: "Semanal");
        Assert.Equal(weekly, Assert.Single(await List(filter)).Id);
        Assert.Equal(weekly, Assert.Single(await inventory.MatrixAsync(filter, ct)).Id);
        Assert.Equal(weekly, Assert.Single(await List(filter with { Cbo = "1234/01" })).Id);
        Assert.Equal(new[] { weekly, unrelated }.Order(), (await List(filter with { Cbo = null })).Select(row => row.Id).Order());
        Assert.Equal(new[] { weekly, monthly, legacy }.Order(), (await List(filter with { Monitoring = null })).Select(row => row.Id).Order());
        Assert.Equal(legacy, Assert.Single(await List(filter with { Monitoring = SstPrevention.NoMonitoring })).Id);
        Assert.Empty(await inventory.MatrixAsync(filter with { Group = second }, ct));
        Assert.Empty(await List(filter with { Category = "Químico" }));

        Assert.Equal(weekly, Assert.Single(await List(filter with { Monitoring = null, Priority = 1 })).Id);
        Assert.Equal(monthly, Assert.Single(await inventory.MatrixAsync(filter with { Monitoring = null, Priority = 2 }, ct)).Id);
        Assert.Equal(unrelated, Assert.Single(await List(filter with { Cbo = null, Priority = 5 })).Id);
        Assert.Equal(legacy, Assert.Single(await List(filter with { Monitoring = null, Priority = 0 })).Id);
        Assert.Empty(await List(filter with { Priority = 3 }));
        await Assert.ThrowsAsync<InvalidData>(() => Risk(first, "Perigo inválido", "Mensal", 6));
        await Assert.ThrowsAsync<InvalidData>(() => List(filter with { Priority = 6 }));
        await Assert.ThrowsAsync<InvalidData>(() => inventory.MatrixAsync(filter with { Status = "indefinido" }, ct));

        var saved = await inventory.ReadAsync(SstPrevention.Risks, weekly, ct);
        await inventory.SaveAsync(SstPrevention.Risks, weekly, saved.Form with { Monitoring = null, RiskPriority = null, Control = "Controle revisado" }, ct);
        var updated = (await inventory.ReadAsync(SstPrevention.Risks, weekly, ct)).Form;
        Assert.Equal("Semanal", updated.Monitoring);
        Assert.Equal((byte)1, updated.RiskPriority);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inventory.SaveAsync(SstPrevention.Risks, weekly, saved.Form, ct));
        await inventory.SetActiveAsync(SstPrevention.Risks, weekly, 2, false, ct);
        Assert.Empty(await List(filter));
        Assert.Equal(weekly, Assert.Single(await inventory.MatrixAsync(filter with { Archived = true }, ct)).Id);
        var both = filter with { Monitoring = null, Status = SstPrevention.AllRiskStatuses };
        Assert.Equal(new[] { weekly, monthly, legacy }.Order(), (await List(both)).Select(row => row.Id).Order());
        var archive = Assert.Single(await inventory.MatrixAsync(both with { Priority = 1 }, ct));
        Assert.Equal(weekly, archive.Id);
        Assert.False(archive.Active);
        Assert.Empty(await List(filter with { Archived = true, Status = SstPrevention.ActiveRiskStatus, Priority = 1 }));
        await inventory.SetActiveAsync(SstPrevention.Risks, weekly, 3, true, ct);
        var restored = await inventory.ReadAsync(SstPrevention.Risks, weekly, ct);
        var program = await inventory.SaveAsync(SstPrevention.Programs, null, new() { Source = first, Responsible = "Pessoa fictícia" }, ct);
        var preview = await inventory.PreviewAsync(program, ct);
        Assert.Contains("Imediato", Encoding.Latin1.GetString(SstPrevention.PreviewPdf(preview).Content));
        var original = await inventory.IssueAsync(program, Guid.NewGuid(), preview.Fingerprint, ct);

        await inventory.SaveAsync(SstPrevention.Risks, weekly,
            restored.Form with { Monitoring = SstPrevention.NoMonitoring, RiskPriority = 4 }, ct);
        var changed = await inventory.PreviewAsync(program, ct);
        Assert.Contains("Longo prazo", Encoding.Latin1.GetString(SstPrevention.PreviewPdf(changed).Content));
        Assert.DoesNotContain("Imediato", Encoding.Latin1.GetString(SstPrevention.PreviewPdf(changed).Content));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inventory.IssueAsync(program, Guid.NewGuid(), preview.Fingerprint, ct));
        Assert.Contains("Imediato", Encoding.Latin1.GetString((await inventory.IssuedFileAsync(program, original, false, ct)).Content));
        var reclassified = await inventory.ReadAsync(SstPrevention.Risks, weekly, ct);
        await inventory.SaveAsync(SstPrevention.Risks, weekly, reclassified.Form with { RiskPriority = 3 }, ct);
        Assert.Equal(weekly, Assert.Single(await List(filter with { Monitoring = null, Priority = 3 })).Id);
        var final = await inventory.ReadAsync(SstPrevention.Risks, weekly, ct);
        await inventory.SaveAsync(SstPrevention.Risks, weekly, final.Form with { RiskPriority = 0 }, ct);
        Assert.Equal(new[] { weekly, legacy }.Order(), (await List(filter with { Monitoring = null, Priority = 0 })).Select(row => row.Id).Order());
        Assert.Empty(await List(filter));
        var undefined = await List(filter with { Monitoring = SstPrevention.NoMonitoring });
        Assert.Equal(new[] { weekly, legacy }.Order(), undefined.Select(row => row.Id).Order());
        Assert.All(undefined, row => Assert.Null(row.Form.Monitoring));

        var branch = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var outsider = await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var outside = new SstPrevention(db, outsider, new(db, outsider), product, new ArchiveTestStore(), new(null, 0, false));
        Assert.Empty(await outside.MatrixAsync(filter with { Group = first, Monitoring = null }, ct));
        await tx.RollbackAsync(ct);

        Task<Guid> Role(string name, string cbo) => structure.SaveAsync(SstStructure.Roles, null, new()
            { Parent = site, Name = name, Sector = "Operação", Cbo = cbo }, ct);
        Task<Guid> Group(string name, Guid[] roles) => structure.SaveAsync(SstStructure.Groups, null, new()
            { Parent = site, Name = name, Environment = "Ambiente fictício", Roles = roles }, ct);
        Task<Guid> Risk(Guid group, string name, string? monitoring, byte? priority = null) => inventory.SaveAsync(SstPrevention.Risks, null, new()
            { Source = group, Name = name + " " + stamp, Category = "Físico", Probability = 2, Severity = 2, Monitoring = monitoring, RiskPriority = priority }, ct);
        Task<IReadOnlyList<SstPreventionRow>> List(SstRiskInventoryFilter search) =>
            inventory.ListAsync(SstPrevention.Risks, search.Search, search.Group, search.Source, search.Category,
                search.Archived, 1, ct, cbo: search.Cbo, monitoring: search.Monitoring, riskPriority: search.Priority, riskStatus: search.Status);
    }
}
