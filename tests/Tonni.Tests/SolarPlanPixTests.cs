using System.Data;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Tonni.Worker;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [SolarCompanyExportFact]
    public async Task SolarPlanPixConfirmsOnlyAnUnambiguousReceiptAndKeepsOtherCasesInReview()
    {
        var connection = Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!;
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(), connection).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, Products.Find("energia-solar")!);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var account = (await SignIn(db, "admin")).User.Id;
        var clock = new ReconciliationTestClock(new(2026, 12, 4, 16, 0, 0, TimeSpan.Zero));
        var protection = new EphemeralDataProtectionProvider();
        var billing = new SolarPlanAdministration(db, clock);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var offer = await billing.ConfigureAsync(new("pix-teste-" + tag, "Plano fictício", "Pix em homologação local.", [],
            100, true, 0, [SolarPlanModules.Radar]), ct);
        var request = new SolarPlanRequest(Guid.Empty, offer.Code, offer.Version);

        var settled = await Invoice("Exato");
        var amount = await Invoice("Valor");
        var key = await Invoice("Chave");
        var duplicated = await Invoice("Duplicado");
        var refunded = await Invoice("Devolução");
        var canceled = await Invoice("Cancelado");
        var early = await Invoice("Anterior à emissão");
        var absent = await Invoice("Sem recebimento");
        DbScope.Context(db, canceled.Company, [canceled.Branch], null);
        await canceled.Portal.CancelInvoiceAsync(canceled.Id, 1, ct);
        clock.Current = clock.Current.AddMinutes(5);
        var moment = clock.Current.AddMinutes(-1);
        var statement = new TestPixStatement();
        statement.Add(settled.Code, Receipt(settled.Code));
        statement.Add(amount.Code, Receipt(amount.Code) with { Amount = 90 });
        statement.Add(key.Code, Receipt(key.Code) with { Key = "outro@example.invalid" });
        statement.Add(duplicated.Code, Receipt(duplicated.Code), Receipt(duplicated.Code));
        statement.Add(refunded.Code, Receipt(refunded.Code) with { HasRefund = true });
        statement.Add(canceled.Code, Receipt(canceled.Code));
        statement.Add(early.Code, Receipt(early.Code) with { ReceivedAt = moment.AddHours(-2) });
        statement.Add(absent.Code, Receipt(early.Code));
        var reconciliation = new SolarPlanPix(db, protection, clock);
        var batch = await reconciliation.ReconcileAsync(statement, ct);
        Assert.Equal(1, batch.Confirmed);
        Assert.Equal(6, batch.Reviews);
        Assert.Equal(0, (await reconciliation.ReconcileAsync(statement, ct)).Confirmed);

        DbScope.Context(db, settled.Company, [settled.Branch], null);
        var success = await settled.Portal.InvoiceAsync(settled.Id, ct);
        Assert.Equal("Em vigor", success.Invoice.Status);
        Assert.Equal(moment, success.PixReceivedAt);
        Assert.Null(success.PixPayload);
        var viewCurrent = await settled.Portal.ReadAsync(1, ct);
        Assert.Equal(settled.Id, viewCurrent.Active?.Id);
        Assert.Equal(100m, viewCurrent.Active?.Amount);
        Assert.Equal(1, await db.Audit.IgnoreQueryFilters().CountAsync(row => row.CompanyId == settled.Company && row.EntityId == settled.Id
            && row.Action == "solar.assinatura_pix_confirmar", ct));

        DbScope.Context(db, amount.Company, [amount.Branch], null);
        var needsReview = await amount.Portal.InvoiceAsync(amount.Id, ct);
        Assert.Equal(SolarPlanPix.ReviewStatus, needsReview.Invoice.Status);
        Assert.Null(needsReview.PixPayload);
        Assert.False(needsReview.Invoice.MayCancelInvoice);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => amount.Portal.CancelInvoiceAsync(amount.Id, needsReview.Invoice.Version, ct));
        var review = Assert.Single(await billing.PixReviewsAsync(amount.Company, ct));
        Assert.Equal("Valor recebido diferente do valor da fatura", review.Reason);
        Assert.True(await billing.CancelPixReviewAsync(amount.Company, amount.Id, review.Version, "Operador de teste", ct));
        Assert.True(Assert.Single(await billing.PixReviewsAsync(amount.Company, ct)).Cancelled);

        DbScope.Context(db, absent.Company, [absent.Branch], null);
        Assert.Equal("Aguardando pagamento", (await absent.Portal.InvoiceAsync(absent.Id, ct)).Invoice.Status);
        Assert.Null((await absent.Portal.ReadAsync(1, ct)).Active);
        Assert.NotNull((await db.SolarPlanInvoices.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.Id == absent.Id, ct)).PixCheckedAt);

        clock.Current = clock.Current.AddMinutes(11);
        statement.Add(absent.Code, Receipt(absent.Code) with
        {
            EndToEndId = success.PaymentReference
        });
        Assert.Equal(1, (await reconciliation.ReconcileAsync(statement, ct)).Reviews);
        DbScope.Context(db, absent.Company, [absent.Branch], null);
        Assert.Equal(SolarPlanPix.ReviewStatus, (await absent.Portal.InvoiceAsync(absent.Id, ct)).Invoice.Status);
        Assert.Null((await absent.Portal.ReadAsync(1, ct)).Active);
        await transaction.RollbackAsync(ct);

        async Task<(Guid Company, Guid Branch, Guid Id, string Code, SolarPlanPortal Portal)> Invoice(string name)
        {
            var company = new Company { Name = "Pix de teste " + name };
            var branch = new Branch { CompanyId = company.Id, Name = "Matriz de teste", Headquarters = true };
            db.AddRange(company, branch, new Membership { CompanyId = company.Id, BranchId = branch.Id,
                AccountId = account, Role = Roles.Administrator, Permissions = Permission.Standard });
            await db.SaveChangesAsync(ct);
            var access = await SignIn(db, "admin", company.Id, branch.Id);
            var portal = new SolarPlanPortal(db, access, new(db, access), protection, clock,
                new("EMAIL", "financeiro@example.invalid", "Financeiro de teste", "Belo Horizonte"));
            var id = await portal.RequestAsync(request with { OperationId = Guid.NewGuid() }, ct);
            var txid = await db.SolarPlanInvoices.Where(row => row.Id == id).Select(row => row.PixTransactionId).SingleAsync(ct);
            Assert.Equal(25, txid!.Length);
            Assert.Contains(txid, (await portal.InvoiceAsync(id, ct)).PixPayload);
            return (company.Id, branch.Id, id, txid, portal);
        }

        SolarPixReceipt Receipt(string txid) => new(txid, "E12345678202612041234" + Guid.NewGuid().ToString("N")[..11],
            "financeiro@example.invalid", 100, moment, false);
    }

    [Fact]
    public async Task EfiPixReaderUsesOAuthAndReadsAllPagesBeforeTreatingAReceiptAsUnique()
    {
        var clock = new ReconciliationTestClock(new(2026, 12, 4, 16, 0, 0, TimeSpan.Zero));
        const string txid = "FS1234567890ABCDEFABCDEF0";
        var requests = 0;
        var handler = new PixHandler(async (request, ct) =>
        {
            requests++;
            var uri = request.RequestUri!;
            if (requests == 1)
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal("/oauth/token", uri.AbsolutePath);
                Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
                Assert.Contains("client_credentials", await request.Content!.ReadAsStringAsync(ct));
                return Reply(new { access_token = "token-ficticio", token_type = "Bearer", expires_in = 600 });
            }

            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/v2/pix", uri.AbsolutePath);
            if (requests == 4) return Reply(new { parametros = new { paginacao = new { paginaAtual = 1, quantidadeDePaginas = 1 } }, pix = Array.Empty<object>() });
            Assert.Contains("txid=" + txid, uri.Query);
            Assert.Contains("paginacao.paginaAtual=" + (requests - 2), uri.Query);
            Assert.Equal("token-ficticio", request.Headers.Authorization?.Parameter);
            return Reply(new
            {
                parametros = new { paginacao = new { paginaAtual = requests - 2, quantidadeDePaginas = 2 } },
                pix = new[]
                {
                    new { txid, endToEndId = "E12345678202612041234" + requests.ToString("D11"), chave = "financeiro@example.invalid",
                        valor = "32.00", horario = clock.Current.AddMinutes(-1), devolucoes = requests == 3 ? new[] { new { status = "DEVOLVIDO" } } : [] }
                }
            });
        });
        using var reader = new EfiSolarPixStatement(new HttpClient(handler) { BaseAddress = new("https://pix.test.invalid") },
            "cliente-ficticio", "segredo-ficticio", clock);
        var result = await reader.FindAsync(txid, clock.Current.AddDays(-1), clock.Current, CancellationToken.None);
        Assert.Equal(3, requests);
        Assert.Equal(2, result.Count);
        Assert.Equal(32m, result[0].Amount);
        Assert.False(result[0].HasRefund);
        Assert.True(result[1].HasRefund);
        await Assert.ThrowsAsync<ExternalUnavailable>(() => reader.FindAsync(txid, clock.Current.AddDays(-1), clock.Current, CancellationToken.None));

        static HttpResponseMessage Reply<T>(T data) => new(HttpStatusCode.OK) { Content = JsonContent.Create(data) };
    }

    private sealed class ReconciliationTestClock(DateTimeOffset current) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = current;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    private sealed class TestPixStatement : ISolarPixStatement
    {
        private readonly Dictionary<string, SolarPixReceipt[]> receipts = new(StringComparer.Ordinal);
        internal void Add(string code, params SolarPixReceipt[] values) => receipts[code] = values;
        public Task<IReadOnlyList<SolarPixReceipt>> FindAsync(string transactionId, DateTimeOffset from, DateTimeOffset through, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<SolarPixReceipt>>(receipts.GetValueOrDefault(transactionId) ?? []);
    }

    private sealed class PixHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }
}
