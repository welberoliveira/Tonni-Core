using System.Data;
using System.Net;
using System.Text;
using System.Text.Json;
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
    public async Task SolarMetaPageLeadsImportOnceAndFeedTheSolarOrder()
    {
        var ct = CancellationToken.None;
        var product = Products.Find("energia-solar")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var matrix = await SignIn(db, "admin");
        var stamp = Guid.NewGuid().ToString("N")[..6];
        var administration = new CompanyService(db, matrix, new(db, matrix));
        var localBranch = await administration.AddBranchAsync("Contato fictício " + stamp, "Belo Horizonte", ct);
        var otherBranch = await administration.AddBranchAsync("Outro escopo fictício " + stamp, "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, localBranch);
        var audit = new AccessService(db, admin);
        var companies = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var sales = new SolarSales(db, admin, audit, product, work, companies, new FileVerification(null, 3310, false));
        using var handler = new MetaPageHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri(SolarMetaClient.OfficialOrigin) };
        var graph = new SolarMetaClient(http, SolarMetaClient.DefaultVersion);
        var protection = new EphemeralDataProtectionProvider();
        SolarMetaConnections For(Access access) => new(db, access, new(db, access), protection, graph);
        var service = For(admin);
        await Assert.ThrowsAsync<InvalidData>(() => service.PublicationsAsync(null, ct));

        var connection = await service.VerifyAsync(new("ficticia-meta-conexao", 0), ct);
        await service.ConnectAsync(new(connection.Ticket, 0, [], "444", null, null), ct);
        var posts = await service.PublicationsAsync(null, ct);
        Assert.Equal("Página Solar fictícia", posts.Page.Name);
        Assert.Equal("Demonstração fotovoltaica", posts.Rows[0].Text);
        Assert.Equal("https://www.facebook.com/pagina/posts/111", posts.Rows[0].Link);
        Assert.Null(posts.Rows[1].Link);
        Assert.DoesNotContain("cursor-ficticio-publicacoes", posts.Next);
        Assert.Equal("Segunda publicação", Assert.Single((await service.PublicationsAsync(posts.Next, ct)).Rows).Text);
        await Assert.ThrowsAsync<InvalidData>(() => service.PublicationsAsync("cursor-ficticio-publicacoes", ct));

        var form = Assert.Single((await service.FormsAsync(null, ct)).Rows);
        Assert.Equal("Projeto no telhado", form.Name);
        await Assert.ThrowsAsync<InvalidData>(() => service.PreviewLeadsAsync("555", null, ct));
        var preview = await service.PreviewLeadsAsync(form.Ticket, null, ct);
        Assert.Equal(2, preview.Rows.Length);
        Assert.DoesNotContain("dado-extra-privado", JsonSerializer.Serialize(preview));
        var prospect = Assert.Single(preview.Rows, row => row.Name == "Pessoa fictícia");
        var contactTicket = Assert.IsType<string>(prospect.Ticket);
        Assert.DoesNotContain("contato@example.invalid", contactTicket);
        Assert.Equal("contato@example.invalid", prospect.Email);
        Assert.Equal("+55 31 90000-0000", prospect.Phone);

        var outside = await SignIn(db, "admin", matrix.CompanyId, otherBranch);
        var other = For(outside);
        Assert.Empty((await other.ListInboxAsync(null, "todos", 1, ct)).Rows);
        var otherConnection = await other.VerifyAsync(new("ficticia-meta-conexao", 0), ct);
        await other.ConnectAsync(new(otherConnection.Ticket, 0, [], "444", null, null), ct);
        await Assert.ThrowsAsync<InvalidData>(() => other.ImportAsync(new([contactTicket]), ct));
        await Assert.ThrowsAsync<InvalidData>(() => other.PreviewLeadsAsync(form.Ticket, null, ct));
        await SignIn(db, "admin", matrix.CompanyId, localBranch);

        var stored = Assert.Single(await service.ImportAsync(new([contactTicket, contactTicket]), ct));
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", stored.Code);
        Assert.Equal(stored, Assert.Single(await service.ImportAsync(new([contactTicket]), ct)));
        Assert.Equal(stored.Id, Assert.Single((await service.ListInboxAsync(stored.Code.ToLowerInvariant(), null, 1, ct)).Rows).Id);
        var saved = await db.SolarMetaLeads.AsNoTracking().SingleAsync(row => row.Id == stored.Id, ct);
        Assert.DoesNotContain("contato@example.invalid", saved.Contact);
        Assert.DoesNotContain("+55 31 90000-0000", saved.Contact);
        var secondPreview = await service.PreviewLeadsAsync(form.Ticket, null, ct);
        Assert.Equal(stored.Code, Assert.Single(secondPreview.Rows, row => row.Name == prospect.Name).ExistingCode);
        Assert.Null(Assert.Single(secondPreview.Rows, row => row.Name == prospect.Name).Ticket);

        var client = await companies.AddClientAsync(new("Cliente comercial " + stamp, null, "Rua fictícia, 15", "", ""), ct);
        var site = await sales.SaveUnitAsync(null, new(Guid.NewGuid(), client, "META-" + stamp, "Unidade fictícia", "Distribuidora fictícia",
            "Rua fictícia, 15", "Belo Horizonte", "MG", "Residencial"), null, ct);
        var detail = await service.ReadLeadAsync(stored.Id, ct);
        var input = new SolarOpportunityInput(Guid.Empty, site, detail.Record.Name, "Outro", detail.OpportunityContact,
            "Orçamento fictício", admin.User.Id, null, null);
        await service.SetLeadArchivedAsync(stored.Id, detail.Version, true, ct);
        var archived = await service.ReadLeadAsync(stored.Id, ct);
        Assert.Equal("Arquivado", archived.Record.Status);
        await Assert.ThrowsAsync<InvalidData>(() => service.ConvertLeadAsync(stored.Id, archived.Version, input, sales, ct));
        await service.SetLeadArchivedAsync(stored.Id, archived.Version, false, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.ConvertLeadAsync(stored.Id, detail.Version, input, sales, ct));
        var current = await service.ReadLeadAsync(stored.Id, ct);
        var opportunity = await service.ConvertLeadAsync(stored.Id, current.Version, input, sales, ct);
        Assert.Equal(opportunity, await service.ConvertLeadAsync(stored.Id, current.Version, input, sales, ct));
        var converted = await sales.ReadOpportunityAsync(opportunity, ct);
        Assert.Equal(SolarEngineering.Campaign, converted.Origin);
        Assert.Equal(site, converted.Unit);
        Assert.Contains(detail.Email!, converted.Contact);
        Assert.Equal(opportunity, (await service.ReadLeadAsync(stored.Id, ct)).Record.Opportunity);
        Assert.Equal("Encaminhado", Assert.Single((await service.ListInboxAsync(null, "encaminhados", 1, ct)).Rows).Status);
        var order = await sales.OpenWorkAsync(opportunity, converted.Version, null, null, ct);
        Assert.Equal(order, (await sales.ReadOpportunityAsync(opportunity, ct)).Order);
        Assert.Equal(1, await db.Audit.CountAsync(row => row.EntityId == stored.Id && row.Action == "solar.meta_contato_importar", ct));
        Assert.Equal(1, await db.Audit.CountAsync(row => row.EntityId == stored.Id && row.Action == "solar.meta_contato_encaminhar", ct));
        await service.DisconnectAsync(1, ct);
        await Assert.ThrowsAsync<InvalidData>(() => service.ImportAsync(new([contactTicket]), ct));
        Assert.Equal(opportunity, (await service.ReadLeadAsync(stored.Id, ct)).Record.Opportunity);

        var member = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == localBranch
            && row.AccountId == admin.User.Id, ct);
        member.Role = Roles.Technician;
        await db.SaveChangesAsync(ct);
        var technician = await SignIn(db, "admin", matrix.CompanyId, localBranch);
        await Assert.ThrowsAsync<AccessDenied>(() => For(technician).ReadLeadAsync(stored.Id, ct));
        await transaction.RollbackAsync(ct);
    }

    private sealed class MetaPageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!;
            Assert.Equal("graph.facebook.com", url.Host);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.False(url.Query.Contains("access_token=", StringComparison.Ordinal));
            var relative = url.AbsolutePath.Split('/', 3)[2];
            Assert.Equal(relative is "444/published_posts" or "444/leadgen_forms" or "555/leads"
                ? "ficticia-meta-pagina" : "ficticia-meta-conexao", request.Headers.Authorization?.Parameter);
            var content = relative switch
            {
                "me" => """{"id":"700"}""",
                "me/adaccounts" => """{"data":[]}""",
                "me/accounts" => """{"data":[{"id":"444","name":"Página Solar fictícia"}]}""",
                "444" => """{"id":"444","access_token":"ficticia-meta-pagina"}""",
                "444/published_posts" when url.Query.Contains("after=", StringComparison.Ordinal) =>
                    """{"data":[{"created_time":"2026-12-02T08:00:00+0000","message":"Segunda publicação"}]}""",
                "444/published_posts" =>
                    """{"data":[{"created_time":"2026-12-04T08:00:00+0000","message":"Demonstração fotovoltaica","permalink_url":"https://www.facebook.com/pagina/posts/111"},{"created_time":"2026-12-03T08:00:00+0000","permalink_url":"https://example.invalid/fora"}],"paging":{"next":"https://example.invalid/ignorar","cursors":{"after":"cursor-ficticio-publicacoes"}}}""",
                "444/leadgen_forms" => """{"data":[{"id":"555","name":"Projeto no telhado"}]}""",
                "555/leads" =>
                    """
                    {"data":[
                    {"id":"666","form_id":"555","created_time":"2026-12-04T09:00:00+0000","field_data":[
                        {"name":"full_name","values":["Pessoa fictícia"]},{"name":"email","values":["contato@example.invalid"]},
                        {"name":"phone_number","values":["+55 31 90000-0000"]},{"name":"document","values":["dado-extra-privado"]}]},
                    {"id":"667","form_id":"555","created_time":"2026-12-04T08:00:00+0000","field_data":[{"name":"first_name","values":["Outro"]},{"name":"last_name","values":["Contato"]}]},
                    {"id":"668","form_id":"556","created_time":"2026-12-04T08:00:00+0000","field_data":[{"name":"full_name","values":["Fora do formulário"]}]}]}
                    """,
                _ => throw new InvalidOperationException("Rota inesperada na simulação.")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content, Encoding.UTF8, "application/json") });
        }
    }
}
