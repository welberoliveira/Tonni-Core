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
    public async Task WorkerDirectoryCombinesOccupationalFiltersWithAnActorScopedCpfSearch()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var protection = new EphemeralDataProtectionProvider();
        var product = Products.Find("sst")!;
        var admin = await SignIn(db, "admin");
        var structure = For(admin);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        const string cpf = "111.444.777-35";
        var employer = await new CompanyService(db, admin, new(db, admin)).AddClientAsync(new("Empregador " + stamp, null, "Rua fictícia", "", ""), ct);
        var site = await Site("Oficina " + stamp);
        var otherSite = await Site("Escritório " + stamp);
        var role = await Role(site, "Operador");
        var otherRole = await Role(site, "Assistente");
        var wrongRole = await Role(otherSite, "Operador");
        var first = await Worker(site, role, "Trabalhador QA Alfa", "01", cpf);
        var second = await Worker(site, role, "Trabalhador QA Beta", "02");
        for (var number = 3; number <= 11; number++)
            await Worker(site, otherRole, $"Trabalhador QA {number:00}", $"{number:00}");
        var archived = await Worker(site, otherRole, "Trabalhador QA arquivado", "12");
        await structure.SetActiveAsync(SstStructure.Workers, archived, 1, false, ct);
        await Worker(otherSite, wrongRole, "Trabalhador QA outro local", "13");
        var group = await structure.SaveAsync(SstStructure.Groups, null, new()
        {
            Parent = site, Name = "Oficina GHE", Environment = "Área de manutenção", Roles = [role], Workers = [first, second]
        }, ct);

        var baseFilter = new SstWorkerDirectoryFilter(null, site, null, null, "Trabalhador QA", null, null, null, "ativos", "nome", 1, 10);
        var page = await structure.WorkerDirectoryAsync(baseFilter, ct);
        Assert.Equal((1, 10, 11, 2), (page.First, page.Last, page.Total, page.Pages));
        Assert.Single((await structure.WorkerDirectoryAsync(baseFilter with { Page = 99 }, ct)).Items);
        Assert.Equal(12, (await structure.WorkerDirectoryAsync(baseFilter with { State = "todos" }, ct)).Total);
        Assert.Equal(archived, Assert.Single((await structure.WorkerDirectoryAsync(baseFilter with { State = "arquivados" }, ct)).Items).Worker.Id);
        Assert.Empty((await structure.WorkerDirectoryAsync(baseFilter with { EstablishmentName = "Escritório" }, ct)).Items);
        Assert.Equal(11, (await structure.WorkerDirectoryAsync(baseFilter with { Size = 700 }, ct)).Items.Count);
        await Assert.ThrowsAsync<InvalidData>(() => structure.WorkerDirectoryAsync(baseFilter with { Size = 80 }, ct));

        var combined = baseFilter with { Group = group, Role = role, RoleName = "operador", Order = "ghe" };
        var groupList = await structure.WorkerDirectoryAsync(combined, ct);
        Assert.Equal(new[] { first, second }.Order(), groupList.Items.Select(row => row.Worker.Id).Order());
        Assert.All(groupList.Items, row => Assert.Equal(group, Assert.Single(row.Groups).Id));
        Assert.Equal(second, Assert.Single((await structure.WorkerDirectoryAsync(combined with { Registration = stamp + "02" }, ct)).Items).Worker.Id);

        var token = await structure.CreateWorkerCpfFilterAsync(cpf, ct);
        Assert.DoesNotContain(cpf, token);
        var byCpf = await structure.WorkerDirectoryAsync(combined with { CpfFilter = token }, ct);
        Assert.Equal(first, Assert.Single(byCpf.Items).Worker.Id);
        Assert.Empty((await structure.WorkerDirectoryAsync(combined with { CpfFilter = token, Registration = stamp + "02" }, ct)).Items);
        Assert.True((await structure.GetAsync(SstStructure.Workers, first, ct)).HasLookupCpf);
        Assert.True(await db.Audit.AnyAsync(row => row.BranchId == admin.BranchId && row.Action == "sst.trabalhador_buscar_cpf" && row.Detail == "trabalhadores", ct));
        await Assert.ThrowsAsync<InvalidData>(() => structure.CreateWorkerCpfFilterAsync("111.444", ct));
        await Assert.ThrowsAsync<InvalidData>(() => structure.WorkerDirectoryAsync(baseFilter with { CpfFilter = cpf }, ct));

        var reader = new Account { Issuer = "tonni-local:sst", Subject = "teste-carteira-" + stamp, Name = "Técnico fictício" };
        db.Accounts.Add(reader);
        db.Credentials.Add(new() { AccountId = reader.Id, Login = reader.Subject, PasswordHash = IdentitySecurity.HashPassword(stamp + stamp) });
        db.Memberships.Add(new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = reader.Id, Role = Roles.Technician,
            Permissions = [Permission.Operations] });
        await db.SaveChangesAsync(ct);
        var technician = new Access();
        await new AccessService(db, technician).ResolveLocalAsync(reader.Id, true, admin.CompanyId, admin.BranchId, ct);
        await Assert.ThrowsAsync<InvalidData>(() => For(technician).WorkerDirectoryAsync(baseFilter with { CpfFilter = token }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => For(technician).WorkerDirectoryAsync(baseFilter with { AbsentToday = true }, ct));

        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Administrator);
        var outside = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        Assert.Empty((await For(outside).WorkerDirectoryAsync(combined, ct)).Items);
        await Assert.ThrowsAsync<InvalidData>(() => For(outside).WorkerDirectoryAsync(baseFilter with { CpfFilter = token }, ct));
        await transaction.RollbackAsync(ct);

        SstStructure For(Access actor) => new(db, actor, new(db, actor), product, protection);
        Task<Guid> Site(string name) => structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = employer, Name = name, Responsible = "Equipe" }, ct);
        Task<Guid> Role(Guid parent, string name) => structure.SaveAsync(SstStructure.Roles, null,
            new() { Parent = parent, Name = name, Sector = "Manutenção" }, ct);
        Task<Guid> Worker(Guid parent, Guid function, string name, string suffix, string? lookup = null) => structure.SaveAsync(SstStructure.Workers,
            null, new() { Parent = parent, Role = function, Code = stamp + suffix, Name = name, Employment = "Próprio", LookupCpf = lookup }, ct);
    }
}
