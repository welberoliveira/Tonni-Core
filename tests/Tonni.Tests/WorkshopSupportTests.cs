using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Theory]
    [InlineData("extintores", "Tutorial de Extintores")]
    [InlineData("agua-e-gas", "Tutorial de Água e Gás")]
    public async Task WorkshopSupportSummaryCountsVisibleTicketsAndKeepsProductSpecificDetails(string segment, string title)
    {
        var includesExcerpt = segment == "extintores";
        await using var db = Open(segment);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var account = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var unit = account.Unit;
        var sibling = account.Units.First(row => row.CompanyId == unit.CompanyId && row.BranchId != unit.BranchId && row.Administrator);
        using var storage = new S3ObjectStore("http://127.0.0.1:1", "teste", "teste", "teste");
        var marker = "Ajuda fictícia " + Guid.NewGuid().ToString("N")[..8];
        var personal = Service(await SignIn(db, "tecnico", unit.CompanyId, unit.BranchId));
        var ownTicket = await OpenTicket(personal, "técnico", "Mensagem inicial");
        var latest = "Resposta do técnico: " + new string('a', 190);
        await personal.ReplyAsync(ownTicket, false, latest, [], 1, ct);

        var otherBranch = Service(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        await OpenTicket(otherBranch, "outra filial", "Mensagem de outra filial");
        Assert.Equal(1, (await otherBranch.WorkshopListAsync(marker, null, 1, 10, ct)).Total);

        var admin = Service(await SignIn(db, "admin", unit.CompanyId, unit.BranchId));
        var adminTicket = await OpenTicket(admin, "matriz", "Mensagem do administrador");
        await admin.SetCancelledAsync(adminTicket, false, true, 1, ct);
        var page = await admin.WorkshopListAsync(marker, null, 1, 1, ct);
        Assert.Equal((2, 1, 2), (page.Total, page.Page, page.Pages));
        Assert.Equal(adminTicket, Assert.Single(page.Tickets).Ticket.Id);
        Assert.Equal(includesExcerpt ? "Mensagem do administrador" : null, page.Tickets[0].LastMessage);
        var last = await admin.WorkshopListAsync(marker, null, 9, 1, ct);
        Assert.Equal((2, 2), (last.Page, last.Pages));
        var own = Assert.Single(last.Tickets);
        Assert.Equal(ownTicket, own.Ticket.Id);
        Assert.Equal(includesExcerpt ? latest[..160] + "…" : null, own.LastMessage);
        Assert.Equal(ownTicket, Assert.Single((await admin.WorkshopListAsync(own.Ticket.Protocol, TicketStates.Open, 1, 10, ct)).Tickets).Ticket.Id);
        Assert.Empty((await admin.WorkshopListAsync(own.Ticket.Protocol, TicketStates.Cancelled, 1, 10, ct)).Tickets);
        Assert.Equal(2, (await admin.ListAsync(false, marker, null, 0, 10, ct)).Count);

        technician = await SignIn(db, "tecnico", unit.CompanyId, unit.BranchId);
        personal = Service(technician);
        var personalResults = await personal.WorkshopListAsync(marker, null, 1, 10, ct);
        Assert.Equal(1, personalResults.Total);
        Assert.Equal(ownTicket, Assert.Single(personalResults.Tickets).Ticket.Id);
        Assert.DoesNotContain(personalResults.Tickets, item => item.Ticket.Id == adminTicket);
        if (includesExcerpt)
        {
            Assert.Contains(await db.Audit.AsNoTracking().Where(row => row.BranchId == unit.BranchId).ToArrayAsync(ct),
                row => row.ActorId == technician.User.Id && row.EntityId == unit.BranchId && row.Action == "suporte.lista_resumo" && row.Detail is null);
        }

        var link = await db.Memberships.SingleAsync(row => row.BranchId == unit.BranchId && row.AccountId == technician.User.Id, ct);
        link.Permissions = link.Permissions.Where(item => item != Permission.Support).ToArray();
        await db.SaveChangesAsync(ct);
        var restricted = Service(await SignIn(db, "tecnico", unit.CompanyId, unit.BranchId));
        Assert.Throws<AccessDenied>(restricted.RequireWorkshopHelp);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.WorkshopListAsync(marker, null, 1, 25, ct));

        var guide = WorkshopSupportGuide.CreatePdf(segment);
        var pdf = Encoding.Latin1.GetString(guide.Content);
        Assert.Equal($"tutorial-tonni-{segment}.pdf", guide.Name);
        Assert.StartsWith("%PDF-", pdf);
        Assert.Contains(title, pdf);
        Assert.Contains("3 MB", pdf);
        Assert.Contains(includesExcerpt ? "Painel de validades" : "vasilhames devolvidos", pdf);
        Assert.DoesNotContain(marker, pdf);
        Assert.Throws<MissingRecord>(() => WorkshopSupportGuide.CreatePdf("locacao"));
        await transaction.RollbackAsync(ct);

        SupportService Service(Access actor) => new(db, actor, new(db, actor), storage, new FileVerification(null, 0, false));
        Task<Guid> OpenTicket(SupportService support, string label, string text) =>
            support.OpenAsync(new(marker + " " + label, "Dúvida de uso", "Normal", text), [], ct);
    }
}
