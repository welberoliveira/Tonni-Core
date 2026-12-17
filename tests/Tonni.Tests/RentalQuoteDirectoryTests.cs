using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalQuoteDirectorySearchesPreservedEquipmentAndCountsAuthorizedQuotesBeforePaging()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix))
            .AddBranchAsync("Orçamentos fictícios " + Guid.NewGuid().ToString("N")[..8], "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var pricing = new RentalPricing(db, admin, audit, product);
        var catalog = new CatalogService(db, admin, audit, product);
        var quotes = new RentalQuotes(db, admin, audit, work, company, pricing);
        var bookings = new RentalBookings(db, admin, audit, product, work, company, quotes, pricing);
        await work.ConfigureAsync(new([], product.CaseName), ct);
        var today = RentalAvailability.Today;
        var start = today.AddDays(2);
        var end = start.AddDays(3);
        var client = await company.AddClientAsync(new("Cliente fictício de locação", null, "Rua Fictícia", "", ""), ct);
        var asset = await catalog.CreateAsync(new("BG-033", "Guincho Águia 100%_!", null, null, null), ct);
        var otherAsset = await catalog.CreateAsync(new("PL-107", "Plataforma 100ab!", null, null, null), ct);
        await pricing.SaveAsync(null, new(Guid.NewGuid(), asset, today, "70", null, null, null, null), ct);
        await pricing.SaveAsync(null, new(Guid.NewGuid(), otherAsset, today, "90", null, null, null, null), ct);
        var input = new RentalQuoteInput(Guid.NewGuid(), client, null, "Obra fictícia", "Local fictício", start, end,
            [asset], "10", null, null, true, "Observação fictícia");
        var draft = await SaveAsync("Proposta em rascunho", asset);
        var shown = await SaveAsync("Proposta enviada", asset);
        var approved = await SaveAsync("Proposta aceita", asset);
        var refused = await SaveAsync("Proposta recusada", asset);
        var archived = await SaveAsync("Proposta arquivada", asset);
        await SaveAsync("Outra proposta", otherAsset);
        await quotes.ChangeAsync(shown, new(1, "apresentar"), ct);
        await quotes.ChangeAsync(approved, new(1, "aprovar", "Representante fictício"), ct);
        await quotes.ChangeAsync(refused, new(1, "recusar", "Representante fictício", "Motivo fictício"), ct);
        await quotes.ChangeAsync(archived, new(1, "arquivar"), ct);

        var inProgress = await quotes.ListAsync("aguia", RentalQuotes.PendingFilter, 1, ct);
        Assert.Equal(new RentalQuoteCounts(2, 2), inProgress.Counts);
        Assert.Equal([shown, draft], inProgress.Rows.Select(row => row.Record.Id).ToArray());
        var finished = await quotes.ListAsync("BG-033", RentalQuotes.FinishedFilter, 1, ct);
        Assert.Equal(inProgress.Counts, finished.Counts);
        Assert.Equal([refused, approved], finished.Rows.Select(row => row.Record.Id).ToArray());
        var special = await quotes.ListAsync("100%_!", null, 1, ct);
        Assert.Equal(4, special.Rows.Count);
        Assert.All(special.Rows, row => Assert.Contains(row.Scope.Lines, line => line.Asset == asset));
        var archive = await quotes.ListAsync("aguia", "Arquivado", 1, ct);
        Assert.Equal(archived, Assert.Single(archive.Rows).Record.Id);
        Assert.Equal(inProgress.Counts, archive.Counts);
        var later = await quotes.ListAsync("aguia", RentalQuotes.PendingFilter, 2, ct);
        Assert.Empty(later.Rows);
        Assert.Equal(inProgress.Counts, later.Counts);
        Assert.Empty((await quotes.ListAsync("Observação fictícia", null, 1, ct)).Rows);

        var booking = await bookings.SaveAsync(null, new(Guid.NewGuid(), client, approved, [asset], start, end, start, null), ct);
        var conversion = await bookings.ConfirmAsync(booking, 1, ct);
        Assert.True(conversion.Reserved);
        Assert.Equal(approved, Assert.Single((await quotes.ListAsync("aguia", "Reservado", 1, ct)).Rows).Record.Id);
        await bookings.CancelAsync(booking, (await bookings.ReadAsync(booking, ct)).Version, "Cancelamento fictício", ct);
        Assert.Equal("Reserva cancelada", Assert.Single((await quotes.ListAsync("aguia", "Reserva cancelada", 1, ct)).Rows).Status);
        Assert.Equal(inProgress.Counts, (await quotes.ListAsync("aguia", RentalQuotes.FinishedFilter, 1, ct)).Counts);

        var equipment = await db.Catalog.SingleAsync(row => row.Id == asset, ct);
        equipment.Name = "Nome atual do equipamento";
        await db.SaveChangesAsync(ct);
        Assert.Equal(4, (await quotes.ListAsync("guincho aguia", null, 1, ct)).Rows.Count);
        Assert.Empty((await quotes.ListAsync("nome atual do equipamento", null, 1, ct)).Rows);
        Assert.True(await db.Audit.AnyAsync(row => row.BranchId == branch && row.Action == "locacao.orcamentos_consultar", ct));

        var outside = For(matrix);
        Assert.Equal(new RentalQuoteCounts(0, 0), (await outside.ListAsync("guincho aguia", null, 1, ct)).Counts);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync(draft, ct));
        var technician = await SignIn(db, "tecnico");
        var membership = new Membership { CompanyId = admin.CompanyId, BranchId = branch, AccountId = technician.User.Id,
            Role = Roles.Technician, Permissions = [Permission.Operations] };
        db.Memberships.Add(membership);
        await db.SaveChangesAsync(ct);
        var unpermitted = For(await SignIn(db, "tecnico", admin.CompanyId, branch));
        await Assert.ThrowsAsync<AccessDenied>(() => unpermitted.ListAsync("aguia", null, 1, ct));
        membership.Permissions = [Permission.Operations, Permission.Finance, Permission.Clients];
        await db.SaveChangesAsync(ct);
        var own = For(await SignIn(db, "tecnico", admin.CompanyId, branch));
        await own.SaveAsync(null, input with { Operation = Guid.NewGuid(), Title = "Proposta da técnica" }, ct);
        var visible = await own.ListAsync("BG-033", null, 1, ct);
        Assert.Equal(new RentalQuoteCounts(1, 0), visible.Counts);
        Assert.Equal("Proposta da técnica", Assert.Single(visible.Rows).Record.Title);
        await transaction.RollbackAsync(ct);

        Task<Guid> SaveAsync(string title, Guid equipmentId) =>
            quotes.SaveAsync(null, input with { Operation = Guid.NewGuid(), Title = title, Assets = [equipmentId] }, ct);

        RentalQuotes For(Access actor)
        {
            var log = new AccessService(db, actor);
            return new(db, actor, log, new(db, actor, log, product), new(db, actor, log), new(db, actor, log, product));
        }
    }
}
