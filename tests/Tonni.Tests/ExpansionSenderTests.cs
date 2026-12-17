using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private sealed class SenderTestDns : ISenderDns
    {
        public bool Configured { get; set; } = true;
        public bool CanSend { get; set; } = true;
        public string? Host { get; set; }
        public string? Txt { get; set; }
        public Task<bool> MatchesAsync(string name,string expected,CancellationToken ct) =>
            Configured ? Task.FromResult(name == Host && expected == Txt) : throw new InvalidData("Indisponível");
    }

    private static async Task<SenderPanel> ConfirmSender(ExpansionDirectory d, SenderTestDns dns)
    {
        var initial = await d.SenderAsync(null, dns, ExpansionCt);
        var form = ExpansionValues(("email", "contato@" + Fresh() + ".test")) with { Version = initial.Version };
        await d.ChangeSenderAsync("salvar", null, form, dns, ExpansionCt);
        var pending = await d.SenderAsync(null, dns, ExpansionCt);
        Assert.Equal(SenderDomain.Pending, pending.State);
        dns.Host = pending.Host;
        dns.Txt = pending.Record;
        await d.ChangeSenderAsync("verificar", null, ExpansionValues() with { Version = pending.Version }, dns, ExpansionCt);
        var active = await d.SenderAsync(null, dns, ExpansionCt);
        Assert.Equal(SenderDomain.Active, active.State);
        return active;
    }

    private static ExpansionInput SendForm(SenderPanel panel) => ExpansionValues(
        ("confirmar","sim"), ("cliente",panel.Preview?.ClientVersion.ToString() ?? ""),
        ("documento",panel.Preview?.Version.ToString() ?? "")) with { Version = panel.Version };

    private static async Task<QueuedJob> PendingMail(TonniDb db, string proof)
    {
        var hash = AccessService.Hash(proof);
        return await db.Jobs.SingleAsync(j => j.Kind == SenderDomain.Job && j.Payload.Contains(hash), ExpansionCt);
    }

    [Fact]
    public async Task ExpansionSenderRejectsWrongRecordAndUnavailableResolverAndInvalidatesOldProof()
    {
        await using var db = Open("advocacia");
        await using var tx = await db.Database.BeginTransactionAsync();
        var d = await Expanded(db,"advocacia");
        var dns = new SenderTestDns();
        foreach (var address in new[] { "Nome <eu@exemplo.test>", "a@localhost", "a@127.0.0.1", "x@servidor.test\r\nBcc: outra@empresa.test" })
            Assert.Throws<InvalidData>(() => SenderDomain.Address(address));
        var active = await ConfirmSender(d,dns);
        Assert.Equal("_tonni." + active.Email.Split('@')[1], active.Host);
        dns.Configured = false;
        var check = ExpansionValues() with { Version = active.Version };
        await Assert.ThrowsAsync<InvalidData>(() => d.ChangeSenderAsync("verificar",null,check,dns,ExpansionCt));
        Assert.Equal(active.Version, (await d.SenderAsync(null,dns,ExpansionCt)).Version);
        dns.Configured = true;
        dns.Txt = "incorreto";
        await d.ChangeSenderAsync("verificar",null,check,dns,ExpansionCt);
        var pending = await d.SenderAsync(null,dns,ExpansionCt);
        Assert.Equal(SenderDomain.Pending,pending.State);
        await Assert.ThrowsAsync<InvalidData>(() => d.ChangeSenderAsync("teste",null,SendForm(pending),dns,ExpansionCt));
        await d.ChangeSenderAsync("desativar",null,ExpansionValues() with {Version=pending.Version},dns,ExpansionCt);
        var disabled = await d.SenderAsync(null,dns,ExpansionCt);
        Assert.Empty(disabled.Record);
        await d.ChangeSenderAsync("salvar",null,ExpansionValues(("email",active.Email)) with {Version=disabled.Version},dns,ExpansionCt);
        Assert.NotEqual(active.Record,(await d.SenderAsync(null,dns,ExpansionCt)).Record);
    }

    [Fact]
    public async Task ExpansionSenderRequiresCompanyManagerAndIsolatesBranches()
    {
        await using var db = Open("oticas");
        await using var tx = await db.Database.BeginTransactionAsync();
        var d = await Expanded(db,"oticas");
        var dns = new SenderTestDns();
        var active = await ConfirmSender(d,dns);
        var admin = await SignIn(db,"admin");
        var other = admin.Units.First(u => u.BranchId != admin.BranchId && u.CompanyId == admin.CompanyId);
        var branch = new ExpansionDirectory(db,await SignIn(db,"admin",other.CompanyId,other.BranchId),
            Products.Find("oticas")!,new FileVerification(null,0,false));
        Assert.NotEqual(active.Record,(await branch.SenderAsync(null,dns,ExpansionCt)).Record);
        var employee = new ExpansionDirectory(db,await SignIn(db,"tecnico"), Products.Find("oticas")!,new FileVerification(null,0,false));
        await Assert.ThrowsAsync<AccessDenied>(() => employee.SenderAsync(null,dns,ExpansionCt));
        await Assert.ThrowsAsync<AccessDenied>(() => employee.ChangeSenderAsync("salvar",null,ExpansionValues(),dns,ExpansionCt));
        await Assert.ThrowsAsync<AccessDenied>(() => d.SaveAsync(SenderDomain.Key,null,ExpansionValues(),[],ExpansionCt));
    }

    [Fact]
    public async Task ExpansionSenderReplaysOnceAndChecksPermissionAndDomainBeforeDispatch()
    {
        await using var db = Open("advocacia");
        await using var tx = await db.Database.BeginTransactionAsync();
        var d = await Expanded(db,"advocacia");
        var dns = new SenderTestDns();
        var active = await ConfirmSender(d,dns);
        var send = SendForm(active);
        await Assert.ThrowsAsync<InvalidData>(() => d.ChangeSenderAsync("teste",null,ExpansionValues() with {Version=active.Version},dns,ExpansionCt));
        await d.ChangeSenderAsync("teste",null,send,dns,ExpansionCt);
        await d.ChangeSenderAsync("teste",null,send,dns,ExpansionCt);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => d.ChangeSenderAsync("teste",null,send with {Operation=Guid.NewGuid()},dns,ExpansionCt));
        var job = await PendingMail(db,active.Record);
        Assert.DoesNotContain(active.Email, job.Payload);
        Assert.DoesNotContain(active.Record, job.Payload);
        var sent = new List<SenderMail>();
        Task Accept(SenderMail mail, CancellationToken token) { sent.Add(mail); return Task.CompletedTask; }
        dns.Txt = "revogado";
        await Assert.ThrowsAsync<InvalidData>(() => d.DeliverSenderAsync(job,dns,Accept,ExpansionCt));
        Assert.Empty(sent);
        dns.Txt = active.Record;
        await d.DeliverSenderAsync(job,dns,Accept,ExpansionCt);
        Assert.Equal(active.Email, Assert.Single(sent).To);
        var changed = await d.SenderAsync(null,dns,ExpansionCt);
        await d.ChangeSenderAsync("desativar",null,ExpansionValues() with {Version=changed.Version},dns,ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(() => d.DeliverSenderAsync(job,dns,Accept,ExpansionCt));
        Assert.Single(sent);
    }

    [Fact]
    public async Task ExpansionSenderRejectsChangedCustomerAndKeepsLawNotesPrivate()
    {
        await using var db = Open("advocacia");
        await using var tx = await db.Database.BeginTransactionAsync();
        var d = await Expanded(db,"advocacia");
        var dns = new SenderTestDns();
        await ConfirmSender(d,dns);
        var name = "Pessoa " + Fresh();
        var client = await AddExpanded(d,"clientes",("nome",name),("email","cliente@advocacia.test"),("relato","relato interno"));
        var fee = await AddExpanded(d,"honorarios",("nome","Contrato " + Fresh()),("cliente",client.ToString()),
            ("valor","120.00"),("parcelas","2"),("data","2026-11-30"),("obs","nota interna"));
        var preview = await d.SenderAsync(fee,dns,ExpansionCt);
        Assert.Contains("120,00",preview.Preview!.Body);
        Assert.DoesNotContain("intern",preview.Preview.Body);
        await d.ChangeSenderAsync("enviar",fee,SendForm(preview),dns,ExpansionCt);
        var job = await PendingMail(db,preview.Record);
        await d.SaveAsync("clientes",client,ExpansionValues(("nome",name),("email","nova@advocacia.test"))
            with {Version=preview.Preview.ClientVersion},[],ExpansionCt);
        var latest = await d.SenderAsync(null,dns,ExpansionCt);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => d.ChangeSenderAsync("enviar",fee,
            SendForm(preview) with {Version=latest.Version},dns,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(() => d.DeliverSenderAsync(job,dns,(_,_) => throw new Exception("Envio indevido"),ExpansionCt));
    }

    [Fact]
    public async Task ExpansionSenderOpticalQuoteUsesSalePricesAndRejectsExpiredAndCanceledDocuments()
    {
        await using var db = Open("oticas");
        await using var tx = await db.Database.BeginTransactionAsync();
        var d = await Expanded(db,"oticas");
        var dns = new SenderTestDns();
        await ConfirmSender(d,dns);
        var client = await AddExpanded(d,"clientes",("nome","Pessoa " + Fresh()),("email","pessoa@otica.test"),
            ("tipo","Física"),("status","Ativo"));
        async Task<Guid> AddQuote(string status,string date)
        {
            var form = ExpansionValues(("nome","Orçamento " + Fresh()),("cliente",client.ToString()),("status",status),
                ("tipo","Multifocal"),("validade",date),("descontoPct","10"),("obs","interno"),("grau","2"));
            return await d.SaveAsync("orcamentos",null,form with { Grids = new() {["itensOrcamento"] =
                [new() { ["nome"]="Produto",["quantidade"]="2",["preco"]="100.00",["desconto"]="20" }] } }, [], ExpansionCt);
        }
        var date = DateTime.Today.AddMonths(1).ToString("yyyy-MM-dd");
        var quote = await AddQuote("Rascunho",date);
        var panel = await d.SenderAsync(quote,dns,ExpansionCt);
        Assert.Contains("162,00",panel.Preview!.Body);
        Assert.DoesNotContain("interno",panel.Preview.Body);
        Assert.DoesNotContain("Multifocal",panel.Preview.Body);
        var canceled = await AddQuote("Cancelado",date);
        var expired = await AddQuote("Rascunho","2020-01-01");
        await Assert.ThrowsAsync<InvalidData>(() => d.SenderAsync(canceled,dns,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(() => d.SenderAsync(expired,dns,ExpansionCt));
        await d.ChangeSenderAsync("enviar",quote,SendForm(panel),dns,ExpansionCt);
        var job = await PendingMail(db,panel.Record);
        SenderMail? captured = null;
        await d.DeliverSenderAsync(job,dns,(mail,_) => { captured = mail; return Task.CompletedTask; },ExpansionCt);
        Assert.Equal("pessoa@otica.test",captured!.To);
        Assert.Equal(panel.Preview.Body,captured.Body);
    }
}
