using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task EmployerDirectoryCombinesBranchFiltersAndKeepsPaginationAndRegistration()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var service = new CompanyService(db, admin, new(db, admin));
        var tag = Guid.NewGuid().ToString("N")[..8];
        var registrationBase = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var first = await Add(1);
        for (var number = 2; number <= 6; number++) await Add(number);
        var archived = await Add(7);
        await service.SetClientActiveAsync(archived, false, 1, ct);

        var filter = new SstEmployerFilter(tag.ToUpperInvariant(), "Empregador", "contato", null, "ativos", "-email", 1, 5);
        var page = await service.SstEmployersAsync(filter, ct);
        Assert.Equal((1, 5, 6, 2), (page.First, page.Last, page.Total, page.Pages));
        Assert.Equal(5, page.Items.Count);
        Assert.StartsWith("contato6", page.Items[0].Email);
        var last = await service.SstEmployersAsync(filter with { Page = int.MaxValue }, ct);
        Assert.Equal((2, 6, 6), (last.Page, last.First, last.Last));
        Assert.Equal(first, Assert.Single(last.Items).LocalId);

        var masked = $"{registrationBase[..2]}.{registrationBase[2..5]}.{registrationBase[5..]}/0001-01";
        Assert.Equal(first, Assert.Single((await service.SstEmployersAsync(filter with { Registration = masked }, ct)).Items).LocalId);
        Assert.Equal(first, Assert.Single((await service.SstEmployersAsync(filter with { Search = masked }, ct)).Items).LocalId);
        Assert.Equal(first, Assert.Single((await service.SstEmployersAsync(filter with { Search = $"contato1.{tag}@tonni.test" }, ct)).Items).LocalId);
        Assert.Empty((await service.SstEmployersAsync(filter with { Name = "%" }, ct)).Items);
        await Assert.ThrowsAsync<InvalidData>(() => service.SstEmployersAsync(filter with { Registration = "-/." }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SstEmployersAsync(filter with { Size = 1 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SstEmployersAsync(filter with { Order = "telefone" }, ct));
        var archivedPage = await service.SstEmployersAsync(filter with { State = "todos", Order = "situacao" }, ct);
        Assert.Equal(7, archivedPage.Total);
        Assert.Equal(archived, archivedPage.Items[0].LocalId);
        await service.SetClientActiveAsync(archived, true, 2, ct);
        Assert.Empty((await service.SstEmployersAsync(filter with { State = "arquivados" }, ct)).Items);

        var row = await service.ClientAsync(first, ct);
        await service.EditClientAsync(first, new("Empregador atualizado " + tag, row.Document, row.Address, row.Contact,
            $"novo.{tag}@tonni.test", "Grupo SST"), row.Version, row.CompanyVersion, ct);
        Assert.Equal(first, Assert.Single((await service.SstEmployersAsync(filter with { Email = "novo" }, ct)).Items).LocalId);
        Assert.Equal("Grupo SST", (await service.ClientAsync(first, ct)).EmployerGroup);

        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Administrator);
        var otherUnit = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var scopedService = new CompanyService(db, otherUnit, new(db, otherUnit));
        Assert.Empty((await scopedService.SstEmployersAsync(filter, ct)).Items);
        await scopedService.AddClientAsync(new(row.Name, row.Document, row.Address, row.Contact, $"local.{tag}@tonni.test"), ct);
        Assert.Empty((await scopedService.SstEmployersAsync(filter with { Email = "novo" }, ct)).Items);
        Assert.Single((await scopedService.SstEmployersAsync(filter with { Email = "local" }, ct)).Items);
        await transaction.RollbackAsync(ct);

        Task<Guid> Add(int number) => service.AddClientAsync(new($"Empregador {tag} {number}", registrationBase + $"0001{number:00}",
            "Endereço fictício", "", $"contato{number}.{tag}@tonni.test"), ct);
    }
}
