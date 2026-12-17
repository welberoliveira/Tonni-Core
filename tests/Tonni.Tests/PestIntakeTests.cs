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
    public async Task PestWhatsAppIntakePreservesTheMessageAndItsCommercialOrigin()
    {
        var product = Products.Find("dedetizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var keys = new EphemeralDataProtectionProvider();
        var (intake, commercial, audit) = Services(access);
        var (portal, _, _) = Services(new Access());
        var suffix = Guid.NewGuid().ToString("N");
        var external = "conta/numero/" + suffix;
        var caller = "Contato fictício " + suffix;
        var received = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60);
        var form = await intake.SaveAsync(null, new(Guid.NewGuid(), "Formulário " + suffix, null), ct);
        var key = (await intake.FormAsync(form, ct)).Key;
        var previous = await portal.SubmitAsync(key, new(Guid.NewGuid(), 1, caller, "5531000000000", null, "Galpão", "Inspeção"), ct);
        const string text = "Quero um orçamento para controle de insetos";
        var sender = new PestWhatsAppContact("5531000000000", "BR.10000000000000000001", caller);
        await portal.ReceiveWhatsAppAsync(access.CompanyId, access.BranchId, external, sender, text, received, ct);
        await portal.ReceiveWhatsAppAsync(access.CompanyId, access.BranchId, external, sender with { Profile = "Alteração em reenvio" }, text, received, ct);
        var row = Assert.Single((await intake.InboxAsync(suffix, null, null, 1, ct, PestCommercial.WhatsAppOrigin)).Rows);
        Assert.Equal((caller, "+5531000000000", received, null), (row.Name, row.Phone, row.Created, row.FormId));
        Assert.NotEqual(previous, row.Code);
        Assert.Equal(previous, Assert.Single((await intake.InboxAsync(suffix, null, null, 1, ct, PestCommercial.FormOrigin)).Rows).Code);
        Assert.True(await db.Audit.IgnoreQueryFilters().AnyAsync(log => log.EntityId == row.Id && log.BranchId == access.BranchId
            && log.ActorId == Guid.Empty && log.Action == "dedet.captacao_whatsapp_receber", ct));

        var draft = new PestIntakeAcceptance(1, null, true, "Rua de teste", null, null, null, ContactName: "Cliente fictício " + suffix);
        await Assert.ThrowsAsync<InvalidData>(() => intake.AcceptAsync(row.Id, draft, ct));
        var input = draft with { Site = "Galpão de teste", Demand = "Controle de insetos no galpão" };
        var opportunity = await intake.AcceptAsync(row.Id, input, ct);
        Assert.Equal(opportunity, await intake.AcceptAsync(row.Id, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => intake.AcceptAsync(row.Id, input with { Site = "Outro local" }, ct));
        var view = await commercial.OpportunityAsync(opportunity, ct);
        var lead = view.Record;
        Assert.True(view.Captured);
        Assert.Equal((received, PestCommercial.WhatsAppOrigin, input.Site, input.ContactName, input.Demand, row.Phone),
            (lead.Created, lead.Origin, lead.Site, lead.Contact, lead.Demand, lead.Phone));
        Assert.Equal(text, (await intake.RequestAsync(row.Id, ct)).Demand);
        Assert.Equal(sender.UserId, (await intake.RequestAsync(row.Id, ct)).WhatsAppUserId);
        await Assert.ThrowsAsync<InvalidData>(() => commercial.SaveOpportunityAsync(opportunity,
            new(Guid.NewGuid(), lead.ClientUnitId, lead.Contact, "Telefone", lead.Site, null, lead.Demand, null, lead.Version), ct));
        var report = new PestReports(db, access, audit, product, commercial);
        var today = PestMonitoring.Today;
        var origins = await report.ReadOriginsAsync(new(today.AddDays(-1), today.AddDays(1), false, PestCommercial.WhatsAppOrigin, suffix), 1, false, ct);
        Assert.Equal(1, origins.Totals.Opportunities);

        var siblingUnit = access.Units.First(unit => unit.CompanyId == access.CompanyId && unit.BranchId != access.BranchId);
        var sibling = await SignIn(db, "admin", siblingUnit.CompanyId, siblingUnit.BranchId);
        await portal.ReceiveWhatsAppAsync(sibling.CompanyId, sibling.BranchId, external, sender, text, received, ct);
        var (outside, _, _) = Services(sibling);
        Assert.Empty((await outside.InboxAsync(suffix, PestIntake.All, null, 1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.RequestAsync(row.Id, ct));
        await transaction.RollbackAsync(ct);

        (PestIntake Intake, PestCommercial Commercial, AccessService Audit) Services(Access actor)
        {
            var audit = new AccessService(db, actor);
            var work = new WorkService(db, actor, audit, product);
            var commercial = new PestCommercial(db, actor, audit, product, new(db, actor, audit, product, work), work);
            return (new(db, actor, audit, product, new(db, actor, audit), commercial, keys), commercial, audit);
        }
    }

    [Fact]
    public async Task PestPublicIntakePreservesOriginAndRestrictsReviewToItsBranch()
    {
        var product = Products.Find("dedetizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var keys = new EphemeralDataProtectionProvider();
        var audit = new AccessService(db, access);
        var work = new WorkService(db, access, audit, product);
        var clients = new CompanyService(db, access, audit);
        var commercial = new PestCommercial(db, access, audit, product, new(db, access, audit, product, work), work);
        var intake = new PestIntake(db, access, audit, product, clients, commercial, keys);
        var anonymous = new Access();
        var portal = new PestIntake(db, anonymous, new(db, anonymous), product, clients, commercial, keys);
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var input = new PestIntakeFormInput(Guid.NewGuid(), "Formulário fictício " + stamp, "Descreva o atendimento.");
        var form = await intake.SaveAsync(null, input, ct);
        Assert.Equal(form, await intake.SaveAsync(null, input, ct));
        Assert.Single((await intake.FormsAsync(stamp, false, 1, ct)).Rows);
        var key = Assert.IsType<string>((await intake.FormAsync(form, ct)).Key);
        Assert.Matches("^[a-f0-9]{64}$", key);
        Assert.Equal(1, (await portal.PublicFormAsync(key, ct)).Version);

        var name = "Solicitante fictício " + stamp;
        var site = "Centro, Belo Horizonte " + stamp;
        var post = new PestIntakePost(Guid.NewGuid(), 1, name, null, "cliente@example.test", site, "Inspeção para controle de insetos");
        await Assert.ThrowsAsync<InvalidData>(() => portal.SubmitAsync(key, post with { Email = null }, ct));
        var code = await portal.SubmitAsync(key, post, ct);
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", code);
        Assert.Equal(code, await portal.SubmitAsync(key, post, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.SubmitAsync(key, post with { Demand = "Outra demanda" }, ct));
        var request = Assert.Single((await intake.InboxAsync(code, null, form, 1, ct)).Rows);
        Assert.Equal((1, input.Title, post.Email), ((await intake.RequestAsync(request.Id, ct)).FormVersion, request.Title, request.Email));
        Assert.Empty((await intake.InboxAsync(null, null, form, 2, ct)).Rows);

        await intake.SaveAsync(form, input with { Title = "Formulário revisado " + stamp, Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.SubmitAsync(key, post with { Operation = Guid.NewGuid() }, ct));
        Assert.Equal(code, await portal.SubmitAsync(key, post, ct));
        var customer = await clients.AddClientAsync(new(name, null, "Rua fictícia", "", ""), ct);
        var create = new PestIntakeAcceptance(1, null, true, "Outro endereço", null, null, null);
        await Assert.ThrowsAsync<InvalidData>(() => intake.AcceptAsync(request.Id, create, ct));
        var accept = create with { Client = customer, NewClient = false };
        var accepted = await intake.AcceptAsync(request.Id, accept, ct);
        Assert.Equal(accepted, await intake.AcceptAsync(request.Id, accept, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => intake.AcceptAsync(request.Id, accept with { FollowUp = PestMonitoring.Today }, ct));
        var lead = (await commercial.OpportunityAsync(accepted, ct)).Record;
        Assert.Equal((request.Created, PestCommercial.FormOrigin, post.Demand, customer), (lead.Created, lead.Origin, lead.Demand, lead.ClientUnitId));
        Assert.Equal(request.Id, await intake.SourceAsync(accepted, ct));

        var afterEdit = post with { Operation = Guid.NewGuid(), Version = 2, Name = "Outro cliente fictício " + stamp };
        Assert.NotEqual(code, await portal.SubmitAsync(key, afterEdit, ct));
        var newRequest = Assert.Single((await intake.InboxAsync(null, PestIntake.Pending, form, 1, ct)).Rows);
        var second = await intake.AcceptAsync(newRequest.Id, create, ct);
        Assert.NotEqual(customer, (await commercial.OpportunityAsync(second, ct)).Record.ClientUnitId);
        Assert.Equal(2, (await intake.InboxAsync(null, PestIntake.Accepted, form, 1, ct)).Rows.Count);
        var report = new PestReports(db, access, audit, product, commercial);
        var today = PestMonitoring.Today;
        var origins = await report.ReadOriginsAsync(new(today.AddDays(-1), today.AddDays(1), false, PestCommercial.FormOrigin, stamp), 1, false, ct);
        Assert.Equal(2, origins.Totals.Opportunities);

        await intake.SetLinkAsync(form, 2, true, true, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.PublicFormAsync(key, ct));
        var rotated = Assert.IsType<string>((await intake.FormAsync(form, ct)).Key);
        await portal.SubmitAsync(rotated, post with { Operation = Guid.NewGuid(), Version = 3 }, ct);
        var refused = Assert.Single((await intake.InboxAsync(null, null, form, 1, ct)).Rows);
        await intake.RefuseAsync(refused.Id, 1, "Fora da área de atendimento.", ct);
        await intake.RefuseAsync(refused.Id, 1, "Fora da área de atendimento.", ct);
        Assert.Equal(refused.Id, Assert.Single((await intake.InboxAsync(null, PestIntake.Refused, form, 1, ct)).Rows).Id);
        Assert.Null((await intake.RequestAsync(refused.Id, ct)).Opportunity);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => intake.AcceptAsync(refused.Id, accept, ct));
        await intake.SetLinkAsync(form, 3, false, false, ct);
        Assert.Null((await intake.FormAsync(form, ct)).Key);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.SubmitAsync(rotated, post, ct));
        await intake.SetLinkAsync(form, 4, true, false, ct);
        Assert.NotEqual(rotated, (await intake.FormAsync(form, ct)).Key);
        Assert.Equal(3, (await intake.InboxAsync(null, PestIntake.All, form, 1, ct)).Rows.Count);

        var siblingUnit = access.Units.First(unit => unit.CompanyId == access.CompanyId && unit.BranchId != access.BranchId);
        var sibling = await SignIn(db, "admin", siblingUnit.CompanyId, siblingUnit.BranchId);
        var otherBranch = new PestIntake(db, sibling, new(db, sibling), product, clients, commercial, keys);
        Assert.Empty((await otherBranch.InboxAsync(null, PestIntake.All, form, 1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => otherBranch.RequestAsync(request.Id, ct));
        Assert.Null(await otherBranch.SourceAsync(accepted, ct));
        Assert.True(await db.Audit.IgnoreQueryFilters().AnyAsync(row => row.EntityId == request.Id
            && row.ActorId == Guid.Empty && row.Action == "dedet.captacao_receber", ct));
        await transaction.RollbackAsync(ct);
    }
}
