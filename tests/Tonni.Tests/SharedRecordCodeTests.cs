using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Theory]
    [InlineData("extintores")]
    [InlineData("sst")]
    [InlineData("climatizacao")]
    [InlineData("seguranca")]
    [InlineData("dedetizacao")]
    [InlineData("agua-e-gas")]
    [InlineData("energia-solar")]
    [InlineData("locacao")]
    public async Task RecordCodesFindOrdersAndTicketsByShortAndLegacyReferencesOnlyInTheirBranch(string slug)
    {
        var product = Products.Find(slug)!;
        var connection = Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")
            ?? throw new InvalidOperationException("Configure o banco MySQL local.");
        await using var db = new TonniDb((DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(), connection).Options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var account = (await SignIn(db, "admin")).User.Id;
        var name = "QA numeração " + Guid.NewGuid().ToString("N")[..10];
        var company = new Company { Name = name };
        var main = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", Headquarters = true };
        var elsewhere = new Branch { CompanyId = company.Id, Name = "Filial fictícia" };
        db.AddRange(company, main, elsewhere, Member(main), Member(elsewhere));
        await db.SaveChangesAsync(ct);
        var access = await SignIn(db, "admin", company.Id, main.Id);
        var audit = new AccessService(db, access);
        var work = new WorkService(db, access, audit, product);
        var support = new SupportService(db, access, audit, new ArchiveTestStore(), new FileVerification(null, 0, false));
        var client = await new CompanyService(db, access, audit).AddClientAsync(new(name, null, "Rua fictícia", "", ""), ct);
        var order = await work.CreateAsync(new("Ordem de numeração", client, account, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1))), ct);
        var ticket = await support.OpenAsync(new("Chamado de numeração", SupportService.Categories[0], "Normal", "Mensagem de teste."), [], ct);

        var storedOrder = await db.Orders.AsNoTracking().SingleAsync(row => row.Id == order, ct);
        var storedTicket = await db.Tickets.AsNoTracking().SingleAsync(row => row.Id == ticket, ct);
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", storedOrder.Number);
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", storedTicket.Protocol);
        var orderAlias = "OP-" + order.ToString("N")[..8].ToUpperInvariant();
        var ticketAlias = "SUP-" + ticket.ToString("N")[..8].ToUpperInvariant();
        var previousOrderNumber = FormattableString.Invariant($"OP{storedOrder.SequenceNumber:D3}");
        var previousTicketNumber = FormattableString.Invariant($"CH{storedTicket.SequenceNumber:D3}");
        foreach (var code in new[] { storedOrder.Number, previousOrderNumber, orderAlias })
            Assert.Equal(order, Assert.Single(await work.ListAsync(code, 0, 10, ct)).Id);
        foreach (var code in new[] { storedTicket.Protocol, previousTicketNumber, ticketAlias })
            Assert.Equal(storedTicket.Protocol, Assert.Single(await support.ListAsync(false, code, null, 0, 10, ct)).Ticket.Protocol);
        Assert.Empty(await support.ListAsync(false, "SUP-", null, 0, 10, ct));
        Assert.Equal(storedOrder.Number, (await work.GetAsync(order, false, ct)).Order.Number);
        if (slug == "climatizacao")
        {
            var directory = new ClimateOrderDirectory(db, access, audit, work,
                new(db, access, work, product), new(db, access, audit, product), product);
            Assert.Equal(storedOrder.Number, Assert.Single((await directory.ReadAsync(new(Search: orderAlias), ct)).Rows).Order.Code);
        }
        if (slug == "extintores")
        {
            var directory = new ExtinguisherOrderDirectory(db, access, audit, work, new(db, access, audit, work, product));
            Assert.Equal(storedOrder.Number, Assert.Single((await directory.ReadAsync(new(Search: orderAlias), ct)).Rows).Code);
        }
        if (slug == "seguranca")
            Assert.Equal(storedOrder.Number, Assert.Single((await work.SecurityOrderDirectoryAsync(new(Search: orderAlias), 0, 10, ct)).Rows).Number);
        Assert.Equal(storedTicket.Protocol, (await support.GetAsync(ticket, false, ct)).Header.Ticket.Protocol);

        var otherAccess = await SignIn(db, "admin", company.Id, elsewhere.Id);
        var otherAudit = new AccessService(db, otherAccess);
        var otherWork = new WorkService(db, otherAccess, otherAudit, product);
        var otherSupport = new SupportService(db, otherAccess, otherAudit, new ArchiveTestStore(), new FileVerification(null, 0, false));
        Assert.Empty(await otherWork.ListAsync(orderAlias, 0, 10, ct));
        Assert.Empty(await otherWork.ListAsync(previousOrderNumber, 0, 10, ct));
        Assert.Empty(await otherSupport.ListAsync(false, ticketAlias, null, 0, 10, ct));
        Assert.Empty(await otherSupport.ListAsync(false, previousTicketNumber, null, 0, 10, ct));
        await transaction.RollbackAsync(ct);

        Membership Member(Branch branch) =>
            new() { CompanyId = company.Id, BranchId = branch.Id, AccountId = account, Role = Roles.Administrator, Permissions = Permission.Standard };
    }
}
