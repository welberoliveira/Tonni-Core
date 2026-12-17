using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [ClimateFeedbackFact]
    public async Task ClimateFeedbackFollowsOrderClosureDeliveryWindowAndSinglePublicReply()
    {
        var product = Products.Find("climatizacao")!;
        var connection = Environment.GetEnvironmentVariable(ClimateFeedbackFactAttribute.Database)!;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(
            new DbContextOptionsBuilder<TonniDb>(), connection).Options, product);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var protection = new EphemeralDataProtectionProvider();
        var clock = new FeedbackTestClock(DateTimeOffset.UtcNow);
        var admin = await SignIn(db, "admin");
        var channels = new ClimateFeedbackChannels(true, _ => new(new Uri("http://127.0.0.1"), "teste"));
        ClimateFeedback As(Access who) => new(db, who, new(db, who), product, protection, channels, clock);
        var feedback = As(admin);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var name = "Cliente avaliação " + stamp;
        var today = ClimateAgenda.LocalDay(clock.Now);
        var iso = today.ToString("yyyy-MM-dd");
        var (client, equipment) = await PrepareAsync(admin, name, "filial1@example.invalid");
        var disabled = await CompleteAsync(admin, client, equipment);
        Assert.False(await db.ClimateFeedbackInvitations.AnyAsync(row => row.OrderId == disabled, ct));
        var policy = await feedback.PolicyAsync(ct);
        Assert.False(policy.Enabled);
        await feedback.SavePolicyAsync(true, true, policy.Version, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => feedback.SavePolicyAsync(false, false, policy.Version, ct));
        await new ClientDirectory(db, admin, new(db, admin)).SaveContactAsync(null,
            new(client, "Contato fictício", null, null, "31 99999-0000", ClientDirectory.WhatsApp), ct);

        var order = await CompleteAsync(admin, client, equipment);
        var first = await db.ClimateFeedbackInvitations.SingleAsync(row => row.OrderId == order, ct);
        var closed = await db.Orders.Where(row => row.Id == order).Select(row => row.Closed).SingleAsync(ct);
        Assert.InRange((first.DueAt - closed!.Value.AddHours(24)).Duration().TotalMilliseconds, 0, 0.001);
        var email = await JobAsync(first.EmailJobId);
        var wa = await JobAsync(first.WhatsAppJobId!.Value);
        var outgoing = new List<ClimateFeedbackOutgoing>();
        clock.Now = first.DueAt.AddSeconds(-1);
        Assert.Null(await SendAsync(email));
        Assert.Empty(outgoing);
        clock.Now = first.DueAt;
        await Assert.ThrowsAsync<IOException>(() => feedback.DeliverAsync(email, "http://127.0.0.1", true,
            (_, _) => Task.FromException(new IOException("Entrega simulada indisponível.")), ct));
        Assert.Equal("pendente", first.EmailStatus);
        Assert.Equal(first.Id, await SendAsync(email));
        Assert.Equal(first.Id, await SendAsync(wa));
        Assert.Equal(first.Id, await SendAsync(email));
        Assert.Equal(["filial1@example.invalid", "5531999990000"], outgoing.Select(row => row.Destination));
        var code = outgoing[0].Message.Split("#acesso=")[1];
        Assert.Equal(code, outgoing[1].Message.Split("#acesso=")[1]);
        Assert.DoesNotContain(code, email.Payload);
        Assert.DoesNotContain(code, first.SecretHash);
        await Assert.ThrowsAsync<MissingRecord>(() => feedback.OpenAsync(new string('a', 64), ct));
        var visitor = As(new Access());
        Assert.False((await visitor.OpenAsync(code, ct)).Answered);
        await Assert.ThrowsAsync<InvalidData>(() => visitor.AnswerAsync(code, 6, null, ct));
        await Assert.ThrowsAsync<InvalidData>(() => visitor.AnswerAsync(code, 4, new string('a', 1001), ct));
        await visitor.AnswerAsync(code, 5, " Atendimento pontual. ", ct);
        await visitor.AnswerAsync(code, 1, "Segunda tentativa.", ct);
        var report = await feedback.ReportAsync(true, 1, ct);
        Assert.Equal(5, Assert.Single(report.Rows, row => row.Order == order).Rating);
        Assert.Equal("Atendimento pontual.", Assert.Single(report.Rows, row => row.Order == order).Comment);
        Assert.Single(await db.Audit.Where(row => row.EntityId == first.Id && row.Action == "clima.avaliacao_responder").ToListAsync(ct));

        var other = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Administrator);
        var branch = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var branchService = As(branch);
        Assert.DoesNotContain((await branchService.ReportAsync(false, 1, ct)).Rows, row => row.Order == order);
        var (sameClient, otherEquipment) = await PrepareAsync(branch, name, "filial2@example.invalid");
        var otherPolicy = await branchService.PolicyAsync(ct);
        await branchService.SavePolicyAsync(true, false, otherPolicy.Version, ct);
        var secondOrder = await CompleteAsync(branch, sameClient, otherEquipment);
        var second = await db.ClimateFeedbackInvitations.SingleAsync(row => row.OrderId == secondOrder, ct);
        Assert.Equal(first.ClientId, second.ClientId);
        clock.Now = first.DueAt.AddDays(1);
        Assert.Null(await SendAsync(await JobAsync(second.EmailJobId)));
        Assert.Equal("limite_semanal", second.EmailStatus);
        Assert.Equal(2, outgoing.Count);

        var thirdOrder = await CompleteAsync(branch, sameClient, otherEquipment);
        var third = await db.ClimateFeedbackInvitations.SingleAsync(row => row.OrderId == thirdOrder, ct);
        clock.Now = first.DueAt.AddDays(7);
        Assert.Equal(third.Id, await SendAsync(await JobAsync(third.EmailJobId)));
        Assert.Equal("filial2@example.invalid", outgoing[^1].Destination);
        var cancelledOrder = await CompleteAsync(branch, sameClient, otherEquipment);
        var cancelled = await db.ClimateFeedbackInvitations.SingleAsync(row => row.OrderId == cancelledOrder, ct);
        await branchService.SavePolicyAsync(false, false, (await branchService.PolicyAsync(ct)).Version, ct);
        Assert.Null(await SendAsync(await JobAsync(cancelled.EmailJobId)));
        Assert.Equal("desativado", cancelled.EmailStatus);
        clock.Now = first.ExpiresAt;
        await Assert.ThrowsAsync<MissingRecord>(() => visitor.OpenAsync(code, ct));
        await transaction.RollbackAsync(ct);

        Task<QueuedJob> JobAsync(Guid key) => db.Jobs.SingleAsync(item => item.Id == key, ct);

        async Task<Guid?> SendAsync(QueuedJob job)
        {
            var result = await feedback.DeliverAsync(job, "http://127.0.0.1", true, (message, _) =>
            {
                outgoing.Add(message);
                return Task.CompletedTask;
            }, ct);
            await db.SaveChangesAsync(ct);
            return result;
        }

        async Task<(Guid Client, Guid Equipment)> PrepareAsync(Access actor, string clientName, string address)
        {
            var audit = new AccessService(db, actor);
            var company = new CompanyService(db, actor, audit);
            var assets = new ClimateAssets(db, actor, audit, product);
            var clientId = await company.AddClientAsync(new(clientName, null, "Endereço fictício", "", address), ct);
            var place = await assets.SaveAsync("locais", null, new() { ParentId = clientId, Name = "Local fictício", Address = "Rua Teste, 1" }, ct);
            var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala fictícia", Kind = "Escritório" }, ct);
            var model = await assets.SaveAsync("modelos-equipamentos", null,
                new() { Name = "Modelo " + stamp, Manufacturer = "Fabricante fictício", Kind = "Split", Capacity = 12000 }, ct);
            var id = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model, Code = "QA" + stamp,
                Serial = "Série " + stamp, Capacity = 12000 }, ct);
            return (clientId, id);
        }

        async Task<Guid> CompleteAsync(Access actor, Guid clientId, Guid equipmentId)
        {
            var work = new WorkService(db, actor, new(db, actor), product, climateFeedback: As(actor));
            var orderId = await work.CreateAsync(new("Avaliação " + stamp, clientId, actor.User.Id, today, equipmentId), ct);
            foreach (var (stage, values) in new (string Stage, Dictionary<string, string?> Values)[]
            {
                ("locais", []), ("equipamentos", []), ("contratos", new() { ["contrato"] = "Avulso", ["frequencia"] = "30" }),
                ("pmoc", new() { ["responsavel"] = "Técnico fictício", ["atividade"] = "Limpeza", ["revisao"] = iso }),
                ("agenda", new() { ["visita"] = iso, ["janela"] = "Manhã" }),
                ("ordens", new() { ["servico"] = "Limpeza", ["temperatura"] = "21" }),
                ("historico", new() { ["conclusao"] = "Concluída" }), ("recebimentos", new() { ["valor"] = "0", ["vencimento"] = iso })
            })
            {
                var state = await work.GetAsync(orderId, false, ct);
                var action = new WorkAction(Guid.NewGuid(), state.Order.Version, stage, values);
                var result = await work.AdvanceAsync(orderId, action, false, ct);
                if (stage == "recebimentos")
                {
                    Assert.True(result.Completed);
                    Assert.True((await work.AdvanceAsync(orderId, action, false, ct)).Repeated);
                }
                else Assert.False(await db.ClimateFeedbackInvitations.AnyAsync(row => row.OrderId == orderId, ct));
            }
            return orderId;
        }
    }

    private sealed class FeedbackTestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}

public sealed class ClimateFeedbackFactAttribute : FactAttribute
{
    public const string Database = "TONNI_TEST_COLLECTION_DATABASE";

    public ClimateFeedbackFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Database)))
            Skip = "Configure a conexão MySQL que exercita a aplicação e o worker na mesma transação de teste.";
    }
}
