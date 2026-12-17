using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static string StockDay(int offset=0)=>DateTime.Today.AddDays(offset).ToString("yyyy-MM-dd");
    private static Task<Guid> StockProduct(ExpansionDirectory d,string sku,string policy="FIFO") =>
        AddExpanded(d,"produtos",("nome","Produto "+sku),("sku",sku),("unidade","UN"),("ordem",policy));
    private static Task<Guid> StockLot(ExpansionDirectory d,Guid customer,Guid product,string batch,int quantity,int remaining,
        int start=0,Guid? place=null) => AddExpanded(d,"recebimento",("depositante",customer.ToString()),("produto",product.ToString()),
            ("lote",batch),("data",StockDay(start)),("quantidade",quantity.ToString()),("validade",StockDay(remaining)),
            ("local","A-10"),("enderecoEstoque",place?.ToString()??""));
    private static async Task<WarehousePreview> PreviewStock(ExpansionDirectory d,IDataProtectionProvider keys,string target,
        string text,Guid? customer=null,string filename="pedidos.csv")
    {
        var raw=Encoding.UTF8.GetBytes(text);
        using var data=new MemoryStream(raw);
        return await d.PreviewWarehouseAsync(target,customer,new(filename,data,data.Length),keys,ExpansionCt);
    }

    [Fact]
    public async Task ExpansionWarehouseCatalogKeepsStockAndPlacesConsistent()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var code=Fresh();
        var product=await StockProduct(d,code,"FEFO");
        await Assert.ThrowsAsync<InvalidData>(()=>StockProduct(d,code.ToUpperInvariant()));
        await Assert.ThrowsAsync<InvalidData>(()=>AddExpanded(d,"produtos",("nome","Inválido"),("unidade","KG"),("sku",Fresh()),
            ("minimo","2"),("maximo","1")));
        Assert.Equal(product,Assert.Single((await d.ListAsync("produtos",code,1,ExpansionCt)).Items).Id);
        var owner=await AddExpanded(d,"depositantes",("nome",Fresh()));
        var depot=await AddExpanded(d,"armazens",("nome","Matriz "+code),("codigo",code),("capacidade","40"));
        Task<Guid> Location(string value)=>AddExpanded(d,"enderecos",("nome",value),("armazem",depot.ToString()),("capacidade","10"));
        var a=await Location("A-01");
        var b=await Location("B-01");
        await Assert.ThrowsAsync<InvalidData>(()=>Location("a-01"));
        await Assert.ThrowsAsync<InvalidData>(()=>AddExpanded(d,"recebimento",("produto",product.ToString()),("depositante",owner.ToString()),
            ("lote","Sem validade"),("data",StockDay()),("local","A-01"),("quantidade","2")));
        var lot=await StockLot(d,owner,product,"Deposito",6,30,place:a);
        var view=await d.WarehouseMapAsync(depot,null,null,ExpansionCt);
        Assert.Equal(2,view.Total);
        Assert.Equal(1,view.Occupied);
        Assert.Equal(6m,Assert.Single(view.Addresses[0].Lots).Available);
        Assert.Equal(a,view.Addresses[0].Id);
        Assert.Equal("Livre",view.Addresses[1].State);
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync("enderecos",a,ExpansionValues(("nome","A-01"),
            ("armazem",depot.ToString()),("status","Inativo")) with { Version=1 },[],ExpansionCt));
        await AddExpanded(d,"transferencias",("lote",lot.ToString()),("enderecoEstoque",b.ToString()),("data",StockDay()));
        var after=Assert.Single((await d.WarehouseMapAsync(depot,"Ocupado",code,ExpansionCt)).Addresses);
        Assert.Equal(b,after.Id);
        Assert.Equal(lot,Assert.Single(after.Lots).Id);
        Assert.Equal(code.ToUpperInvariant()+" / B-01",(await d.ReadAsync("estoque",lot,ExpansionCt)).Fields["local"]);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"produtos",product,"arquivar"));
    }

    [Theory]
    [InlineData("FIFO",3,1)]
    [InlineData("FEFO",1,3)]
    public async Task ExpansionWarehouseOrderImportPicksOnlyTheSelectedOwnersLotsAndWavesReserve(string policy,int earlier,int later)
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var keys=new EphemeralDataProtectionProvider();
        var sku=Fresh();
        var owner=await AddExpanded(d,"depositantes",("nome",Fresh()));
        var other=await AddExpanded(d,"depositantes",("nome",Fresh()));
        var product=await StockProduct(d,sku,policy);
        var outside=await StockLot(d,other,product,"Outro",20,1,-12);
        var first=await StockLot(d,owner,product,"A",3,60,-10);
        var second=await StockLot(d,owner,product,"B",3,10,-5);
        var csv="nome;sku;quantidade;data\nVenda "+sku+";"+sku+";4;"+StockDay();
        var preview=await PreviewStock(d,keys,"pedidos",csv,owner);
        Assert.Equal(2,preview.Records);
        Assert.NotNull(preview.Ticket);
        Assert.Empty((await d.ListAsync("pedidos",sku,1,ExpansionCt)).Items);
        var result=await d.ConfirmWarehouseAsync(preview.Ticket,keys,ExpansionCt);
        Assert.Equal(2,result.Count);
        await Assert.ThrowsAsync<InvalidData>(()=>d.ConfirmWarehouseAsync(preview.Ticket,keys,ExpansionCt));
        var orders=(await d.ListAsync("pedidos",sku,1,ExpansionCt)).Items;
        Assert.Equal(2,orders.Count);
        Assert.All(orders,row=>Assert.Equal("Aguardando separação",row.State));
        Assert.Equal("0",(await d.ReadAsync("estoque",first,ExpansionCt)).Fields["reservado"]);
        var wave=await d.SaveAsync("ondas",null,ExpansionValues(("nome","Carga "+sku),("data",StockDay())) with
        {
            Grids=new() { ["pedidosOnda"]=orders.Select(o=>new Dictionary<string,string>{{"pedido",o.Id.ToString()}}).ToList() }
        },[],ExpansionCt);
        await ActExpanded(d,"ondas",wave,"liberar-onda");
        Assert.Equal(earlier.ToString(),(await d.ReadAsync("estoque",first,ExpansionCt)).Fields["reservado"]);
        Assert.Equal(later.ToString(),(await d.ReadAsync("estoque",second,ExpansionCt)).Fields["reservado"]);
        Assert.Equal("0",(await d.ReadAsync("estoque",outside,ExpansionCt)).Fields["reservado"]);
        await ActExpanded(d,"ondas",wave,"cancelar-onda",("motivo","Voltar à fila"));
        Assert.Equal("3",(await d.ReadAsync("estoque",first,ExpansionCt)).Fields["saldo"]);
        Assert.Equal("3",(await d.ReadAsync("estoque",second,ExpansionCt)).Fields["saldo"]);
    }

    [Fact]
    public async Task ExpansionWarehousePreviewRejectsPartialImportsAndStaleInventory()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var keys=new EphemeralDataProtectionProvider();
        var sku=Fresh();
        var owner=await AddExpanded(d,"depositantes",("nome",Fresh()));
        var product=await StockProduct(d,sku);
        var lot=await StockLot(d,owner,product,"Azul",5,10);
        var csv="nome;sku;lote;quantidade;data\n"+sku+";"+sku+";Azul;3;"+StockDay();
        var invalid=await PreviewStock(d,keys,"pedidos",csv+"\nOutra;"+sku+";Azul;3;"+StockDay(),owner);
        Assert.Null(invalid.Ticket);
        Assert.NotNull(invalid.Lines[1].Error);
        Assert.Equal(3,invalid.Lines[1].Line);
        var preview=await PreviewStock(d,keys,"pedidos",csv,owner);
        Assert.NotNull(preview.Ticket);
        await Assert.ThrowsAsync<InvalidData>(()=>d.ConfirmWarehouseAsync(preview.Ticket+"X",keys,ExpansionCt));
        var held=await AddExpanded(d,"pedidos",("nome","Reserva "+Fresh()),("lote",lot.ToString()),("quantidade","1"),("data",StockDay()));
        await ActExpanded(d,"pedidos",held,"separar");
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>d.ConfirmWarehouseAsync(preview.Ticket,keys,ExpansionCt));
        Assert.Empty((await d.ListAsync("pedidos",sku,1,ExpansionCt)).Items);
        Assert.Equal("4",(await d.ReadAsync("estoque",lot,ExpansionCt)).Fields["saldo"]);
    }

    [Fact]
    public async Task ExpansionWarehouseLifeLimitProtectsOrderAndEntireWave()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var owner=await AddExpanded(d,"depositantes",("nome",Fresh()));
        var product=await AddExpanded(d,"produtos",("nome","Perecível"),("sku",Fresh()),("unidade","UN"),("vidaUtil","100"),("vidaMinima","30"));
        var lots=new[]{await StockLot(d,owner,product,"Novo",4,60),await StockLot(d,owner,product,"Antigo",6,29)};
        var orders=new List<Guid>();
        foreach(var lot in lots) orders.Add(await AddExpanded(d,"pedidos",("nome",Fresh()),("lote",lot.ToString()),("quantidade","2"),("data",StockDay())));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"pedidos",orders[1],"separar"));
        var wave=await d.SaveAsync("ondas",null,ExpansionValues(("nome",Fresh()),("data",StockDay())) with
        { Grids=new() { ["pedidosOnda"]=orders.Select(o=>new Dictionary<string,string>{{"pedido",o.ToString()}}).ToList() } },[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"ondas",wave,"liberar-onda"));
        foreach(var lot in lots) Assert.Equal("0",(await d.ReadAsync("estoque",lot,ExpansionCt)).Fields["reservado"]);
        Assert.Equal("Rascunho",(await d.ReadAsync("ondas",wave,ExpansionCt)).Record.State);

        // O mesmo lote passa na data da onda, mas perde vida útil antes do segundo pedido.
        var later=await AddExpanded(d,"pedidos",("nome",Fresh()),("lote",lots[0].ToString()),("quantidade","2"),("data",StockDay(31)));
        var delayed=await d.SaveAsync("ondas",null,ExpansionValues(("nome",Fresh()),("data",StockDay())) with
        { Grids=new() { ["pedidosOnda"]=new[]{orders[0],later}.Select(o=>new Dictionary<string,string>{{"pedido",o.ToString()}}).ToList() } },[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"ondas",delayed,"liberar-onda"));
        Assert.Equal("0",(await d.ReadAsync("estoque",lots[0],ExpansionCt)).Fields["reservado"]);
        var loose=await AddExpanded(d,"recebimento",("depositante",owner.ToString()),("nome","Avulso"),("local","A-10"),
            ("data",StockDay(-5)),("validade",StockDay(-1)),("lote","Vencido"),("quantidade","1"));
        var expired=await AddExpanded(d,"pedidos",("nome",Fresh()),("lote",loose.ToString()),("quantidade","1"),("data",StockDay()));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"pedidos",expired,"separar"));
    }

    [Fact]
    public async Task ExpansionWarehouseExcelAndTextImportValidateFieldsAndScope()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var actor=await SignIn(db,"admin");
        var product=Products.Find("logistica")!;
        var d=new ExpansionDirectory(db,actor,product,new FileVerification(null,0,false));
        var keys=new EphemeralDataProtectionProvider();
        var sku=Fresh();
        var columns=new[]{"sku","nome","unidade","ordem","peso","controlaValidade"};
        var cells=new[]{sku,"Lâmpada","UN","fefo","1,25","sim"}.Select(SpreadsheetExport.Text).ToArray();
        var bytes=SpreadsheetExport.Write("Produtos",columns,columns.Select(_=>18).ToArray(),[SpreadsheetExport.Row(cells)]);
        using var data=new MemoryStream(bytes);
        var preview=await d.PreviewWarehouseAsync("produtos",null,new("itens.xlsx",data,data.Length),keys,ExpansionCt);
        Assert.NotNull(preview.Ticket);
        var invalid=await PreviewStock(d,keys,"produtos","sku;nome;unidade\n"+sku+";Lâmpada;UN\n"+sku+";Outro;UN");
        Assert.Null(invalid.Ticket);
        await d.ConfirmWarehouseAsync(preview.Ticket,keys,ExpansionCt);
        var id=Assert.Single((await d.ListAsync("produtos",sku,1,ExpansionCt)).Items).Id;
        var saved=await d.ReadAsync("produtos",id,ExpansionCt);
        Assert.Equal("1.25",saved.Fields["peso"]);
        Assert.Equal("FEFO",saved.Fields["ordem"]);
        Assert.Equal("true",saved.Fields["controlaValidade"]);
        Assert.Equal("Importar planilha",Assert.Single(saved.History).Action);
        var depot=await AddExpanded(d,"armazens",("nome","Central"),("codigo",sku));
        var place=await PreviewStock(d,keys,"enderecos","nome\tarmazem\nA-03\t"+sku,null,"enderecos.txt");
        Assert.NotNull(place.Ticket);
        await d.ConfirmWarehouseAsync(place.Ticket,keys,ExpansionCt);
        Assert.Equal("A-03",Assert.Single((await d.WarehouseMapAsync(depot,"Livre",null,ExpansionCt)).Addresses).Code);
        var another=await SignIn(db,"admin",actor.CompanyId,actor.Units.First(u=>u.CompanyId==actor.CompanyId && u.BranchId!=actor.BranchId).BranchId);
        var outside=new ExpansionDirectory(db,another,product,new FileVerification(null,0,false));
        await Assert.ThrowsAsync<InvalidData>(()=>outside.ConfirmWarehouseAsync(place.Ticket,keys,ExpansionCt));
        await Assert.ThrowsAsync<MissingRecord>(()=>outside.WarehouseMapAsync(depot,null,null,ExpansionCt));
    }
}
