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
    public async Task SolarMetaVerifiesScopedAssetsAndReportsOnlyLinkedAccounts()
    {
        const string credential = "credencial-meta-ficticia";
        await using var db = Open("energia-solar");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var company = new CompanyService(db, matrix, new(db, matrix));
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var branch = await company.AddBranchAsync("Meta fictícia " + suffix, "Contagem", ct);
        var other = await company.AddBranchAsync("Outro escopo Meta " + suffix, "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        using var graph = new MetaTestHandler(credential);
        using var http = new HttpClient(graph) { BaseAddress = new Uri(SolarMetaClient.OfficialOrigin) };
        var provider = new SolarMetaClient(http, SolarMetaClient.DefaultVersion, "aplicacao-ficticia");
        var protection = new EphemeralDataProtectionProvider();
        SolarMetaConnections Service(Access scope) => new(db, scope, new(db, scope), protection, provider);
        var service = Service(admin);
        Assert.False((await service.ReadAsync(ct)).Connected);
        await Assert.ThrowsAsync<InvalidData>(() => service.ReportAsync(null, null, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.VerifyAsync(new(null, 0), ct));
        var invalid = await Assert.ThrowsAsync<InvalidData>(() => service.VerifyAsync(new("token-ficticio-invalido", 0), ct));
        Assert.DoesNotContain("token-ficticio-invalido", invalid.Message);
        await Assert.ThrowsAsync<InvalidData>(() => service.VerifyAsync(new(credential, 0, "entrada inválida"), ct));

        var preview = await service.VerifyAsync(new(credential, 0, "act_333", "445"), ct);
        Assert.Equal(["111", "222", "333"], preview.Catalog.Accounts.Select(row => row.Id).Order().ToArray());
        Assert.Equal(["444", "445"], preview.Catalog.Pages.Select(row => row.Id).Order().ToArray());
        Assert.DoesNotContain(credential, preview.Ticket);
        Assert.False(preview.Catalog.PartialAccounts);
        Assert.Contains(graph.Requests, row => row.Contains("after=cursor%20%2F%2B", StringComparison.OrdinalIgnoreCase));
        Assert.False(await db.SolarMetaConnections.AnyAsync(row => row.BranchId == branch, ct));
        var input = new SolarMetaConnectInput(preview.Ticket, 0, ["111"], "444", "333", null);
        await Assert.ThrowsAsync<InvalidData>(() => service.ConnectAsync(input with { Accounts = ["999"] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.ConnectAsync(input with { ManualPage = "446" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.ConnectAsync(input with { Accounts = [], Page = null, ManualAccounts = null }, ct));

        var otherAccess = await SignIn(db, "admin", matrix.CompanyId, other);
        var otherService = Service(otherAccess);
        Assert.False((await otherService.ReadAsync(ct)).Connected);
        await Assert.ThrowsAsync<InvalidData>(() => otherService.ConnectAsync(input, ct));
        await SignIn(db, "admin", matrix.CompanyId, branch);

        var connected = await service.ConnectAsync(input, ct);
        Assert.True(connected.Connected);
        Assert.Equal(1, connected.Version);
        Assert.Equal(["111", "333"], connected.Selection.Accounts.Select(row => row.Id).ToArray());
        Assert.Equal("444", connected.Selection.Page?.Id);
        var stored = await db.SolarMetaConnections.AsNoTracking().SingleAsync(row => row.BranchId == branch, ct);
        Assert.DoesNotContain(credential, stored.Credential);
        Assert.DoesNotContain(credential, JsonSerializer.Serialize(connected));
        Assert.DoesNotContain(credential, JsonSerializer.Serialize(stored));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.ConnectAsync(input, ct));

        var day = SolarHandoverSignatures.Today;
        await Assert.ThrowsAsync<InvalidData>(() => service.ReportAsync(null, DateOnly.MinValue, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.ReportAsync(day.AddDays(-93), day, ct));
        var results = await service.ReportAsync(day.AddDays(-4), day, ct);
        Assert.Equal(2, results.Accounts.Length);
        Assert.Equal(1300, results.Accounts[0].Impressions);
        Assert.Equal(75, results.Accounts[0].Clicks);
        Assert.Equal(24.5m, results.Accounts[0].Spend);
        Assert.Equal("BRL", results.Accounts[0].Currency);
        Assert.Equal(0, results.Accounts[1].Impressions);
        Assert.NotNull((await service.VerifyAsync(new(null, 1), ct)).Ticket);

        var membership = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == branch
            && row.AccountId == admin.User.Id, ct);
        membership.Role = Roles.Technician;
        membership.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);
        var technician = await SignIn(db, "admin", matrix.CompanyId, branch);
        var restricted = Service(technician);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.ReadAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.DisconnectAsync(1, ct));
        var technicalReport = await restricted.ReportAsync(day.AddDays(-1), day, ct);
        Assert.All(technicalReport.Accounts, row => { Assert.Null(row.Spend); Assert.Null(row.Currency); });
        Assert.DoesNotContain("spend", graph.Requests.Last());
        membership.Role = Roles.Administrator;
        await db.SaveChangesAsync(ct);
        var restored = await SignIn(db, "admin", matrix.CompanyId, branch);
        var restoredService = Service(restored);
        var disconnected = await restoredService.DisconnectAsync(1, ct);
        Assert.False(disconnected.Connected);
        Assert.Equal(2, disconnected.Version);
        Assert.Null((await db.SolarMetaConnections.AsNoTracking().SingleAsync(row => row.BranchId == branch, ct)).Credential);
        await Assert.ThrowsAsync<InvalidData>(() => restoredService.ReportAsync(null, null, ct));
        Assert.True(await db.Audit.AsNoTracking().AnyAsync(row => row.BranchId == branch && row.Action == "solar.meta_desconectar", ct));
        await transaction.RollbackAsync(ct);
    }

    private sealed class MetaTestHandler(string credential) : HttpMessageHandler
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            var uri = request.RequestUri!;
            Assert.Equal("graph.facebook.com", uri.Host);
            Assert.DoesNotContain(credential, uri.AbsoluteUri);
            Assert.Contains("appsecret_proof=", uri.Query);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Requests.Enqueue(uri.PathAndQuery);
            if (request.Headers.Authorization?.Parameter != credential)
                return Json("{\"error\":{\"code\":190,\"message\":\"token-ficticio-invalido\"}}", HttpStatusCode.BadRequest);

            return uri.AbsolutePath.Split('/', 3)[2] switch
            {
                "me" => Json("""{"id":"701"}"""),
                "me/adaccounts" when uri.Query.Contains("&after=", StringComparison.Ordinal) =>
                    Json("""{"data":[{"id":"act_222","name":"Segunda conta fictícia"}]}"""),
                "me/adaccounts" =>
                    Json("""{"data":[{"id":"act_111","account_id":"111","name":"Primeira conta fictícia"}],"paging":{"next":"https://example.invalid/nao-seguir","cursors":{"after":"cursor /+"}}}"""),
                "me/accounts" => Json("""{"data":[{"id":"444","name":"Página fictícia"}]}"""),
                "act_333" => Json("""{"id":"act_333","name":"Conta manual fictícia"}"""),
                "445" => Json("""{"id":"445","name":"Página manual fictícia","access_token":"codigo-descartado-ficticio"}"""),
                "446" => Json("""{"id":"446","name":"Página pública fictícia"}"""),
                "act_111/insights" => Json("""{"data":[{"impressions":"1300","clicks":75,"spend":"24.50","account_currency":"BRL"}]}"""),
                "act_333/insights" => Json("""{"data":[]}"""),
                _ => Json("""{"error":{"code":100}}""", HttpStatusCode.BadRequest)
            };
        }

        private static Task<HttpResponseMessage> Json(string content, HttpStatusCode status = HttpStatusCode.OK) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(content, Encoding.UTF8, "application/json") });
    }
}
