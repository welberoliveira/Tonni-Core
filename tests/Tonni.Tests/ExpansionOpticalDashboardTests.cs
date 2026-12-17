using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static Task<OpticalView> Optic(ExpansionDirectory d,string key,params (string Key,string Value)[] args) =>
        ExpansionOpticalViews.ReadAsync(d,key,args.ToDictionary(x=>x.Key,x=>x.Value),ExpansionCt);
    private static string OpticalDay(int days=0) => DateTime.Today.AddDays(days).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    private static async Task<string> StockedFrame(ExpansionDirectory d,string token)
    {
        var product=(await AddExpanded(d,"produtos",("nome","Armação "+token),("tipo","Armação"),("status","Ativo"),
            ("valor","100"),("minimo","4"),("validade",OpticalDay(12)),("custo","50"))).ToString();
        var count=await AddExpanded(d,"inventarios",("nome","Balanço "+token),("produto",product),("data",OpticalDay()),
            ("quantidade","5"),("motivo","Contagem inicial"));
        await ActExpanded(d,"inventarios",count,"ajustar");
        return product;
    }

    [Fact]
    public async Task ExpansionOpticsSaleReconcilesDashboardStockCreditCashAndCommission()
    {
        await using var db=Open("oticas");
        await using var transaction=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var stamp=Fresh();
        var client=(await AddExpanded(d,"clientes",("nome","Cliente "+stamp),("tipo","Física"),("status","Ativo"))).ToString();
        var seller=(await AddExpanded(d,"equipe",("nome","Vendedor "+stamp),("cargo","Consultor"),("comissao","5"),("status","Ativo"))).ToString();
        var product=await StockedFrame(d,stamp);
        Task<Guid> Credit(int days,string amount) => AddExpanded(d,"cashback",("nome","Crédito "+Fresh()),("cliente",client),
            ("valor",amount),("validade",OpticalDay(days)),("tipo","Crédito"),("status","Disponível"));
        var later=await Credit(15,"30");
        var first=await Credit(1,"20");
        var before=await Optic(d,"painel-loja");
        var sale=await AddExpanded(d,"vendas",("nome","Venda "+stamp),("cliente",client),("produto",product),("quantidade","2"),
            ("vendedor",seller),("descontoPct","10"),("desconto","2"),("acrescimoPct","5"),("acrescimo","1"),
            ("credito","25"),("novoCashback","4"),("meio","Pix"));
        await ActExpanded(d,"vendas",sale,"confirmar-venda");
        var receipt=await d.ReadAsync("vendas",sale,ExpansionCt);
        Assert.Equal("200",receipt.Fields["bruto"]);
        Assert.Equal("189",receipt.Fields["valor"]);
        Assert.Equal("164",receipt.Fields["recebivel"]);
        Assert.Equal("Usado",(await d.ReadAsync("cashback",first,ExpansionCt)).Record.State);
        var reduced=await d.ReadAsync("cashback",later,ExpansionCt);
        Assert.Equal("25",reduced.Fields["saldo"]);
        Assert.False(d.MayManage(d.Resolve("cashback"),reduced.Record));
        Assert.True(await db.ExpansionRecords.AnyAsync(r=>r.Kind=="cashback" && r.Data.Contains(sale.ToString()) && r.Name.Contains(stamp)));
        var after=await Optic(d,"painel-loja");
        Assert.Equal(before.Periods[0].Sales+189,after.Periods[0].Sales);
        Assert.Equal(before.Periods[0].Count+1,after.Periods[0].Count);
        Assert.Equal(before.Periods[1],after.Periods[1]);
        Assert.Equal(before.Periods[2],after.Periods[2]);
        Assert.DoesNotContain(after.Cards,c=>c.Key=="receita");
        Assert.Single((await Optic(d,"notificacoes",("tipo","minimo"),("q",stamp))).Rows);
        Assert.Single((await Optic(d,"validade-produtos",("horizonte","30"),("q",stamp))).Rows);
        Assert.Empty((await Optic(d,"produtos-sem-giro",("q",stamp))).Rows);
        var stock=Assert.Single((await Optic(d,"relatorio-estoque",("q",stamp))).Rows);
        Assert.Equal("3",stock.Cells[3]);
        Assert.Equal("2",stock.Cells[^1]);
        Assert.Equal("2",Assert.Single((await Optic(d,"produtos-vendidos",("produto",product))).Rows).Cells[1]);
        Assert.Contains("164,00",Assert.Single((await Optic(d,"extrato-financeiro",("q",stamp))).Rows).Cells[^2]);
        var summary=Assert.Single((await Optic(d,"relatorio-caixas",("q",stamp),("modelo","Consolidado por forma de pagamento"))).Rows);
        Assert.Equal("Pix",summary.Cells[0]);
        Assert.Contains("164,00",summary.Cells[^1]);
        var sales=await Optic(d,"relatorio-vendas",("q",stamp),("agrupar","Mês"));
        Assert.Equal(2,sales.Rows.Count);
        Assert.Contains("189,00",sales.Rows[^1].Cells[^3]);
        Assert.Contains("164,00",sales.Rows[^1].Cells[^1]);
        Assert.Contains("10,00",Assert.Single((await Optic(d,"relatorio-comissoes",("q",stamp))).Rows).Cells[^1]);
        await Assert.ThrowsAsync<InvalidData>(()=>Optic(d,"relatorio-vendas",("de",OpticalDay()),("ate",OpticalDay(-1))));
    }

    [Fact]
    public async Task ExpansionOpticsCreditBelongsToTheClientAndMustBeCurrentBeforeStockLeaves()
    {
        await using var db=Open("oticas");
        await using var transaction=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var stamp=Fresh();
        var product=await StockedFrame(d,stamp);
        async Task<string> Client() => (await AddExpanded(d,"clientes",("nome","Cliente "+Fresh()),("tipo","Física"),("status","Ativo"))).ToString();
        var client=await Client();
        Task<Guid> Credit(string id,int day) => AddExpanded(d,"cashback",("nome","Crédito "+Fresh()),("cliente",id),
            ("valor","100"),("validade",OpticalDay(day)),("tipo","Crédito"),("status","Disponível"));
        await Credit(await Client(),1);
        await Credit(client,-1);
        var sale=await AddExpanded(d,"vendas",("nome","Venda "+stamp),("cliente",client),("produto",product),("quantidade","1"),
            ("credito","100"),("meio","Pix"));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"vendas",sale,"confirmar-venda"));
        Assert.Equal("5",Assert.Single((await Optic(d,"estoque",("q",stamp))).Rows).Cells[3]);
        Assert.Equal("Rascunho",(await d.ReadAsync("vendas",sale,ExpansionCt)).Record.State);
        await Credit(client,0);
        await ActExpanded(d,"vendas",sale,"confirmar-venda");
        Assert.Equal("0",(await d.ReadAsync("vendas",sale,ExpansionCt)).Fields["recebivel"]);
        Assert.Empty((await Optic(d,"extrato-financeiro",("q",stamp))).Rows);
        Assert.Empty((await Optic(d,"relatorio-receber",("q",stamp))).Rows);
        Assert.Equal("4",Assert.Single((await Optic(d,"estoque",("q",stamp))).Rows).Cells[3]);
    }

    [Fact]
    public async Task ExpansionOpticsReceivableForecastCountsPartialPaymentOnlyOnce()
    {
        await using var db=Open("oticas");
        await using var transaction=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var stamp=Fresh();
        var client=await AddExpanded(d,"clientes",("nome","Cliente "+stamp),("tipo","Física"),("status","Ativo"));
        var service=await AddExpanded(d,"produtos",("nome","Serviço "+stamp),("tipo","Serviço"),("status","Ativo"),("semEstoque","true"),("valor","90.01"));
        var sale=await AddExpanded(d,"vendas",("nome","Serviço "+stamp),("cliente",client.ToString()),("produto",service.ToString()),
            ("quantidade","1"),("meio","Crediário"),("parcelas","2"),("primeiroVencimento",OpticalDay(1)));
        await ActExpanded(d,"vendas",sale,"confirmar-venda");
        Assert.Empty((await Optic(d,"estoque",("q",stamp))).Rows);
        var titles=await Optic(d,"relatorio-receber",("q",stamp),("situacao","abertos"));
        Assert.Equal(2,titles.Rows.Count);
        var first=Assert.Single((await Optic(d,"relatorio-receber",("q",stamp),("situacao","semana"))).Rows);
        Assert.Contains("45,01",first.Cells[5]);
        var title=Guid.Parse(first.Url!.Split('/')[1]);
        Assert.False(d.MayManage(d.Resolve("receber"),(await d.ReadAsync("receber",title,ExpansionCt)).Record));
        await ActExpanded(d,"receber",title,"liquidar",("valor","20"),("data",OpticalDay()),("meio","Pix"),("destino","Manter na parcela atual"));
        var partial=Assert.Single((await Optic(d,"relatorio-receber",("q",stamp),("situacao","Parcial"))).Rows);
        Assert.Contains("25,01",partial.Cells[5]);
        var flow=await Optic(d,"fluxo-financeiro",("q",stamp),("agrupar","Mês"));
        Assert.Contains("90,01",flow.Hint);
        var result=Assert.Single((await Optic(d,"resultado",("q",stamp))).Rows);
        Assert.Contains("20,00",result.Cells[3]);
        Assert.Contains("70,01",result.Cells[4]);
        Assert.Contains("90,01",result.Cells[6]);
    }

    [Fact]
    public async Task ExpansionOpticsChecksRepeatedItemsBeforeChangingStockAndRemembersTheirPrices()
    {
        await using var db=Open("oticas");
        await using var transaction=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var stamp=Fresh();
        var product=await StockedFrame(d,stamp);
        var client=await AddExpanded(d,"clientes",("nome","Cliente "+stamp),("tipo","Física"),("status","Ativo"));
        Task<Guid> Draft(string qty) => d.SaveAsync("vendas",null,ExpansionValues(("nome","Pedido "+stamp),("cliente",client.ToString()),
            ("quantidade","1"),("meio","Pix")) with { Grids=new() { ["itensRascunho"]=[
                new() { ["produto"]=product, ["quantidade"]="2", ["preco"]="80", ["desconto"]="5" },
                new() { ["produto"]=product, ["quantidade"]=qty, ["preco"]="60", ["acrescimo"]="2" }
            ] } },[],ExpansionCt);
        var tooMany=await Draft("4");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"vendas",tooMany,"confirmar-venda"));
        var sale=await Draft("1");
        await ActExpanded(d,"vendas",sale,"confirmar-venda");
        Assert.Equal("2",Assert.Single((await Optic(d,"estoque",("q",stamp))).Rows).Cells[1]);
        Assert.Equal("217",(await d.ReadAsync("vendas",sale,ExpansionCt)).Fields["valor"]);
        var item=Assert.Single((await Optic(d,"produtos-vendidos",("produto",product))).Rows);
        Assert.Equal("3",item.Cells[1]);
        Assert.Contains("217,00",item.Cells[2]);
    }

    [Fact]
    public async Task ExpansionOpticsBirthdayAndAlertsRespectCalendarAndBranch()
    {
        await using var db=Open("oticas");
        await using var transaction=await db.Database.BeginTransactionAsync();
        var a=await SignIn(db,"admin");
        var product=Products.Find("oticas")!;
        var d=new ExpansionDirectory(db,a,product,new FileVerification(null,0,false));
        var stamp=Fresh();
        foreach(var day in new[]{"2000-12-31","2000-01-01","2000-02-29"})
            await AddExpanded(d,"clientes",("nome",stamp+day),("tipo","Física"),("status","Ativo"),("nasc",day));
        var period=await Optic(d,"aniversarios",("q",stamp),("de","2026-12-31"),("ate","2027-01-01"));
        Assert.Equal(2,period.Rows.Count);
        Assert.Equal("01/01/2027",period.Rows[1].Cells[2]);
        Assert.Single((await Optic(d,"aniversarios",("q",stamp),("de","2027-02-28"),("ate","2027-02-28"))).Rows);
        await Assert.ThrowsAsync<AccessDenied>(()=>Optic(d,"livro-receitas"));
        await Assert.ThrowsAsync<AccessDenied>(()=>Optic(d,"receitas-vencidas"));
        var other=a.Units.First(unit=>unit.BranchId!=a.BranchId && unit.CompanyId==a.CompanyId && unit.Can(Permission.Clients));
        var access=await SignIn(db,"admin",a.CompanyId,other.BranchId);
        var branch=new ExpansionDirectory(db,access,product,new FileVerification(null,0,false));
        Assert.Empty((await Optic(branch,"aniversarios",("q",stamp),("de","2026-12-31"),("ate","2027-01-01"))).Rows);
    }
}
