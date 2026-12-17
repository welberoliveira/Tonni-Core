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
    public async Task WorkerBiometricStatusIsScopedToTheBranchAndAdministrator()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var admin = await SignIn(db, "admin");
        var structure = For(admin);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, admin, new(db, admin))
            .AddClientAsync(new("Empregador biometria " + stamp, null, "Rua fictícia", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Estabelecimento biometria " + stamp, Responsible = "Equipe" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null,
            new() { Parent = site, Name = "Técnico de teste", Sector = "Setor fictício" }, ct);
        var enrolled = await Worker("Alfa", "cadastrada");
        var unenrolled = await Worker("Beta", "sem-cadastro");
        var unknown = await Worker("Gama", null);
        var archived = await Worker("Arquivado", "cadastrada");
        await structure.SetActiveAsync(SstStructure.Workers, archived, 1, false, ct);

        var filter = new SstWorkerDirectoryFilter(null, site, role, null, "Biometria " + stamp, null, null, null, null, null, 1, 10);
        Assert.Equal(3, (await structure.WorkerDirectoryAsync(filter, ct)).Total);
        Assert.Equal(enrolled, await OnlyWorkerAsync("cadastrada"));
        Assert.Equal(unenrolled, await OnlyWorkerAsync("sem-cadastro"));
        Assert.Equal(unknown, await OnlyWorkerAsync(SstStructure.UnknownBiometricStatus));
        var all = await structure.WorkerDirectoryAsync(filter with { BiometricStatus = "cadastrada", State = "todos" }, ct);
        Assert.Equal(2, all.Total);
        Assert.Contains(all.Items, row => row.Worker.Id == archived);
        await Assert.ThrowsAsync<InvalidData>(() => structure.WorkerDirectoryAsync(filter with { BiometricStatus = "desconhecido" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => structure.SaveAsync(SstStructure.Roles, null, new() { BiometricStatus = "cadastrada" }, ct));

        var current = (await structure.GetAsync(SstStructure.Workers, enrolled, ct)).Form;
        await structure.SaveAsync(SstStructure.Workers, enrolled, current with { BiometricStatus = null }, ct);
        Assert.Equal(enrolled, await OnlyWorkerAsync("cadastrada"));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => structure.SaveAsync(SstStructure.Workers, enrolled,
            current with { BiometricStatus = "sem-cadastro" }, ct));
        current = (await structure.GetAsync(SstStructure.Workers, enrolled, ct)).Form;
        await Assert.ThrowsAsync<InvalidData>(() => structure.SaveAsync(SstStructure.Workers, enrolled,
            current with { BiometricStatus = "invalida" }, ct));
        await structure.SaveAsync(SstStructure.Workers, enrolled, current with { BiometricStatus = SstStructure.UnknownBiometricStatus }, ct);
        Assert.Null(await db.SstWorkers.Where(row => row.Id == enrolled).Select(row => row.BiometricStatus).SingleAsync(ct));
        Assert.Equal(2, (await structure.WorkerDirectoryAsync(filter with { BiometricStatus = SstStructure.UnknownBiometricStatus }, ct)).Total);
        Assert.True(await db.Audit.AnyAsync(row => row.Action == "sst.trabalhador_biometria_alterar" && row.BranchId == admin.BranchId, ct));
        Assert.True(await db.Audit.AnyAsync(row => row.Action == "sst.trabalhador_biometria_filtrar" && row.BranchId == admin.BranchId, ct));

        var reader = new Account { Issuer = "tonni-local:sst", Subject = "teste-biometria-" + stamp, Name = "Técnico fictício" };
        db.Accounts.Add(reader);
        db.Credentials.Add(new() { AccountId = reader.Id, Login = reader.Subject, PasswordHash = IdentitySecurity.HashPassword(stamp + stamp) });
        db.Memberships.Add(new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = reader.Id, Role = Roles.Technician,
            Permissions = [Permission.Operations] });
        await db.SaveChangesAsync(ct);
        var technician = new Access();
        await new AccessService(db, technician).ResolveLocalAsync(reader.Id, true, admin.CompanyId, admin.BranchId, ct);
        var restricted = For(technician);
        var technicianRow = await restricted.GetAsync(SstStructure.Workers, unenrolled, ct);
        Assert.Null(technicianRow.Form.BiometricStatus);
        Assert.DoesNotContain("BiometricStatus", JsonSerializer.Serialize(technicianRow));
        Assert.All((await restricted.WorkerDirectoryAsync(filter, ct)).Items, row => Assert.Null(row.Worker.Form.BiometricStatus));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.WorkerDirectoryAsync(filter with { BiometricStatus = "sem-cadastro" }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.SaveAsync(SstStructure.Workers, unenrolled,
            technicianRow.Form with { BiometricStatus = "cadastrada" }, ct));
        await restricted.SaveAsync(SstStructure.Workers, unenrolled, technicianRow.Form, ct);
        Assert.Equal(unenrolled, await OnlyWorkerAsync("sem-cadastro"));

        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Administrator);
        var outside = For(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        Assert.Empty((await outside.WorkerDirectoryAsync(filter with { BiometricStatus = "sem-cadastro" }, ct)).Items);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.GetAsync(SstStructure.Workers, unenrolled, ct));
        await transaction.RollbackAsync(ct);

        SstStructure For(Access actor) => new(db, actor, new(db, actor), product);
        Task<Guid> Worker(string marker, string? biometricStatus) => structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = site, Role = role, Name = $"Biometria {stamp} {marker}", Code = stamp + marker,
                Employment = SstStructure.DirectEmployment, BiometricStatus = biometricStatus }, ct);
        async Task<Guid> OnlyWorkerAsync(string biometricStatus) =>
            Assert.Single((await structure.WorkerDirectoryAsync(filter with { BiometricStatus = biometricStatus }, ct)).Items).Worker.Id;
    }
}
