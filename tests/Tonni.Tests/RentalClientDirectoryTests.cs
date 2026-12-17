using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalClientDirectoryReusesRentalCustodyAndKeepsContactsAndRegistrationScopedToBranch()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = (await SignIn(db, "tecnico")).User.Id;
        var head = await SignIn(db, "admin");
        var branch = await new CompanyService(db, head, new(db, head)).AddBranchAsync("Filial fictícia da carteira de clientes", "Contagem", ct);
        var admin = await SignIn(db, "admin", head.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var service = new CompanyService(db, admin, audit);
        var directory = new ClientDirectory(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var member = new Membership { CompanyId = head.CompanyId, BranchId = branch, AccountId = technician, Role = Roles.Technician,
            Permissions = [Permission.Clients, Permission.Operations] };
        db.Memberships.Add(member);
        await db.SaveChangesAsync(ct);

        var today = RentalAvailability.Today;
        var monthStart = new DateTimeOffset(today.Year, today.Month, 1, 0, 0, 0, TimeSpan.FromHours(-3));
        var main = await Client("Carteira Alpha", "(31) 3398-7700", "529.982.247-25");
        var pending = await Client("Carteira Beta", "Felipe (31) 98765-4321");
        var completed = await Client("Carteira Gama", "+55 (31) 3333-2323");
        var unassigned = await Client("Carteira Delta");
        var cancelled = await Client("Carteira Épsilon");
        var archived = await Client("Carteira Arquivada");
        var registrations = await db.ClientUnits.Where(row => row.Id == main || row.Id == pending || row.Id == completed).ToDictionaryAsync(row => row.Id, ct);
        Assert.NotNull(registrations[main].RentalRegisteredAt);
        registrations[main].RentalRegisteredAt = monthStart;
        registrations[pending].RentalRegisteredAt = monthStart.AddSeconds(-1);
        registrations[completed].RentalRegisteredAt = null;
        await db.SaveChangesAsync(ct);
        const string phone = "(31) 98888-7777";
        await directory.SaveContactAsync(null, new(main, "Ana", null, "aluguel@example.invalid", phone, "Telefone"), ct);
        await directory.SaveContactAsync(null, new(main, "Bruna", null, "bruna@example.invalid", "(31) 98888-7778", null), ct);
        var disabledPhone = await directory.SaveContactAsync(null, new(pending, "Contato arquivado", null, "oculto@example.invalid", "(31) 98888-6666", null), ct);
        await directory.SetActiveAsync<ClientContact>(disabledPhone, false, 1, ct);
        await directory.SaveAddressAsync(null, new(main, "Base", null, "Rua fictícia", "1", null, "Contagem", "MG"), ct);
        var disabledAddress = await directory.SaveAddressAsync(null, new(main, "Antigo", null, "Rua antiga", "2", null, "Betim", "MG"), ct);
        await directory.SetActiveAsync<ClientAddress>(disabledAddress, false, 1, ct);
        await service.SetClientActiveAsync(archived, false, 1, ct);

        await Contract(main, 2, 1, technician);
        await Contract(main, 1, 0, technician);
        await Contract(pending, 1, 0, technician, held: true);
        await Contract(completed, 1, 1, technician);
        await Contract(unassigned, 1, 0);
        await Contract(cancelled, 1, 0, technician, cancelledBooking: true);
        await db.SaveChangesAsync(ct);

        var current = await service.RentalClientsAsync(new("Carteira"), ct);
        Assert.Equal(new RentalClientCounts(5, 2, 3, 3), current.Counts);
        var alpha = Assert.Single(current.Rows, row => row.Id == main);
        Assert.Equal(phone, alpha.Phone);
        Assert.Equal("aluguel@example.invalid", alpha.Email);
        Assert.Equal("Contagem/MG", alpha.CityState);
        Assert.Equal(new DateOnly(today.Year, today.Month, 1), alpha.RegisteredOn);
        Assert.Null(Assert.Single(current.Rows, row => row.Id == completed).RegisteredOn);
        Assert.Equal(alpha.Id, Assert.Single((await service.RentalClientsAsync(new("529.982"), ct)).Rows).Id);
        Assert.Equal(alpha.Id, Assert.Single((await service.RentalClientsAsync(new("bruna@example.invalid"), ct)).Rows).Id);
        Assert.Equal(alpha.Id, Assert.Single((await service.RentalClientsAsync(new("(31) 98888-7778"), ct)).Rows).Id);
        Assert.Equal(completed, Assert.Single((await service.RentalClientsAsync(new("3333-2323"), ct)).Rows).Id);
        Assert.Empty((await service.RentalClientsAsync(new("98765-4321"), ct)).Rows);
        Assert.Empty((await service.RentalClientsAsync(new("988886666"), ct)).Rows);
        Assert.Empty((await service.RentalClientsAsync(new("oculto@example.invalid"), ct)).Rows);
        var rented = await service.RentalClientsAsync(new("Carteira", Indicator: CompanyService.RentalClientsRented), ct);
        Assert.Equal(new[] { main, unassigned }, rented.Rows.Select(row => row.Id));
        Assert.Equal(current.Counts, rented.Counts);
        Assert.Equal(new[] { pending, unassigned, cancelled }, (await service.RentalClientsAsync(new("Carteira",
            Indicator: CompanyService.RentalClientsNoPhone), ct)).Rows.Select(row => row.Id));
        Assert.Equal(6, (await service.RentalClientsAsync(new("Carteira", "todos"), ct)).Total);
        Assert.Equal(archived, Assert.Single((await service.RentalClientsAsync(new("Carteira", "arquivados"), ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => service.RentalClientsAsync(new(Indicator: "inexistente"), ct));

        var original = await SignIn(db, "admin", head.CompanyId, head.BranchId);
        var sibling = new CompanyService(db, original, new(db, original));
        var elsewhere = await sibling.AddClientAsync(new("Mesmo cliente na outra filial", "529.982.247-25", "Rua fictícia", "(31) 3333-2020", "outra@example.invalid"), ct);
        var result = await sibling.RentalClientsAsync(new("529.982"), ct);
        Assert.Equal(0, result.Counts.Rented);
        Assert.Equal("(31) 3333-2020", Assert.Single(result.Rows).Phone);
        Assert.Equal(elsewhere, Assert.Single(result.Rows).Id);
        Assert.NotEqual(main, elsewhere);
        await Assert.ThrowsAsync<MissingRecord>(() => sibling.ClientAsync(main, ct));

        var tech = await SignIn(db, "tecnico", head.CompanyId, branch);
        var limited = new CompanyService(db, tech, new(db, tech));
        var visible = await limited.RentalClientsAsync(new("Carteira", Indicator: CompanyService.RentalClientsRented), ct);
        Assert.Equal(main, Assert.Single(visible.Rows).Id);
        member.Permissions = [Permission.Clients];
        await db.SaveChangesAsync(ct);
        tech = await SignIn(db, "tecnico", head.CompanyId, branch);
        limited = new CompanyService(db, tech, new(db, tech));
        Assert.Null((await limited.RentalClientsAsync(new("Carteira"), ct)).Counts.Rented);
        await Assert.ThrowsAsync<AccessDenied>(() => limited.RentalClientsAsync(new(Indicator: CompanyService.RentalClientsRented), ct));

        await SignIn(db, "admin", head.CompanyId, branch);
        for (var index = 1; index <= 26; index++)
        {
            var registered = new Client { CompanyId = head.CompanyId, Name = $"Paginação fictícia {index:D2}" };
            db.Clients.Add(registered);
            db.ClientUnits.Add(new() { CompanyId = head.CompanyId, BranchId = branch, ClientId = registered.Id, Address = "Rua fictícia",
                RentalRegisteredAt = monthStart });
        }
        await db.SaveChangesAsync(ct);
        var page = await service.RentalClientsAsync(new("Paginação fictícia", Indicator: CompanyService.RentalClientsThisMonth, Page: 9000), ct);
        Assert.Equal(2, page.Page);
        Assert.Equal(2, page.Pages);
        Assert.Equal(26, page.Counts.ThisMonth);
        Assert.Equal("Paginação fictícia 26", Assert.Single(page.Rows).Name);
        Assert.True(await db.Audit.AnyAsync(row => row.BranchId == branch && row.Action == "locacao.carteira_clientes_consultar", ct));

        Task<Guid> Client(string name, string contact = "", string? document = null) =>
            service.AddClientAsync(new(name, document, "Rua fictícia", contact, ""), ct);

        async Task Contract(Guid customer, int units, int returned, Guid? assigned = null, bool held = false, bool cancelledBooking = false)
        {
            var id = await work.CreateAsync(new("Locação fictícia da carteira", customer, assigned, today), ct);
            db.WorkEvents.Add(Event(id, "contratos", held: false));
            db.WorkEvents.Add(Event(id, RentalDeliveries.StageKey, held));
            if (returned > 0) db.WorkEvents.Add(Event(id, WorkService.RentalReturnStage, held: false, returned));
            for (var unit = 0; unit < units; unit++)
                db.Reservations.Add(new Reservation { CompanyId = head.CompanyId, BranchId = branch, OrderId = id,
                    Asset = Guid.NewGuid().ToString("N"), Starts = today, Ends = today.AddDays(4) });
            if (cancelledBooking)
                db.RentalBookings.Add(new() { CompanyId = head.CompanyId, BranchId = branch, OrderId = id, ClientUnitId = customer, OwnerId = admin.User.Id,
                    Starts = today, Ends = today.AddDays(4), Created = DateTimeOffset.UtcNow, Cancelled = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(ct);
        }

        WorkEvent Event(Guid order, string stage, bool held, int quantity = 0) => new()
        {
            CompanyId = head.CompanyId, BranchId = branch, OrderId = order, ActorId = admin.User.Id, OperationId = Guid.NewGuid(),
            Stage = stage, Created = DateTimeOffset.UtcNow, Held = held, ResultVersion = 1,
            Values = JsonSerializer.Serialize(new { data = today.ToString("yyyy-MM-dd"), quantidade = quantity.ToString() })
        };
    }
}
