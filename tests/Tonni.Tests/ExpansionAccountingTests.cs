using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static TonniDb AccountingDb() => Open("contabilidade");

    private static async Task<string> FirmAsync(ExpansionDirectory service) =>
        (await AddExpanded(service,"empresas",("nome","Empresa " + Fresh()),("cnpj","00.000.000/0001-00"),
            ("regime","Simples Nacional"))).ToString();

    private static async Task<string> BankAsync(ExpansionDirectory service,string company) =>
        (await AddExpanded(service,"contas-bancarias",("empresa",company),("tipo","Corrente"),("nome","Banco " + Fresh()),
            ("numero",Fresh()),("inicial","-12.30"))).ToString();

    private static Task<Guid> StatementAsync(ExpansionDirectory service,string company,string bank,string body,string file = "conta.csv") =>
        service.SaveAsync("importacoes",null,ExpansionValues(("empresa",company),("nome",Fresh()),("contaBancaria",bank)),
            [new("arquivo",file,Encoding.UTF8.GetBytes("Data;Tipo;Descrição;Valor;Identificador\n"+body))],ExpansionCt);

    private static Task<AccountingView> BookAsync(ExpansionDirectory service,string key,AccountingFilter filter) =>
        ExpansionAccountingViews.ReadAsync(service,key,filter,ExpansionCt);

    private static async Task<Guid> TitleAsync(ExpansionDirectory service,string company,string type,string amount)
    {
        var title = await AddExpanded(service,"financeiro",("nome",Fresh()),("empresa",company),("tipo",type),
            ("data","2026-12-11"),("valor",amount));
        await ActExpanded(service,"financeiro",title,"liquidar-titulo",("liquidacao","2026-12-14"));
        return title;
    }

    private const string StatementRows = "13/12/2026;Crédito;\"PIX; teste\";80,75;abc\n2026-12-14;D;Tarifa;8.45;xyz";

    [Fact]
    public async Task ExpansionAccountingImportsOnlyAfterReviewAndCancelsTheWholeStatement()
    {
        await using var db = AccountingDb();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"contabilidade");
        var company = await FirmAsync(service);
        var bank = await BankAsync(service,company);
        var query = new AccountingFilter(company,Bank:bank);
        var batch = await StatementAsync(service,company,bank,StatementRows,"extrato.txt");
        var preview = await service.ReadAsync("importacoes",batch,ExpansionCt);
        Assert.Equal("PIX; teste",AccountingStatementLine.Preview(preview.Fields)[0].Description);
        Assert.Empty((await BookAsync(service,"conciliacao",query)).Lines);
        var request = ExpansionValues() with { Version=preview.Record.Version };
        for (var i=0; i<2; i++)
            Assert.Equal(batch,await service.ActAsync("importacoes",batch,"importar",request,[],ExpansionCt));
        var all = await BookAsync(service,"conciliacao",query);
        Assert.Equal(2,all.Lines.Count);
        Assert.Equal(new decimal[] { 80.75m,8.45m,60m },all.Totals.Select(t=>t.Value).ToArray());
        Assert.All(all.Lines,l => Assert.False(l.Editable));
        var filtered = await BookAsync(service,"conciliacao",query with { Start="2026-12-14",Type="Débito" });
        var debit = Assert.Single(filtered.Lines).Id!.Value;
        Assert.Equal(60m,filtered.Totals.Last().Value);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"conciliacao",debit,"arquivar"));
        var title = await TitleAsync(service,company,"A pagar","8.45");
        await ActExpanded(service,"conciliacao",debit,"conciliar-titulo",("titulo",title.ToString()));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"importacoes",batch,"cancelar-importacao",("motivo","Revisar")));
        Assert.Equal(2,(await BookAsync(service,"conciliacao",query)).Lines.Count);
        await ActExpanded(service,"conciliacao",debit,"desconciliar",("motivo","Revisão"));
        await ActExpanded(service,"importacoes",batch,"cancelar-importacao",("motivo","Reprocessar"));
        var cancelled = await BookAsync(service,"conciliacao",query);
        Assert.Empty(cancelled.Lines);
        Assert.Equal(-12.30m,cancelled.Totals.Last().Value);
        Assert.True((await service.ReadAsync("conciliacao",debit,ExpansionCt)).Record.Archived);
    }

    [Fact]
    public async Task ExpansionAccountingRejectsInvalidAndDuplicateRowsWithoutPartialImport()
    {
        await using var db = AccountingDb();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"contabilidade");
        var company = await FirmAsync(service);
        var bank = await BankAsync(service,company);
        foreach (var bad in new[]{"31/02/2026;C;Teste;20;x","14/12/2026;D;Teste;-1;x","14/12/2026;D;Outro;1;ABC",
            "14/12/2026;D;Teste;1,001;x","14/12/2026;D;Teste;1","14/12/2026;X;Teste;1;x","14/12/2026;D;\"aberto;1;x"})
            await Assert.ThrowsAsync<InvalidData>(() => StatementAsync(service,company,bank,StatementRows+"\n"+bad));
        await Assert.ThrowsAsync<InvalidData>(() => StatementAsync(service,company,bank,StatementRows,"extrato.pdf"));
        var first = await StatementAsync(service,company,bank,StatementRows);
        await ActExpanded(service,"importacoes",first,"importar");
        var overlapping = await StatementAsync(service,company,bank,"14/12/2026;D;Outro;5;extra\n14/12/2026;D;Tarifa;8,45;xyz");
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(service,"importacoes",overlapping,"importar"));
        Assert.Equal("Em revisão",(await service.ReadAsync("importacoes",overlapping,ExpansionCt)).Record.State);
        Assert.Equal(2,(await BookAsync(service,"conciliacao",new(company,Bank:bank))).Lines.Count);
        Assert.Equal(2,(await BookAsync(service,"contas-bancarias",new(company))).Lines.Single().Cells.Count(x=>x.Contains("R$")));
        var second = await BankAsync(service,company);
        await ActExpanded(service,"importacoes",await StatementAsync(service,company,second,StatementRows),"importar");
        Assert.Equal(2,(await BookAsync(service,"conciliacao",new(company,Bank:second))).Lines.Count);
    }

    [Fact]
    public async Task ExpansionAccountingMatchesOnlyAnUnlinkedSettlementOfSameCompanyDirectionAndValue()
    {
        await using var db = AccountingDb();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"contabilidade");
        var firm = await FirmAsync(service);
        var other = await FirmAsync(service);
        var bank = await BankAsync(service,firm);
        Task<Guid> Insert(string company) => AddExpanded(service,"conciliacao",("nome",Fresh()),("empresa",company),
            ("contaBancaria",bank),("tipo","Crédito"),("data","2026-12-14"),("valor","80"));
        await Assert.ThrowsAsync<InvalidData>(() => Insert(other));
        var item = await Insert(firm);
        var matched = await TitleAsync(service,firm,"A receber","80");
        foreach (var incorrect in new[]{await TitleAsync(service,firm,"A pagar","80"),await TitleAsync(service,other,"A receber","80"),
            await TitleAsync(service,firm,"A receber","81")})
            await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(service,"conciliacao",item,"conciliar-titulo",("titulo",incorrect.ToString())));
        var candidates = await ExpansionAccountingViews.MatchesAsync(service,await service.ReadAsync("conciliacao",item,ExpansionCt),ExpansionCt);
        Assert.Equal(matched.ToString(),Assert.Single(candidates).Value);
        await ActExpanded(service,"conciliacao",item,"conciliar-titulo",("titulo",matched.ToString()));
        var extra = await Insert(firm);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"conciliacao",extra,"conciliar-titulo",("titulo",matched.ToString())));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"financeiro",matched,"reabrir-titulo",("motivo","Revisar")));
        await ActExpanded(service,"conciliacao",item,"desconciliar",("motivo","Revisar"));
        await ActExpanded(service,"financeiro",matched,"reabrir-titulo",("motivo","Revisar"));
        var title = await service.ReadAsync("financeiro",matched,ExpansionCt);
        Assert.Equal("Em aberto",title.Record.State);
        Assert.False(title.Fields.ContainsKey("conciliacao"));
    }

    [Fact]
    public async Task ExpansionAccountingClosedMonthBlocksWholeBatchChangesAndReversal()
    {
        await using var db = AccountingDb();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"contabilidade");
        var firm = await FirmAsync(service);
        var bank = await BankAsync(service,firm);
        var manual = await AddExpanded(service,"conciliacao",("nome",Fresh()),("empresa",firm),("contaBancaria",bank),
            ("tipo","Débito"),("data","2026-12-03"),("valor","3.25"));
        var batch = await StatementAsync(service,firm,bank,"01/11/2026;C;Novembro;30;nov\n01/12/2026;D;Dezembro;4;dez");
        var close = await AddExpanded(service,"fechamentos",("nome",Fresh()),("empresa",firm),("competencia","2026-12"));
        await ActExpanded(service,"fechamentos",close,"fechar");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"importacoes",batch,"importar"));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"conciliacao",manual,"arquivar"));
        var detail = await service.ReadAsync("conciliacao",manual,ExpansionCt);
        detail.Fields["data"] = "2026-11-01";
        await Assert.ThrowsAsync<InvalidData>(()=>service.SaveAsync("conciliacao",manual,
            new(Guid.NewGuid(),detail.Record.Version,detail.Fields),[],ExpansionCt));
        Assert.Single((await BookAsync(service,"conciliacao",new(firm))).Lines);
        var year = Assert.Single((await BookAsync(service,"encerramento",new(firm,Year:"2026"))).Lines);
        Assert.Equal("1 / 12",year.Cells[5]);
        await ActExpanded(service,"fechamentos",close,"reabrir",("motivo","Correção"));
        await ActExpanded(service,"importacoes",batch,"importar");
        Assert.Equal(3,(await BookAsync(service,"conciliacao",new(firm))).Lines.Count);
        await ActExpanded(service,"fechamentos",close,"fechar");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"importacoes",batch,"cancelar-importacao",("motivo","Rever")));
    }

    [Fact]
    public async Task ExpansionAccountingThirdPartyRoleAndCompanyStayConsistentAfterLinking()
    {
        await using var db = AccountingDb();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"contabilidade");
        var firm = await FirmAsync(service);
        var client = await AddExpanded(service,"terceiros",("empresa",firm),("nome",Fresh()),("tipo","Cliente"),("pessoa","Física"),("uf","mg"));
        Task<Guid> New(string company,string type) => AddExpanded(service,"financeiro",("empresa",company),("tipo",type),
            ("nome",Fresh()),("terceiro",client.ToString()),("valor","20"),("data","2026-12-15"));
        await Assert.ThrowsAsync<InvalidData>(() => New(firm,"A pagar"));
        var other = await FirmAsync(service);
        await Assert.ThrowsAsync<InvalidData>(() => New(other,"A receber"));
        await New(firm,"A receber");
        var party = await service.ReadAsync("terceiros",client,ExpansionCt);
        Assert.Equal("MG",party.Fields["uf"]);
        party.Fields["tipo"] = "Fornecedor";
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync("terceiros",client,new(Guid.NewGuid(),party.Record.Version,party.Fields),[],ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"terceiros",client,"arquivar"));
        Assert.Single((await BookAsync(service,"financeiro",new(firm,Type:"A receber"))).Lines);
        Assert.Empty((await BookAsync(service,"terceiros",new(firm,Type:"Fornecedor"))).Lines);
    }

    [Fact]
    public async Task ExpansionAccountingProvisionAndReversalReachLedgerOpeningIncomeBalanceAndAnnualClose()
    {
        await using var db = AccountingDb();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"contabilidade");
        var firm = await FirmAsync(service);
        Task<Guid> Account(string nature) => AddExpanded(service,"contas",("nome",nature+Fresh()),("codigo",Fresh()),("natureza",nature));
        var expense = (await Account("Despesa")).ToString();
        var debt = (await Account("Passivo")).ToString();
        var bank = (await Account("Ativo")).ToString();
        var revenue = (await Account("Receita")).ToString();
        await AddExpanded(service,"lancamentos",("nome","Venda"),("empresa",firm),("debito",bank),("credito",revenue),
            ("valorDebito","130"),("valorCredito","130"),("data","2026-11-10"),("competencia","2026-11"));
        var estimate = await AddExpanded(service,"provisoes",("empresa",firm),("tipo","Férias"),("nome","Provisão"),
            ("valor","30"),("data","2026-12-01"),("debito",expense));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"provisoes",estimate,"provisionar",("credito",bank)));
        await ActExpanded(service,"provisoes",estimate,"provisionar",("credito",debt));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"provisoes",estimate,"provisionar",("credito",debt)));
        var entry = Guid.Parse((await service.ReadAsync("provisoes",estimate,ExpansionCt)).Fields["lancamento"]);
        var month = new AccountingFilter(firm,"2026-12-01","2026-12-31");
        Assert.Equal(new decimal[]{130,130,0},(await BookAsync(service,"balanco",month)).Totals.Select(x=>x.Value).ToArray());
        Assert.Equal(-30,(await BookAsync(service,"dre",month)).Totals.Last().Value);
        var carry = Assert.Single((await BookAsync(service,"razao",month with {Account=bank})).Lines);
        Assert.Equal(ExpansionAccountingViews.Money(130),carry.Cells[4]);
        Assert.Equal(ExpansionAccountingViews.Money(100),Assert.Single((await BookAsync(service,"encerramento",new(firm,Year:"2026"))).Lines).Cells[4]);
        await ActExpanded(service,"lancamentos",entry,"estornar",("data","2026-12-02"),("motivo","Retificação"));
        Assert.Equal("Estornada",(await service.ReadAsync("provisoes",estimate,ExpansionCt)).Record.State);
        Assert.Equal(0,(await BookAsync(service,"dre",month)).Totals.Last().Value);
        Assert.Equal(2,(await BookAsync(service,"diario",month)).Lines.Count);
        Assert.Equal(0,(await BookAsync(service,"balanco",month)).Totals.Last().Value);
        await Assert.ThrowsAsync<InvalidData>(() => BookAsync(service,"razao",new(firm,"2026-12-03","2026-12-02")));
    }

    [Fact]
    public async Task ExpansionAccountingTaxWorksheetRoundsAndLinksOnlyOneObligation()
    {
        await using var db = AccountingDb();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"contabilidade");
        var firm = await FirmAsync(service);
        Task<Guid> Tax(string deduction) => AddExpanded(service,"impostos",("empresa",firm),("nome","Simulação"),("competencia","2026-11"),
            ("base","101"),("aliquota","2.5"),("deducao",deduction),("vencimento","2026-12-06"));
        await Assert.ThrowsAsync<InvalidData>(()=>Tax("3"));
        var tax = await Tax("0.5");
        Assert.Empty((await BookAsync(service,"relatorio-impostos",new(firm))).Lines);
        await ActExpanded(service,"impostos",tax,"apurar");
        var again = await Tax("0.5");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"impostos",again,"apurar"));
        var obligation = Guid.Parse((await service.ReadAsync("impostos",tax,ExpansionCt)).Fields["obrigacao"]);
        var detail = await service.ReadAsync("obrigacoes",obligation,ExpansionCt);
        Assert.False(service.MayManage(service.Resolve("obrigacoes"),detail.Record));
        Assert.Equal("2.03",detail.Fields["valor"]);
        await ActExpanded(service,"obrigacoes",obligation,"concluir-obrigacao");
        var view = await BookAsync(service,"relatorio-impostos",new(firm,"2026-12-06","2026-12-06"));
        Assert.Equal("Concluído",Assert.Single(view.Lines).Cells.Last());
        Assert.Equal(2.03m,Assert.Single(view.Totals).Value);
    }

    [Fact]
    public async Task ExpansionAccountingCostCenterRejectsCyclesWrongLevelsAndCrossCompanyReferences()
    {
        await using var db = AccountingDb();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"contabilidade");
        var firm = await FirmAsync(service);
        var other = await FirmAsync(service);
        Task<Guid> Center(string owner,string parent="",string level="") => AddExpanded(service,"centros",
            ("nome",Fresh()),("codigo",Fresh()),("empresa",owner),("centroPai",parent),("nivel",level));
        var root = await Center(firm);
        var child = await Center(firm,root.ToString());
        await Assert.ThrowsAsync<InvalidData>(()=>Center(other,root.ToString()));
        await Assert.ThrowsAsync<InvalidData>(()=>Center(firm,root.ToString(),"3"));
        var top = await service.ReadAsync("centros",root,ExpansionCt);
        top.Fields["centroPai"] = child.ToString();
        top.Fields.Remove("nivel");
        await Assert.ThrowsAsync<InvalidData>(()=>service.SaveAsync("centros",root,new(Guid.NewGuid(),top.Record.Version,top.Fields),[],ExpansionCt));
        var current = child;
        for (var i = 3; i <= 5; i++) current = await Center(firm,current.ToString());
        Assert.Equal("5",(await service.ReadAsync("centros",current,ExpansionCt)).Fields["nivel"]);
        await Assert.ThrowsAsync<InvalidData>(()=>Center(firm,current.ToString()));
    }

    [Fact]
    public async Task ExpansionAccountingSplitsMultipleEntriesAndReversesAllAmountsAndSubtotals()
    {
        await using var db = AccountingDb();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"contabilidade");
        var firm = await FirmAsync(service);
        var center = await AddExpanded(service,"centros",("empresa",firm),("codigo","01"),("nome","Comercial"));
        var root = await AddExpanded(service,"contas",("nome","Receitas"),("codigo",Fresh()),("tipoConta","Sintética"),("natureza","Receita"));
        var bank = await AddExpanded(service,"contas",("nome","Banco"),("codigo",Fresh()),("natureza","Ativo"));
        var first = await AddExpanded(service,"contas",("nome","Venda"),("codigo",Fresh()),("natureza","Receita"));
        var extra = await AddExpanded(service,"contas",("nome","Serviço"),("codigo",Fresh()),("natureza","Receita"),("contaSuperior",root.ToString()));
        var draft = ExpansionValues(("empresa",firm),("nome","Composição"),("centroCusto",center.ToString()),
            ("data","2026-11-10"),("competencia","2026-11"),("debito",bank.ToString()),("credito",first.ToString()),
            ("valorDebito","120"),("valorCredito","80")) with
        {
            Grids = new() { ["partidas"] = [new() { ["conta"]=extra.ToString(), ["tipo"]="Crédito", ["valor"]="39.99" }] }
        };
        await Assert.ThrowsAsync<InvalidData>(()=>service.SaveAsync("lancamentos",null,draft,[],ExpansionCt));
        draft.Grids!["partidas"][0]["valor"]="40";
        var posting = await service.SaveAsync("lancamentos",null,draft,[],ExpansionCt);
        var view = await BookAsync(service,"diario",new(firm));
        Assert.Equal("Comercial",Assert.Single(view.Lines).Cells[4]);
        Assert.Equal(new decimal[]{120,120,0},view.Totals.Select(x=>x.Value).ToArray());
        Assert.Equal(120,(await BookAsync(service,"dre",new(firm))).Totals.Last().Value);
        Assert.Equal(-40,Assert.Single((await BookAsync(service,"balancete",new(firm))).Report,x=>x.Label.EndsWith("(subtotal)",StringComparison.Ordinal)).Balance);
        await ActExpanded(service,"lancamentos",posting,"estornar",("data","2026-11-11"),("motivo","Revisão"));
        Assert.Equal(0,(await BookAsync(service,"dre",new(firm))).Totals.Last().Value);
        Assert.All((await BookAsync(service,"balancete",new(firm))).Report,row=>Assert.Equal(0,row.Balance));
        Assert.Equal(0,(await BookAsync(service,"razao",new(firm,Account:extra.ToString()))).Report.Last().Balance);
        Assert.Equal(240,(await BookAsync(service,"diario",new(firm))).Totals.First().Value);
    }

    [Fact]
    public async Task ExpansionAccountingPanelSeparatesCompanyBankPositionMonthlyDataAndProjection()
    {
        await using var db = AccountingDb();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"contabilidade");
        var firm = await FirmAsync(service);
        var other = await FirmAsync(service);
        var bank = await BankAsync(service,firm);
        await BankAsync(service,other);
        var batch = await StatementAsync(service,firm,bank,StatementRows);
        await ActExpanded(service,"importacoes",batch,"importar");
        foreach (var company in new[] {firm,other})
            await AddExpanded(service,"financeiro",("empresa",company),("tipo","A receber"),("nome",Fresh()),
                ("valor","25.50"),("data","2026-12-10"));
        await TitleAsync(service,firm,"A pagar","20");
        var quarter = await BookAsync(service,"painel-contabil",new(firm,Month:"2026-12",Months:"3"));
        var panel = Assert.IsType<AccountingPanel>(quarter.Panel);
        Assert.Equal(3,panel.Periods.Count);
        Assert.Equal("2026-10",panel.Periods[0].Month);
        Assert.Equal(2,Assert.Single(panel.Clients).PendingMovements);
        Assert.Equal((60m,25.50m,0m),(panel.Cash,panel.Incoming,panel.Outgoing));
        var previous = await BookAsync(service,"painel-contabil",new(firm,Month:"2026-11",Months:"1"));
        Assert.Equal(-12.30m,previous.Panel!.Cash);
        Assert.Equal(0m,previous.Panel.Incoming);
        await Assert.ThrowsAsync<InvalidData>(() => BookAsync(service,"painel-contabil",new(firm,Month:"2026-13")));
        await Assert.ThrowsAsync<InvalidData>(() => BookAsync(service,"painel-contabil",new(firm,Months:"40")));
    }

    [Fact]
    public async Task ExpansionAccountingDeniesCrossBranchAndNonFinancialAccess()
    {
        await using var db = AccountingDb();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var staff = await SignIn(db,"tecnico");
        var admin = await SignIn(db,"admin",staff.CompanyId,staff.BranchId);
        var product = Products.Find("contabilidade")!;
        var files = new FileVerification(null,0,false);
        var restricted = new ExpansionDirectory(db,staff,product,files);
        var service = new ExpansionDirectory(db,admin,product,files);
        var company = await FirmAsync(service);
        var bank = await BankAsync(service,company);
        var preview = await StatementAsync(service,company,bank,StatementRows);
        foreach (var resource in new[]{"terceiros","contas-bancarias","impostos","provisoes","importacoes","relatorios-contabeis","balanco","encerramento","relatorio-impostos","painel-contabil",
            "convites-contabeis","central-escritorio","importar-carteira","mensagens-contabeis","catalogo-contabil","encontros",
            "preferencias-contabeis","copias-contabeis"})
            Assert.Throws<AccessDenied>(()=>restricted.Resolve(resource));
        await Assert.ThrowsAsync<AccessDenied>(()=>BookAsync(restricted,"conciliacao",new(company)));
        var other = admin.Units.First(x=> x.BranchId != admin.BranchId && x.Active && x.Can(Permission.Finance));
        var elsewhere = new ExpansionDirectory(db,await SignIn(db,"admin",other.CompanyId,other.BranchId),product,files);
        await Assert.ThrowsAsync<MissingRecord>(()=>elsewhere.ReadAsync("importacoes",preview,ExpansionCt));
        Assert.Empty((await BookAsync(elsewhere,"contas-bancarias",new(company))).Lines);
    }
}
