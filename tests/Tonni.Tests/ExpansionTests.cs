using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed class ExpansionCatalogTests
{
    [Fact]
    public void KeepsOriginalCatalogAndResolvesSevenAdditionalProducts()
    {
        Assert.Equal(8, Products.All.Count);
        Assert.Equal(7, ExpansionProducts.All.Count);
        Assert.False(ExpansionProducts.Enabled(null));
        Assert.True(ExpansionProducts.Enabled("homologacao"));
        Assert.All(ExpansionProducts.All, product =>
        {
            Assert.Equal(product, Products.Find(product.Slug));
            var module = Assert.IsType<ExpansionModule>(ExpansionCatalog.For(product.Slug));
            Assert.NotEmpty(module.Resources);
            Assert.All(module.Groups.SelectMany(group => group.Keys), key => Assert.NotNull(module.Resource(key)));
        });
    }

    [Fact]
    public void GrantsGuestsOnlyTheirConfiguredMediaPermissions()
    {
        var issuer = new ExpansionMeetingMedia("wss://example.test", "fixture", new string('x',32));
        var room = Guid.NewGuid();
        var guest = Guid.NewGuid();
        var credentials = issuer.Issue(room,guest,false);
        var encoded = credentials.Token.Split('.')[1].Replace('-', '+').Replace('_','/');
        using var token = JsonDocument.Parse(Convert.FromBase64String(encoded.PadRight((encoded.Length + 3) / 4 * 4,'=')));
        var video = token.RootElement.GetProperty("video");
        Assert.Equal(room.ToString("N"),video.GetProperty("room").GetString());
        Assert.Equal(guest.ToString("N"),token.RootElement.GetProperty("sub").GetString());
        Assert.False(video.GetProperty("canPublish").GetBoolean());
        Assert.False(video.GetProperty("canPublishData").GetBoolean());
        Assert.True(video.GetProperty("canSubscribe").GetBoolean());
    }

    [Fact]
    public void ExpansionMediaAllowsPlainWebSocketOnlyForLocalDevelopment()
    {
        const string local = "ws://127.0.0.1:53600";
        const string key = "fixture";
        var secret = new string('x',32);
        Assert.False(new ExpansionMeetingMedia(local,key,secret).Ready);
        Assert.False(new ExpansionMeetingMedia("ws://example.test",key,secret,true).Ready);
        var developer = new ExpansionMeetingMedia(local,key,secret,true);
        Assert.True(developer.Ready);
        Assert.Equal("http://127.0.0.1:53600/",developer.HttpOrigin!.AbsoluteUri);
        var deployed = new ExpansionMeetingMedia("wss://media.example.test",key,secret);
        Assert.Equal("https://media.example.test/",deployed.HttpOrigin!.AbsoluteUri);
    }
}

public sealed partial class MySqlTests
{
    private static async Task<ExpansionDirectory> Expanded(TonniDb db, string slug)
        => new(db, await SignIn(db, "admin"), Products.Find(slug)!, new FileVerification(null, 0, false));

    private static string Fresh() => Guid.NewGuid().ToString("N")[..10];
    private static readonly CancellationToken ExpansionCt = CancellationToken.None;

    private static ExpansionInput ExpansionValues(params (string Key, string Value)[] values)
        => new(Guid.NewGuid(), 0, values.ToDictionary(item => item.Key, item => item.Value));
    private static Task<Guid> AddExpanded(ExpansionDirectory service, string resource, params (string Key, string Value)[] fields)
        => service.SaveAsync(resource, null, ExpansionValues(fields), [], ExpansionCt);
    private static async Task<Guid> ActExpanded(ExpansionDirectory service, string resource, Guid id, string action, params (string Key, string Value)[] fields)
        => await service.ActAsync(resource, id, action, ExpansionValues(fields) with
        { Version = (await service.ReadAsync(resource, id, ExpansionCt)).Record.Version }, [], ExpansionCt);

    [Fact]
    public async Task ExpansionLogisticsReservesAndMovesOneLotThroughDelivery()
    {
        await using var db = Open("logistica");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"logistica");
        var deposit = await AddExpanded(service, "depositantes", ("nome", "Depositante " + Fresh()));
        var receipt = ExpansionValues(("nome","Lote de teste"),("lote",Fresh()),("data","2026-12-10"),
            ("quantidade","5"),("depositante",deposit.ToString()),("depois","true"));
        var proof = new ExpansionUpload("arquivo", "conferencia.txt", "Documento fictício de conferência"u8.ToArray());
        var lot = await service.SaveAsync("recebimento", null, receipt, [proof], ExpansionCt);
        Assert.Equal(lot, await service.SaveAsync("recebimento", null, receipt, [proof], ExpansionCt));
        var attachment = Assert.Single((await service.ReadAsync("recebimento", lot, ExpansionCt)).Attachments);
        var downloaded = await service.DownloadAsync("recebimento", lot, attachment.Id, ExpansionCt);
        Assert.Equal("text/plain", downloaded.ContentType);
        Assert.Equal(proof.Content, downloaded.Data);
        var disposable = await service.SaveAsync("recebimento", null, receipt with { Operation = Guid.NewGuid() }, [], ExpansionCt);
        await Assert.ThrowsAsync<MissingRecord>(() => service.DownloadAsync("recebimento", disposable, attachment.Id, ExpansionCt));
        await ActExpanded(service, "recebimento", disposable, "arquivar");
        Assert.True((await service.ReadAsync("recebimento",disposable,ExpansionCt)).Record.Archived);
        await ActExpanded(service,"estoque",lot,"alocar",("local","A-01"));
        var orderName = "Pedido " + Fresh();
        var order = await AddExpanded(service,"pedidos",("nome",orderName),("lote",lot.ToString()),("quantidade","3"),("data","2026-12-10"));
        await ActExpanded(service,"pedidos",order,"separar");
        Assert.Equal("2",(await service.ReadAsync("estoque",lot,ExpansionCt)).Fields["saldo"]);
        var destination = "B-" + Fresh();
        var move = ExpansionValues(("lote",lot.ToString()),("nome",destination),("data","2026-12-11"),("obs","Separação"));
        var transferId = await service.SaveAsync("transferencias",null,move,[],ExpansionCt);
        Assert.Equal(transferId, await service.SaveAsync("transferencias",null,move,[],ExpansionCt));
        var transfer = await service.ReadAsync("transferencias",transferId,ExpansionCt);
        Assert.Equal("Transferida",transfer.Record.State);
        Assert.Equal("A-01",transfer.Fields["origem"]);
        Assert.Equal(destination,(await service.ReadAsync("estoque",lot,ExpansionCt)).Fields["local"]);
        Assert.Equal("2",(await service.ReadAsync("estoque",lot,ExpansionCt)).Fields["saldo"]);
        var movements = await service.ListAsync("movimentacoes",destination,1,ExpansionCt);
        Assert.Single(movements.Items);
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync("transferencias",null,move with { Operation = Guid.NewGuid() },[],ExpansionCt));
        db.ChangeTracker.Clear();
        var vehicle = await AddExpanded(service,"frota",("nome","Veículo de teste"),("placa",Fresh()),("km","1"),("status","Disponível"));
        await ActExpanded(service,"pedidos",order,"romaneio",("veiculo",vehicle.ToString()),("destino","Depósito fictício"));
        // Um segundo romaneio ativo na filial não pode mudar a entrega nem a reserva do primeiro.
        var otherLot = await service.SaveAsync("recebimento",null,receipt with { Operation = Guid.NewGuid() },[],ExpansionCt);
        await ActExpanded(service,"estoque",otherLot,"alocar",("local","A-02"));
        var otherOrder = await AddExpanded(service,"pedidos",("nome","Pedido " + Fresh()),("lote",otherLot.ToString()),
            ("quantidade","1"),("data","2026-12-10"));
        await ActExpanded(service,"pedidos",otherOrder,"separar");
        var otherCar = await AddExpanded(service,"frota",("nome","Segundo veículo"),("placa",Fresh()),("km","1"),("status","Disponível"));
        await ActExpanded(service,"pedidos",otherOrder,"romaneio",("veiculo",otherCar.ToString()),("destino","Outra entrega"));

        var delivery = Assert.Single((await service.ListAsync("entregas",orderName,1,ExpansionCt)).Items);
        Assert.Equal("Em rota",delivery.State);
        var shipment = await service.ReadAsync("entregas",delivery.Id,ExpansionCt);
        Assert.Equal(order.ToString(),shipment.Fields["pedido"]);
        Assert.Equal(lot.ToString(),shipment.Fields["lote"]);
        await ActExpanded(service,"entregas",delivery.Id,"entregar",("recebedor","Cliente fictício"));
        var stock = await service.ReadAsync("estoque",lot,ExpansionCt);
        Assert.Equal("2",stock.Fields["fisico"]);
        Assert.Equal("0",stock.Fields["reservado"]);
        Assert.Equal("Entregue",(await service.ReadAsync("pedidos",order,ExpansionCt)).Record.State);
        var unaffected = await service.ReadAsync("estoque",otherLot,ExpansionCt);
        Assert.Equal("5",unaffected.Fields["fisico"]);
        Assert.Equal("1",unaffected.Fields["reservado"]);
        Assert.Equal("Expedido",(await service.ReadAsync("pedidos",otherOrder,ExpansionCt)).Record.State);
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(service,"recebimento",lot,"arquivar"));
    }

    [Fact]
    public async Task ExpansionLawPublicationCreatesReviewedDeadline()
    {
        await using var db = Open("advocacia");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"advocacia");
        var client = await AddExpanded(service,"clientes",("nome","Cliente " + Fresh()));
        var process = await AddExpanded(service,"processos",("nome","Carteira fictícia"),("cliente",client.ToString()),
            ("area","Cível"),("classe","Procedimento comum"),("fase","Inicial"),("tribunal","Tribunal de teste"),("responsavel","Equipe de teste"));
        var publication = await AddExpanded(service,"publicacoes",("nome","Publicação " + Fresh()),("processo",process.ToString()),
            ("data","2026-12-14"),("texto","Publicação fictícia para validar o prazo"));
        await ActExpanded(service,"publicacoes",publication,"prazo",("data","2026-12-17"),("responsavel","Revisora"));
        var result = await service.ReadAsync("publicacoes",publication,ExpansionCt);
        var deadline = await service.ReadAsync("agenda",Guid.Parse(result.Fields["prazoVinculado"]),ExpansionCt);
        Assert.Equal(process.ToString(),deadline.Fields["processo"]);
        Assert.Equal("2026-12-17",deadline.Fields["data"]);
    }

    [Fact]
    public async Task ExpansionAccountingRequiresBalanceAndRecordsReversal()
    {
        await using var db = Open("contabilidade");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"contabilidade");
        var firm = await AddExpanded(service,"empresas",("nome","Empresa " + Fresh()),("cnpj","00.000.000/0001-00"),("regime","Simples Nacional"));
        var debit = await AddExpanded(service,"contas",("nome","Banco fictício"),("codigo",Fresh()),("natureza","Ativo"));
        var credit = await AddExpanded(service,"contas",("nome","Capital fictício"),("codigo",Fresh()),("natureza","Passivo"));
        var posting = ExpansionValues(("nome","Aporte fictício"),("empresa",firm.ToString()),("debito",debit.ToString()),("credito",credit.ToString()),
            ("data","2026-12-14"),("competencia","2026-12"),("valorDebito","100"),("valorCredito","80"));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync("lancamentos",null,posting,[],ExpansionCt));
        // A falha de validação em uma requisição real é revertida pelo middleware.
        db.ChangeTracker.Clear();
        posting.Fields!["valorCredito"] = "100";
        var entry = await service.SaveAsync("lancamentos",null,posting,[],ExpansionCt);
        await ActExpanded(service,"lancamentos",entry,"estornar",("data","2026-12-15"),("motivo","Estorno fictício"));
        Assert.Equal("Estornado",(await service.ReadAsync("lancamentos",entry,ExpansionCt)).Record.State);
        var consolidated = await ExpansionAccountingViews.ReadAsync(service,"balancete",new(),ExpansionCt);
        Assert.Equal(0m,consolidated.Totals.Last().Value);
        var report = (await ExpansionAccountingViews.ReadAsync(service,"balancete",new(firm.ToString()),ExpansionCt)).Report;
        Assert.Equal(2,report.Count);
        Assert.Equal(0m,report.Sum(row => row.Balance));
        Assert.All(report, row => Assert.Equal((100m,100m,0m),(row.In,row.Out,row.Balance)));
    }

    [Fact]
    public async Task ExpansionAccountingKeepsThePostingHierarchyAfterReclassificationAndReversal()
    {
        await using var db = Open("contabilidade");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db, "contabilidade");
        var firm = await AddExpanded(service, "empresas", ("nome", "Empresa " + Fresh()),
            ("cnpj", "00.000.000/0001-00"), ("regime", "Simples Nacional"));
        var rootCode = Fresh();
        var leafCode = Fresh();
        var root = await AddExpanded(service, "contas", ("nome", "Ativos"), ("codigo", rootCode), ("natureza", "Ativo"), ("tipoConta", "Sintética"));
        var group = await AddExpanded(service, "contas", ("nome", "Disponibilidades"), ("codigo", Fresh()), ("natureza", "Ativo"),
            ("tipoConta", "Sintética"), ("contaSuperior", root.ToString()));
        var newGroup = await AddExpanded(service, "contas", ("nome", "Depósitos"), ("codigo", Fresh()), ("natureza", "Ativo"),
            ("tipoConta", "Sintética"), ("contaSuperior", root.ToString()));
        var leaf = await AddExpanded(service, "contas", ("nome", "Banco"), ("codigo", leafCode), ("natureza", "Ativo"),
            ("contaSuperior", group.ToString()));
        var credit = await AddExpanded(service, "contas", ("nome", "Capital"), ("codigo", Fresh()), ("natureza", "Passivo"));

        var cycle = ExpansionValues(("nome", "Ativos"), ("codigo", rootCode), ("natureza", "Ativo"),
            ("tipoConta", "Sintética"), ("contaSuperior", group.ToString()));
        Assert.Contains("hierarquia", (await Assert.ThrowsAsync<InvalidData>(
            () => service.SaveAsync("contas", root, cycle with { Version = 1 }, [], ExpansionCt))).Message);
        db.ChangeTracker.Clear();

        var posting = ExpansionValues(("nome", "Aporte"), ("empresa", firm.ToString()), ("debito", group.ToString()),
            ("credito", credit.ToString()), ("data", "2026-12-14"), ("competencia", "2026-12"), ("valorDebito", "75"), ("valorCredito", "75"));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync("lancamentos", null, posting, [], ExpansionCt));
        db.ChangeTracker.Clear();
        posting.Fields!["debito"] = leaf.ToString();
        var posted = await service.SaveAsync("lancamentos", null, posting, [], ExpansionCt);

        var move = ExpansionValues(("nome", "Banco"), ("codigo", leafCode), ("natureza", "Ativo"),
            ("tipoConta", "Analítica"), ("contaSuperior", newGroup.ToString()));
        await service.SaveAsync("contas", leaf, move with { Version = 1 }, [], ExpansionCt);
        var filter = new AccountingFilter(firm.ToString());
        var report = (await ExpansionAccountingViews.ReadAsync(service,"balancete",filter,ExpansionCt)).Report;
        Assert.Equal(75m, Subtotal(report!, "Ativos").Balance);
        Assert.Equal(75m, Subtotal(report!, "Disponibilidades").Balance);
        Assert.DoesNotContain(report!, row => row.Label.Contains("Depósitos", StringComparison.Ordinal));

        await ActExpanded(service, "lancamentos", posted, "estornar", ("data", "2026-12-15"), ("motivo", "Estorno de teste"));
        report = (await ExpansionAccountingViews.ReadAsync(service,"balancete",filter,ExpansionCt)).Report;
        var subtotals = new[] { Subtotal(report!, "Ativos"), Subtotal(report!, "Disponibilidades") };
        Assert.All(subtotals, item => Assert.Equal((75m, 75m, 0m), (item.In, item.Out, item.Balance)));

        static ExpansionReportRow Subtotal(IReadOnlyList<ExpansionReportRow> rows, string name) =>
            Assert.Single(rows, item => item.Label.EndsWith(" · " + name + " (subtotal)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExpansionOpticsReceivesClinicalAccessOnlyThroughAGrantedTeamMembership()
    {
        var product = Products.Find("oticas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var operatorAccess = await SignIn(db, "tecnico");
        var manager = await SignIn(db, "admin", operatorAccess.CompanyId, operatorAccess.BranchId);
        var keys = new EphemeralDataProtectionProvider();
        var team = new TeamAdministration(db, manager, new(db, manager), product, keys);
        var member = Assert.Single(await team.MembersAsync(manager.BranchId, "tecnico@tonni.test", null, true, 0, 10, ExpansionCt));
        var change = new TeamChange(member.Role, [.. member.Permissions, Permission.Clinical], true, member.Version, "Teste de autorização");
        var managerDirectory = new ExpansionDirectory(db, manager, product, new FileVerification(null, 0, false));
        Assert.Throws<AccessDenied>(() => managerDirectory.Resolve("receitas"));
        Assert.DoesNotContain(Permission.Clinical, team.PermissionsFor(manager.BranchId));
        Assert.Contains(Permission.Clinical, team.PermissionsFor(manager.BranchId, individual: true));
        Assert.Contains(Permission.Clinical, await team.MemberPermissionsForAsync(member, ExpansionCt));
        await Assert.ThrowsAsync<AccessDenied>(() => new TeamAdministration(db, operatorAccess, new(db, operatorAccess), product, keys)
            .UpdateMemberAsync(member.Id, change, ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(() => team.SaveProfileAsync(manager.BranchId, member.Role,
            new(change.Permissions, 0, null), ExpansionCt));

        var client = await AddExpanded(managerDirectory, "clientes", ("nome", "Cliente " + Fresh()), ("tipo", "Física"), ("status", "Ativo"));
        var name = "Profissional " + Fresh();
        var person = await AddExpanded(managerDirectory, "equipe", ("nome", name), ("cargo", "Óptico"), ("status", "Ativo"), ("salario", "1000"));
        var inactive = await AddExpanded(managerDirectory, "equipe", ("nome", "Anterior " + Fresh()), ("cargo", "Óptico"), ("status", "Ativo"));
        await managerDirectory.SaveAsync("equipe", inactive, ExpansionValues(("nome", "Inativo " + Fresh()), ("cargo", "Óptico"), ("status", "Inativo"))
            with { Version = (await managerDirectory.ReadAsync("equipe", inactive, ExpansionCt)).Record.Version }, [], ExpansionCt);
        Assert.Equal("Inativo", (await managerDirectory.ReadAsync("equipe", inactive, ExpansionCt)).Record.State);
        await team.UpdateMemberAsync(member.Id, change, ExpansionCt);
        var clinician = await SignIn(db, "tecnico", manager.CompanyId, manager.BranchId);
        var directory = new ExpansionDirectory(db, clinician, product, new FileVerification(null, 0, false));
        Assert.Equal("receitas", directory.Resolve("receitas").Key);
        Assert.Equal("exames", directory.Resolve("exames").Key);
        Assert.Throws<AccessDenied>(() => directory.Resolve("equipe"));
        await Assert.ThrowsAsync<AccessDenied>(() => directory.ReadAsync("equipe", person, ExpansionCt));
        var field = directory.Resolve("exames").Fields.Single(f => f.Key == "responsavel");
        var choices = await directory.OptionsAsync(field, ExpansionCt);
        Assert.Contains(new ExpansionOption(person.ToString(), name), choices);
        Assert.DoesNotContain(choices, option => option.Value == inactive.ToString());
        Task<Guid> Exam(Guid staff) => AddExpanded(directory, "exames", ("nome", "Exame " + Fresh()), ("cliente", client.ToString()),
            ("responsavel", staff.ToString()), ("tipo", "Óculos"), ("data", "2026-12-14"), ("status", "Rascunho"));
        await Assert.ThrowsAsync<InvalidData>(() => Exam(inactive));
        var saved = await Exam(person);
        Assert.Equal(person.ToString(), (await directory.ReadAsync("exames", saved, ExpansionCt)).Fields["responsavel"]);
        var expired="Receita "+Fresh();
        await AddExpanded(directory,"receitas",("nome",expired),("cliente",client.ToString()),("status","Ativa"),
            ("data",OpticalDay(-40)),("validade",OpticalDay(-1)));
        Assert.Single((await Optic(directory,"receitas-vencidas",("q",expired))).Rows);
        Assert.Contains((await Optic(directory,"painel-loja")).Cards,c=>c.Key=="receita" && c.Value!="0");
        Assert.Empty((await Optic(directory,"painel-loja")).Periods);
        Assert.DoesNotContain((await Optic(directory,"painel-loja")).Cards,c=>c.Key=="receber");

        _ = await SignIn(db, "admin", manager.CompanyId, manager.BranchId);
        await team.UpdateMemberAsync(member.Id, change with { Version = member.Version + 1, Permissions = member.Permissions }, ExpansionCt);
        var revoked = await SignIn(db, "tecnico", manager.CompanyId, manager.BranchId);
        var restricted=new ExpansionDirectory(db,revoked,product,new FileVerification(null,0,false));
        Assert.DoesNotContain((await Optic(restricted,"painel-loja")).Cards,c=>c.Key=="receita");
        await Assert.ThrowsAsync<AccessDenied>(()=>Optic(restricted,"receitas-vencidas"));
        Assert.Throws<AccessDenied>(() => new ExpansionDirectory(db, revoked, product, new FileVerification(null, 0, false)).Resolve("exames"));
        Assert.Empty(await new ExpansionDirectory(db, revoked, product, new FileVerification(null, 0, false)).OptionsAsync(field, ExpansionCt));
    }

    [Fact]
    public async Task ExpansionOpticsSplitsReceivableAndRedirectsPartialBalance()
    {
        await using var db = Open("oticas");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"oticas");
        var client = await AddExpanded(service,"clientes",("nome","Cliente " + Fresh()),("tipo","Física"),("status","Ativo"));
        var first = await AddExpanded(service,"receber",("nome","Título " + Fresh()),("cliente",client.ToString()),
            ("competencia","2026-12"),("prazo","2026-12-31"),("valor","120"),("parcelar","true"),("parcelas","2"),("meio","Dinheiro"));
        var original = await service.ReadAsync("receber",first,ExpansionCt);
        Assert.Equal("60",original.Fields["saldo"]);
        await ActExpanded(service,"receber",first,"liquidar",("valor","30"),("data","2026-12-31"),("meio","Dinheiro"),("destino","Somar à próxima parcela"));
        Assert.Equal("Quitado",(await service.ReadAsync("receber",first,ExpansionCt)).Record.State);
        var next = await db.ExpansionRecords.SingleAsync(row => row.Kind == "receber" && row.Id != first && row.Data.Contains(first.ToString()));
        Assert.Equal("90",JsonSerializer.Deserialize<Dictionary<string,string>>(next.Data)!["saldo"]);
    }

    [Fact]
    public async Task ExpansionOpticsPostsStockAndPayableIndependently()
    {
        await using var db = Open("oticas");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"oticas");
        var product = await AddExpanded(service,"produtos",("nome","Armação " + Fresh()),("tipo","Armação"),("status","Ativo"));
        var supplier = await AddExpanded(service,"fornecedores",("nome","Laboratório " + Fresh()),("status","Ativo"));
        var purchase = await AddExpanded(service,"compras",("nome","Compra " + Fresh()),("fornecedor",supplier.ToString()),("documento",Fresh()),
            ("data","2026-12-10"),("competencia","2026-12"),("produto",product.ToString()),("quantidade","3"),("custo","50"));
        await ActExpanded(service,"compras",purchase,"lancar-estoque");
        Assert.Equal("Estoque lançado",(await service.ReadAsync("compras",purchase,ExpansionCt)).Record.State);
        var movementId = await db.ExpansionRecords.Where(row => row.Kind == "movimentos" && row.Data.Contains(purchase.ToString()))
            .Select(row => row.Id).SingleAsync();
        var movement = await service.ReadAsync("movimentos",movementId,ExpansionCt);
        Assert.Equal(product.ToString(),movement.Fields.GetValueOrDefault("produto"));
        Assert.Equal("3",movement.Fields["quantidade"]);
        Assert.False(await db.ExpansionRecords.AnyAsync(row => row.Kind == "pagar" && row.Data.Contains(purchase.ToString())));
        await ActExpanded(service,"compras",purchase,"lancar-financeiro");
        Assert.Equal("Concluída",(await service.ReadAsync("compras",purchase,ExpansionCt)).Record.State);
        Assert.True(await db.ExpansionRecords.AnyAsync(row => row.Kind == "pagar" && row.Data.Contains(purchase.ToString())));
    }

    [Fact]
    public async Task ExpansionOpticsTransfersCashBetweenAuthorizedBranches()
    {
        await using var db = Open("oticas");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var actor = await SignIn(db,"admin");
        var company = actor.CompanyId;
        var sourceBranch = actor.BranchId;
        var targetBranch = actor.Units.First(unit => unit.BranchId != sourceBranch && unit.CompanyId == company && unit.Can(Permission.Finance)).BranchId;
        var product = Products.Find("oticas")!;
        var scanner = new FileVerification(null,0,false);
        var sourceDirectory = new ExpansionDirectory(db,actor,product,scanner);
        var source = await AddExpanded(sourceDirectory,"sessoes-caixa",("nome","Caixa de origem"),("abertura","100"),("data","2026-12-13"));
        var destinationAccess = await SignIn(db,"admin",company,targetBranch);
        var destinationDirectory = new ExpansionDirectory(db,destinationAccess,product,scanner);
        var destination = await AddExpanded(destinationDirectory,"sessoes-caixa",("nome","Caixa de destino"),("abertura","0"),("data","2026-12-13"));
        actor = await SignIn(db,"admin",company,sourceBranch);
        sourceDirectory = new ExpansionDirectory(db,actor,product,scanner);
        await ActExpanded(sourceDirectory,"sessoes-caixa",source,"transferir-caixa",
            ("destino",destination.ToString()),("valor","25"),("motivo","Reposição entre filiais"));
        var sent = Assert.Single((await sourceDirectory.ListAsync("caixa","Transferência",1,ExpansionCt)).Items);
        var sending = await sourceDirectory.ReadAsync("caixa",sent.Id,ExpansionCt);
        destinationAccess = await SignIn(db,"admin",company,targetBranch);
        destinationDirectory = new ExpansionDirectory(db,destinationAccess,product,scanner);
        var counterpart = Guid.Parse(sending.Fields["contrapartida"]);
        Assert.Equal("25",(await destinationDirectory.ReadAsync("caixa",counterpart,ExpansionCt)).Fields["valor"]);
        await ActExpanded(destinationDirectory,"caixa",counterpart,"estornar-transferencia-caixa",("motivo","Estorno de validação"));
        Assert.Equal("Cancelado",(await destinationDirectory.ReadAsync("caixa",counterpart,ExpansionCt)).Record.State);
    }

    [Fact]
    public async Task ExpansionOpticsTransfersAvailableStockWithDestinationConferenceAndSeparateReturn()
    {
        const string route = "transferencias";
        await using var db = Open("oticas");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var product = Products.Find("oticas")!;
        var files = new FileVerification(null, 0, false);
        var receiver = await SignIn(db, "tecnico");
        var owner = await SignIn(db, "admin", receiver.CompanyId, receiver.BranchId);
        var origin = owner.Units.First(unit => unit.CompanyId == receiver.CompanyId && unit.BranchId != receiver.BranchId);
        var otherCompany = owner.Units.First(unit => unit.CompanyId != receiver.CompanyId);
        var destination = receiver.BranchId;
        var sku = Fresh();
        var target = new ExpansionDirectory(db, receiver, product, files);
        var localProduct = await AddExpanded(target, "produtos", ("nome", "Armação local " + sku), ("sku", sku), ("barra", "1002001"),
            ("tipo", "Armação"), ("status", "Ativo"));
        var wrongProduct = await AddExpanded(target, "produtos", ("nome", "Armação incompatível " + sku), ("sku", sku), ("barra", "1002002"),
            ("tipo", "Armação"), ("status", "Ativo"));
        var sender = await SignIn(db, "admin", origin.CompanyId, origin.BranchId);
        var source = new ExpansionDirectory(db, sender, product, files);
        var sourceProduct = await AddExpanded(source, "produtos", ("nome", "Armação de origem " + sku), ("sku", sku), ("barra", "1002001"),
            ("tipo", "Armação"), ("status", "Ativo"));
        var count = await AddExpanded(source, "inventarios", ("nome", "Posição inicial " + sku), ("produto", sourceProduct.ToString()),
            ("quantidade", "10"), ("data", "2026-12-14"), ("motivo", "Inventário de teste"));
        await ActExpanded(source, "inventarios", count, "ajustar");
        var choices = await source.OptionsAsync(source.Resolve(route).Fields.Single(field => field.Key == "destino"), ExpansionCt);
        Assert.Contains(choices, choice => choice.Value == destination.ToString());
        Assert.DoesNotContain(choices, choice => choice.Value == origin.BranchId.ToString() || choice.Value == otherCompany.BranchId.ToString());
        await Assert.ThrowsAsync<InvalidData>(() => source.SaveAsync(route, null, Draft("4", otherCompany.BranchId), [], ExpansionCt));
        db.ChangeTracker.Clear();
        var transfer = await source.SaveAsync(route, null, Draft("4", destination), [], ExpansionCt);
        var dispatch = ExpansionValues() with { Version = 1 };
        await source.ActAsync(route, transfer, "despachar", dispatch, [], ExpansionCt);
        await source.ActAsync(route, transfer, "despachar", dispatch, [], ExpansionCt);
        var sent = await source.ReadAsync(route, transfer, ExpansionCt);
        Assert.Equal("Em trânsito", sent.Record.State);
        Assert.DoesNotContain(source.Actions(source.Resolve(route), sent.Record), action => action.Key == "receber-transf");
        Assert.Equal("6", (await StockFieldAsync(source, "Armação de origem " + sku, "fisico")));

        _ = await SignIn(db, "tecnico", receiver.CompanyId, destination);
        var receiptId = Guid.Parse(sent.Fields["contrapartida"]);
        Assert.Equal(receiptId, Assert.Single((await target.ListAsync(route, "Transferência " + sku, 1, ExpansionCt)).Items).Id);
        Assert.Equal("Aguardando recebimento", (await target.ReadAsync(route, receiptId, ExpansionCt)).Record.State);
        await Assert.ThrowsAsync<MissingRecord>(() => target.ReadAsync(route, transfer, ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(target, route, receiptId, "receber-transf",
            ("recebido", "3"), ("produtoDestino", localProduct.ToString())));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(target, route, receiptId, "receber-transf",
            ("recebido", "4"), ("produtoDestino", wrongProduct.ToString())));
        var receipt = ExpansionValues(("recebido", "3"), ("produtoDestino", localProduct.ToString()),
            ("motivo", "Uma armação avariada no transporte")) with { Version = 1 };
        await target.ActAsync(route, receiptId, "receber-transf", receipt, [], ExpansionCt);
        await target.ActAsync(route, receiptId, "receber-transf", receipt, [], ExpansionCt);
        var confirmed = await target.ReadAsync(route, receiptId, ExpansionCt);
        Assert.Equal("Recebida com divergência", confirmed.Record.State);
        Assert.Equal("1", confirmed.Fields["divergencia"]);
        Assert.Equal("3", await StockFieldAsync(target, "Armação local " + sku, "fisico"));

        _ = await SignIn(db, "admin", origin.CompanyId, origin.BranchId);
        Assert.Equal(confirmed.Record.State, (await source.ReadAsync(route, transfer, ExpansionCt)).Record.State);
        Assert.Equal("6", await StockFieldAsync(source, "Armação de origem " + sku, "fisico"));
        var returned = await source.SaveAsync(route, null, Draft("2", destination), [], ExpansionCt);
        await ActExpanded(source, route, returned, "despachar");
        await ActExpanded(source, route, returned, "retornar-transf", ("motivo", "Volumes devolvidos à loja"));
        var returnedDetail = await source.ReadAsync(route, returned, ExpansionCt);
        Assert.Equal("Retornada à origem", returnedDetail.Record.State);
        Assert.Equal("6", await StockFieldAsync(source, "Armação de origem " + sku, "fisico"));
        _ = await SignIn(db, "tecnico", receiver.CompanyId, destination);
        var returnedReceipt = await target.ReadAsync(route, Guid.Parse(returnedDetail.Fields["contrapartida"]), ExpansionCt);
        Assert.Equal("Retornada à origem", returnedReceipt.Record.State);
        Assert.Equal("3", await StockFieldAsync(target, "Armação local " + sku, "fisico"));

        ExpansionInput Draft(string quantity, Guid branch) => ExpansionValues(("nome", "Transferência " + sku),
            ("produto", sourceProduct.ToString()), ("destino", branch.ToString()), ("quantidade", quantity), ("data", "2026-12-14"));
    }

    [Fact]
    public async Task ExpansionLogisticsTransfersOnlyFreeLotQuantityAndPreservesDepositorCustody()
    {
        const string route = "transferencias-filiais";
        await using var db = Open("logistica");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var product = Products.Find("logistica")!;
        var files = new FileVerification(null, 0, false);
        var receiver = await SignIn(db, "tecnico");
        var manager = await SignIn(db, "admin", receiver.CompanyId, receiver.BranchId);
        var origin = manager.Units.First(unit => unit.CompanyId == receiver.CompanyId && unit.BranchId != receiver.BranchId);
        var target = new ExpansionDirectory(db, receiver, product, files);
        var stamp = Fresh();
        var targetDepositor = await AddExpanded(target, "depositantes", ("nome", "Depositante local " + stamp), ("documento", "00000000000100"));
        var wrongDepositor = await AddExpanded(target, "depositantes", ("nome", "Outro depositante " + stamp), ("documento", "00000000000200"));
        var sender = await SignIn(db, "admin", origin.CompanyId, origin.BranchId);
        var source = new ExpansionDirectory(db, sender, product, files);
        var sourceDepositor = await AddExpanded(source, "depositantes", ("nome", "Depositante de origem " + stamp), ("documento", "00.000.000/0001-00"));
        var lot = await AddExpanded(source, "recebimento", ("nome", "Produto " + stamp), ("lote", stamp), ("quantidade", "6"),
            ("depositante", sourceDepositor.ToString()), ("local", "A-01"), ("data", "2026-12-14"), ("validade", "2027-12-14"), ("custo", "25"));
        var order = await AddExpanded(source, "pedidos", ("nome", "Separação " + stamp), ("lote", lot.ToString()), ("quantidade", "3"), ("data", "2026-12-14"));
        await ActExpanded(source, "pedidos", order, "separar");
        var transfer = await source.SaveAsync(route, null, Draft("4"), [], ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(source, route, transfer, "despachar"));
        db.ChangeTracker.Clear();
        await source.SaveAsync(route, transfer, Draft("3") with { Version = 1 }, [], ExpansionCt);
        await ActExpanded(source, route, transfer, "despachar");
        var sourceLot = await source.ReadAsync("estoque", lot, ExpansionCt);
        Assert.Equal(("3", "3", "0"), (sourceLot.Fields["fisico"], sourceLot.Fields["reservado"], sourceLot.Fields["saldo"]));
        var sent = await source.ReadAsync(route, transfer, ExpansionCt);

        _ = await SignIn(db, "tecnico", receiver.CompanyId, receiver.BranchId);
        var receipt = Guid.Parse(sent.Fields["contrapartida"]);
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(target, route, receipt, "receber-transf",
            ("recebido", "3"), ("depositante", wrongDepositor.ToString()), ("local", "C-03")));
        await ActExpanded(target, route, receipt, "receber-transf", ("recebido", "3"), ("depositante", targetDepositor.ToString()), ("local", "C-03"));
        var incoming = await target.ReadAsync(route, receipt, ExpansionCt);
        Assert.Equal("Recebida", incoming.Record.State);
        Assert.False(incoming.Fields.ContainsKey("documentoDepositanteTransferido"));
        var stock = await target.ReadAsync("estoque", Guid.Parse(incoming.Fields["lote"]), ExpansionCt);
        Assert.Equal((stamp, "3", "C-03", "2027-12-14", "25"),
            (stock.Fields["lote"], stock.Fields["saldo"], stock.Fields["local"], stock.Fields["validade"], stock.Fields["custo"]));
        Assert.Equal(targetDepositor.ToString(), stock.Fields["depositante"]);
        _ = await SignIn(db, "admin", origin.CompanyId, origin.BranchId);
        var receiptAtOrigin = await source.ReadAsync(route, transfer, ExpansionCt);
        Assert.Equal("C-03", receiptAtOrigin.Fields["localDestino"]);
        Assert.Contains(receiptAtOrigin.History, entry => entry.Action == "Recebimento confirmado no destino");

        ExpansionInput Draft(string quantity) => ExpansionValues(("nome", "Remessa " + stamp), ("lote", lot.ToString()),
            ("destino", receiver.BranchId.ToString()), ("quantidade", quantity), ("data", "2026-12-14"));
    }

    private static async Task<string> StockFieldAsync(ExpansionDirectory directory, string name, string field)
    {
        var row = Assert.Single((await directory.ListAsync("estoque", name, 1, ExpansionCt)).Items);
        return (await directory.ReadAsync("estoque", row.Id, ExpansionCt)).Fields[field];
    }

    [Fact]
    public async Task ExpansionLogisticsAllocatesAndReconcilesPickingWavesBeforeDispatch()
    {
        await using var db = Open("logistica");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var product = Products.Find("logistica")!;
        var picker = await SignIn(db, "tecnico");
        var manager = await SignIn(db, "admin", picker.CompanyId, picker.BranchId);
        var service = new ExpansionDirectory(db, manager, product, new FileVerification(null, 0, false));
        var stamp = Fresh();
        var depositor = await AddExpanded(service, "depositantes", ("nome", "Depositante " + stamp));
        var lot = await AddExpanded(service, "recebimento", ("nome", "Palete " + stamp), ("lote", stamp),
            ("quantidade", "6"), ("depositante", depositor.ToString()), ("local", "A-02"), ("data", "2026-12-14"));
        var first = await Order("Primeiro", "2");
        var second = await Order("Segundo", "3");
        var third = await Order("Terceiro", "2");
        var vehicle = await AddExpanded(service, "frota", ("nome", "Veículo " + stamp), ("placa", stamp), ("km", "1"), ("status", "Disponível"));

        var options = await ExpansionPickingWaves.CandidatesAsync(service, stamp, 1, ExpansionCt);
        Assert.Equal(3, options.Rows.Count);
        Assert.All(options.Rows, line => Assert.Equal((stamp,"A-02", "Depositante " + stamp), (line.Lot, line.Location, line.Depositor)));
        await Assert.ThrowsAsync<InvalidData>(() => CreateWave(first, first));
        db.ChangeTracker.Clear();
        var excessive = await CreateWave(first, second, third);
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(service, "ondas", excessive, "liberar-onda"));
        Assert.Equal("0", (await service.ReadAsync("estoque", lot, ExpansionCt)).Fields["reservado"]);
        Assert.Equal("Aguardando separação", (await service.ReadAsync("pedidos", first, ExpansionCt)).Record.State);
        await ActExpanded(service, "ondas", excessive, "arquivar");

        var wave = await CreateWave(first, second);
        var overlap = await CreateWave(second, third);
        var release = ExpansionValues() with { Version = 1 };
        await service.ActAsync("ondas", wave, "liberar-onda", release, [], ExpansionCt);
        await service.ActAsync("ondas", wave, "liberar-onda", release, [], ExpansionCt);
        Assert.Equal("5", (await service.ReadAsync("estoque", lot, ExpansionCt)).Fields["reservado"]);
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(service, "ondas", overlap, "liberar-onda"));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(service, "pedidos", first, "separar"));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(service, "pedidos", first, "romaneio",
            ("veiculo", vehicle.ToString()), ("destino", "Destino fictício")));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(service, "pedidos", first, "conferir-onda", ("confirmadoOnda", "1")));
        await ActExpanded(service, "pedidos", first, "conferir-onda", ("confirmadoOnda", "1"), ("motivo", "Recontagem necessária"));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(service, "ondas", wave, "concluir-onda"));
        await ActExpanded(service, "pedidos", first, "conferir-onda", ("confirmadoOnda", "2"));
        await ActExpanded(service, "pedidos", second, "conferir-onda", ("confirmadoOnda", "3"));
        await ActExpanded(service, "ondas", wave, "concluir-onda");
        Assert.Equal("Separado", (await service.ReadAsync("pedidos", first, ExpansionCt)).Record.State);
        var closed = await ExpansionPickingWaves.ReadAsync(service, wave, ExpansionCt);
        Assert.All(closed.Orders, line => Assert.Equal("Conferido na onda", line.State));
        Assert.Equal("Recontagem necessária", Assert.Single(closed.Discrepancies).Reason);
        var picking = Assert.Single(closed.Picking);
        Assert.Equal((lot, "A-02", 5m, 2), (picking.LotId, picking.Location, picking.Quantity, picking.Orders));
        Assert.Equal("Depositante " + stamp, picking.Depositor);
        await ActExpanded(service, "pedidos", first, "romaneio", ("veiculo", vehicle.ToString()), ("destino", "Destino fictício"));
        Assert.Equal("5", (await service.ReadAsync("estoque", lot, ExpansionCt)).Fields["reservado"]);

        var secondLot = await AddExpanded(service, "recebimento", ("nome", "Complemento " + stamp), ("lote", "R-" + stamp),
            ("quantidade", "2"), ("depositante", depositor.ToString()), ("local", "B-03"), ("data", "2026-12-14"));
        var returned = await Order("Cancelamento", "2", secondLot);
        var cancellation = await CreateWave(returned);
        await ActExpanded(service, "ondas", cancellation, "liberar-onda");
        await ActExpanded(service, "ondas", cancellation, "cancelar-onda", ("motivo", "Replanejar a expedição"));
        Assert.Equal("2", (await service.ReadAsync("estoque", secondLot, ExpansionCt)).Fields["saldo"]);
        var reset = await service.ReadAsync("pedidos", returned, ExpansionCt);
        Assert.Equal("Aguardando separação", reset.Record.State);
        Assert.DoesNotContain("onda", reset.Fields.Keys);
        Assert.Equal("Cancelada", (await service.ReadAsync("ondas", cancellation, ExpansionCt)).Record.State);

        var team = new TeamAdministration(db, manager, new(db, manager), product, new EphemeralDataProtectionProvider());
        var member = Assert.Single(await team.MembersAsync(manager.BranchId, "tecnico@tonni.test", null, true, 0, 10, ExpansionCt));
        if (member.Permissions.Contains(Permission.Clients))
            await team.UpdateMemberAsync(member.Id, new(member.Role, [Permission.Operations], true, member.Version, "Separação sem acesso a clientes"), ExpansionCt);
        var limited = new ExpansionDirectory(db, await SignIn(db, "tecnico", manager.CompanyId, manager.BranchId),
            product, new FileVerification(null, 0, false));
        Assert.Throws<AccessDenied>(() => limited.Resolve("depositantes"));
        foreach (var id in new[] { wave, cancellation })
        {
            Assert.DoesNotContain("historicoPedidos", (await limited.ReadAsync("ondas", id, ExpansionCt)).Fields.Keys);
            var snapshot = await ExpansionPickingWaves.ReadAsync(limited, id, ExpansionCt);
            Assert.NotEmpty(snapshot.Orders);
            Assert.All(snapshot.Orders, line => Assert.Equal("—", line.Depositor));
            Assert.All(snapshot.Picking, line => Assert.Equal("—", line.Depositor));
        }
        var other = manager.Units.First(unit => unit.CompanyId == manager.CompanyId && unit.BranchId != manager.BranchId);
        var outside = new ExpansionDirectory(db, await SignIn(db, "admin", other.CompanyId, other.BranchId),
            product, new FileVerification(null, 0, false));
        Assert.Empty((await ExpansionPickingWaves.CandidatesAsync(outside, stamp, 1, ExpansionCt)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => ExpansionPickingWaves.ReadAsync(outside, wave, ExpansionCt));

        Task<Guid> Order(string name, string quantity, Guid? forLot = null) => AddExpanded(service, "pedidos",
            ("nome", name + " " + stamp), ("lote", (forLot ?? lot).ToString()), ("quantidade", quantity), ("data", "2026-12-14"));

        Task<Guid> CreateWave(params Guid[] orders) => service.SaveAsync("ondas", null,
            ExpansionValues(("nome", "Onda " + stamp), ("data", "2026-12-14")) with
            {
                Grids = new() { ["pedidosOnda"] = orders.Select(order => new Dictionary<string, string> { ["pedido"] = order.ToString() }).ToList() }
            }, [], ExpansionCt);
    }

    [Fact]
    public async Task ExpansionTendersKeepsSavedAlertsInTheSelectedBranch()
    {
        await using var db = Open("editais");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var admin = await SignIn(db,"admin");
        var product = Products.Find("editais")!;
        var service = new ExpansionDirectory(db,admin,product,new FileVerification(null,0,false));
        var sphere = service.Resolve("alertas").Fields.Single(field => field.Key == "esfera").Options![0].Value;
        var id = await AddExpanded(service,"alertas",("nome","Alerta " + Fresh()),("esfera",sphere));
        var other = admin.Units.First(unit => unit.BranchId != admin.BranchId);
        var visitor = await SignIn(db,"admin",other.CompanyId,other.BranchId);
        var outside = new ExpansionDirectory(db,visitor,product,new FileVerification(null,0,false));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync("alertas",id,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionVideoRequiresAdmissionBeforeIssuingGuestToken()
    {
        await using var db = Open("videoconferencia");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var access = await SignIn(db,"admin");
        var service = new ExpansionDirectory(db,access,Products.Find("videoconferencia")!,new FileVerification(null,0,false));
        var room = await AddExpanded(service,"reunioes",("nome","Sala " + Fresh()),("aprovacao","true"),("protegida","true"),("senha","TesteSala321"));
        var meetings = new ExpansionMeetings(db,access,new("wss://example.test","fixture",new string('x',32)));
        var code = await meetings.InviteAsync(room,"Convidado fictício","Ouvinte",ExpansionCt);
        await ActExpanded(service,"reunioes",room,"abrir");
        await Assert.ThrowsAsync<InvalidData>(() => meetings.JoinGuestAsync(code,"TesteSala321",ExpansionCt));
        var guest = Assert.Single((await meetings.ReadAsync(room,ExpansionCt)).Guests);
        await meetings.AdmitAsync(room,guest.Id,ExpansionCt);
        await Assert.ThrowsAsync<AccessDenied>(() => meetings.JoinGuestAsync(code,"senha-incorreta",ExpansionCt));
        var tokens = await meetings.JoinGuestAsync(code,"TesteSala321",ExpansionCt);
        Assert.False(tokens.CanPublish);
        Assert.DoesNotContain("senhaHash",(await service.ReadAsync("reunioes",room,ExpansionCt)).Fields.Keys);
    }

    [Fact]
    public async Task ExpansionVideoChatRechecksApprovalScopeModerationAndClosure()
    {
        await using var db = Open("videoconferencia");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var actor = await SignIn(db, "admin");
        var product = Products.Find("videoconferencia")!;
        var service = new ExpansionDirectory(db, actor, product, new FileVerification(null, 0, false));
        var media = new ExpansionMeetingMedia(null, null, null);
        var meetings = new ExpansionMeetings(db, actor, media);
        var room = await AddExpanded(service, "reunioes", ("nome", "Chat " + Fresh()), ("aprovacao", "true"),
            ("protegida", "true"), ("senha", "PalavraTeste123"));
        var another = await AddExpanded(service, "reunioes", ("nome", "Outra " + Fresh()));
        var code = await meetings.InviteAsync(room, "Pessoa convidada", "Ouvinte", ExpansionCt);
        await Assert.ThrowsAsync<MissingRecord>(() => meetings.HostChatAsync(room, 0, 0, ExpansionCt));
        await ActExpanded(service, "reunioes", room, "abrir");
        await ActExpanded(service, "reunioes", another, "abrir");
        await Assert.ThrowsAsync<InvalidData>(() => meetings.EnterGuestAsync(code, "PalavraTeste123", ExpansionCt));
        var invite = Assert.Single((await meetings.ReadAsync(room, ExpansionCt)).Guests);
        await meetings.AdmitAsync(room, invite.Id, ExpansionCt);
        await Assert.ThrowsAsync<AccessDenied>(() => meetings.EnterGuestAsync(code, "Incorreta", ExpansionCt));
        var entry = await meetings.EnterGuestAsync(code, "PalavraTeste123", ExpansionCt);
        Assert.Null(entry.Media);
        var pass = entry.Pass;
        await Assert.ThrowsAsync<MissingRecord>(() => meetings.GuestChatAsync(pass with { Meeting = another }, 0, 0, ExpansionCt));
        await Assert.ThrowsAsync<MissingRecord>(() => meetings.GuestChatAsync(pass with { Branch = Guid.NewGuid() }, 0, 0, ExpansionCt));
        await Assert.ThrowsAsync<MissingRecord>(() => meetings.GuestChatAsync(pass with { Version = pass.Version - 1 }, 0, 0, ExpansionCt));
        var operation = Guid.NewGuid();
        var sent = await meetings.SendGuestMessageAsync(pass, operation, "  Olá, equipe!  ", ExpansionCt);
        Assert.Equal(("Pessoa convidada", "Ouvinte", "Olá, equipe!"), (sent.Name, sent.Role, sent.Text));
        Assert.Equal(sent.Id, (await meetings.SendGuestMessageAsync(pass, operation, "Olá, equipe!", ExpansionCt)).Id);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => meetings.SendGuestMessageAsync(pass, operation, "Diferente", ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(() => meetings.SendGuestMessageAsync(pass, Guid.NewGuid(), " ", ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(() => meetings.SendGuestMessageAsync(pass, Guid.NewGuid(), new string('a', 501), ExpansionCt));
        Assert.Single((await meetings.HostChatAsync(room, 0, 0, ExpansionCt)).Messages);
        Assert.Empty((await meetings.HostChatAsync(another, 0, 0, ExpansionCt)).Messages);
        await Assert.ThrowsAsync<MissingRecord>(() => meetings.RemoveMessageAsync(another, sent.Id, ExpansionCt));
        await meetings.SetChatPausedAsync(room, true, ExpansionCt);
        Assert.True((await meetings.GuestChatAsync(pass, 0, 0, ExpansionCt)).Paused);
        await Assert.ThrowsAsync<InvalidData>(() => meetings.SendGuestMessageAsync(pass, Guid.NewGuid(), "Teste", ExpansionCt));
        var reply = await meetings.SendHostMessageAsync(room, operation, "Retornamos em breve", ExpansionCt);
        Assert.NotEqual(sent.Id, reply.Id);
        Assert.Equal(reply.Id, Assert.Single((await meetings.GuestChatAsync(pass, sent.Revision, 0, ExpansionCt)).Messages).Id);
        await meetings.SetChatPausedAsync(room, false, ExpansionCt);
        var removed = await meetings.RemoveMessageAsync(room, sent.Id, ExpansionCt);
        Assert.Null(removed.Text);
        Assert.Equal(sent.Position, removed.Position);
        Assert.True(removed.Revision > reply.Revision);
        Assert.Null((await meetings.SendGuestMessageAsync(pass, operation, "Olá, equipe!", ExpansionCt)).Text);
        Assert.Null(Assert.Single((await meetings.GuestChatAsync(pass, reply.Revision, 0, ExpansionCt)).Messages).Text);
        await ActExpanded(service, "reunioes", room, "encerrar");
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<MissingRecord>(() => meetings.GuestChatAsync(pass, 0, 0, ExpansionCt));
        await Assert.ThrowsAsync<MissingRecord>(() => meetings.SendGuestMessageAsync(pass, Guid.NewGuid(), "Fim", ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(() => meetings.SendHostMessageAsync(room, Guid.NewGuid(), "Fim", ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(() => meetings.RemoveMessageAsync(room, reply.Id, ExpansionCt));
        var archive = await meetings.HostChatAsync(room, 0, 0, ExpansionCt);
        Assert.True(archive.Closed);
        Assert.Collection(archive.Messages, first => Assert.Null(first.Text), second => Assert.Equal(reply.Text, second.Text));
        var other = actor.Units.First(unit => unit.BranchId != actor.BranchId);
        var outside = new ExpansionMeetings(db, await SignIn(db, "admin", other.CompanyId, other.BranchId), media);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.HostChatAsync(room, 0, 0, ExpansionCt));
    }

    [Fact]
    public async Task ExpansionVideoChatPagesAndResumesWithPersistedMessages()
    {
        await using var db = Open("videoconferencia");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var product = Products.Find("videoconferencia")!;
        var actor = await SignIn(db, "admin");
        var service = new ExpansionDirectory(db, actor, product, new FileVerification(null, 0, false));
        var meetings = new ExpansionMeetings(db, actor, new(null, null, null));
        var room = await AddExpanded(service, "reunioes", ("nome", "Histórico " + Fresh()));
        await ActExpanded(service, "reunioes", room, "abrir");
        for (int i = 1; i <= 53; i++)
            await meetings.SendHostMessageAsync(room, Guid.NewGuid(), "Mensagem " + i, ExpansionCt);
        db.ChangeTracker.Clear();
        var latest = await meetings.HostChatAsync(room, 0, 0, ExpansionCt);
        Assert.True(latest.More);
        Assert.Equal(Enumerable.Range(4, 50), latest.Messages.Select(m => m.Position));
        var older = await meetings.HostChatAsync(room, 0, latest.Messages[0].Revision, ExpansionCt);
        Assert.False(older.More);
        Assert.Equal(Enumerable.Range(1, 3), older.Messages.Select(m => m.Position));
        var resume = await meetings.HostChatAsync(room, 1, 0, ExpansionCt);
        Assert.True(resume.More);
        Assert.Equal(Enumerable.Range(2, 50), resume.Messages.Select(m => m.Position));
        Assert.Equal(Enumerable.Range(52, 2), (await meetings.HostChatAsync(room, 51, 0, ExpansionCt)).Messages.Select(m => m.Position));
    }

    [Fact]
    public async Task ExpansionOcppChargesMeasuredEnergyOnce()
    {
        await using var db = Open("recarga");
        var access = await SignIn(db,"admin");
        var service = new ExpansionDirectory(db,access,Products.Find("recarga")!,new FileVerification(null,0,false));
        Guid session;
        ChargingDevice station;
        string tag;
        var startedAt = DateTimeOffset.UtcNow;
        var time = startedAt.ToString("O");
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            var facility = await AddExpanded(service,"estacoes",("nome","Estação " + Fresh()),("endereco","Local de teste"),("cidade","Belo Horizonte"));
            var tariff = await AddExpanded(service,"tarifas",("nome","Tarifa " + Fresh()),("valor","2"));
            var connector = await AddExpanded(service,"conectores",("nome","Conector " + Fresh()),("estacao",facility.ToString()),
                ("tarifa",tariff.ToString()),("status","Disponível"),("tipo","CCS2"),("potencia","50"));
            session = await AddExpanded(service,"sessoes",("nome","Motorista fictício " + Fresh()),("estacao",facility.ToString()),
                ("conector",connector.ToString()),("pagamento","Voucher"));
            var request = await service.ReadAsync("sessoes",session,ExpansionCt);
            Assert.Equal("Solicitada",request.Record.State);
            tag = request.Fields["identificadorRecarga"];
            station = new(access.CompanyId,access.BranchId,connector,1);
            await transaction.CommitAsync();
        }
        var gateway = new ExpansionCharging(db);
        async Task<JsonElement> Frame(string operation, object value)
        {
            var reply = await gateway.ReceiveAsync(station, JsonSerializer.Serialize(new object[] {2,Fresh(),operation,value}), ExpansionCt);
            return JsonSerializer.SerializeToElement(reply.Result);
        }
        async Task Notify(string status, DateTimeOffset reportedAt)
            => await Frame("StatusNotification",new { connectorId = 1, status, timestamp = reportedAt.ToString("O") });

        await Notify("Available",startedAt.AddSeconds(-5));
        await Notify("Faulted",startedAt.AddSeconds(-10));
        Assert.Equal("Disponível",(await service.ReadAsync("conectores",station.Connector,ExpansionCt)).Record.State);
        var started = await Frame("StartTransaction",new { connectorId = 1, idTag = tag, meterStart = 1000, timestamp = time });
        var transactionId = started.GetProperty("transactionId").GetInt32();
        Assert.True(transactionId > 0);
        await Notify("Faulted",startedAt.AddSeconds(1));
        await Notify("Available",startedAt.AddSeconds(2));
        Assert.Equal("Em uso",(await service.ReadAsync("conectores",station.Connector,ExpansionCt)).Record.State);
        var sample = new { connectorId = 1, transactionId, meterValue = new[] { new
            { timestamp = time, sampledValue = new[] { new { value = "2100", unit = "Wh" } } } } };
        await Frame("MeterValues", sample);
        var measured = await service.ReadAsync("sessoes",session,ExpansionCt);
        await Frame("MeterValues", sample);
        Assert.Equal(measured.Record.Version,(await service.ReadAsync("sessoes",session,ExpansionCt)).Record.Version);
        await Frame("StopTransaction",new { transactionId, meterStop = 2500, timestamp = time });
        await Frame("StopTransaction",new { transactionId, meterStop = 2500, timestamp = time });
        var closed = await service.ReadAsync("sessoes",session,ExpansionCt);
        Assert.Equal("Encerrada",closed.Record.State);
        Assert.Equal("1.5",closed.Fields["consumo"]);
        var id = session.ToString();
        Assert.Single(await db.ExpansionRecords.Where(row => row.Kind == "transacoes" && row.Data.Contains(id)).ToListAsync());
    }
}
