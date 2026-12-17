using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static (string Key,ExpansionUpload Upload) InboundExample(string code,string environment="1",bool pair=false)
    {
        using var key=RSA.Create(2048);
        using var cert=new CertificateRequest("CN=Exemplo ficticio de logistica",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-3),DateTimeOffset.UtcNow.AddDays(3));
        static void TwoItems(XmlDocument xml)
        {
            var first=(XmlElement)xml.GetElementsByTagName("det")[0]!;
            foreach(var name in new[]{"vUnCom","vUnTrib","vProd"})first.GetElementsByTagName(name)[0]!.InnerText=name=="vProd"?"20.00":"10.00";
            var second=(XmlElement)first.CloneNode(true);
            second.SetAttribute("nItem","2");
            second.GetElementsByTagName("cProd")[0]!.InnerText+="B";
            first.ParentNode!.InsertAfter(second,first);
        }
        var signed=SignedNfe(key,cert,DateOnly.FromDateTime(DateTime.Today),"NFE"+code,40,0,0,environment,pair?TwoItems:null);
        return (signed.Key,new("xml","recebimento-"+code+".xml",Processed(signed,environment)));
    }

    private static Task<Guid> InvoiceOwner(ExpansionDirectory d,string doc=NfeRecipientTaxId)=>
        AddExpanded(d,"depositantes",("nome","Cliente NF-e "+Fresh()),("documento",doc));
    private static ExpansionInput InboundLines(int version,params Guid[] products)=>
        ExpansionValues(("data",StockDay())) with
        {
            Version=version,Grids=new(){["itens"]=products.Select((id,i)=>new Dictionary<string,string>{
                ["item"]=(i+1).ToString(),["produto"]=id.ToString(),["lote"]="Entrada-"+i,["local"]="F-12",
                ["quantidade"]="500",["custo"]="0.01"
            }).ToList()}
        };

    [Fact]
    public async Task ExpansionInvoiceAuthenticatesXmlKeepsBytesAndDoesNotDuplicateKey()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var owner=await InvoiceOwner(d);
        var other=await InvoiceOwner(d,NfeIssuerTaxId);
        var (key,file)=InboundExample(Fresh());
        Task<Guid> Upload(ExpansionUpload xml)=>d.UploadInvoiceAsync(Guid.NewGuid(),owner,xml,ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>d.UploadInvoiceAsync(Guid.NewGuid(),other,file,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>Upload(file with {Name="arquivo.txt"}));
        await Assert.ThrowsAsync<InvalidData>(()=>Upload(file with {Content="<NFe/>"u8.ToArray()}));
        var altered=Encoding.UTF8.GetString(file.Content).Replace("Produto ficticio","Produto trocado");
        await Assert.ThrowsAsync<InvalidData>(()=>Upload(file with {Content=Encoding.UTF8.GetBytes(altered)}));
        await Assert.ThrowsAsync<InvalidData>(()=>d.FindInvoiceAsync("123",ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>d.FindInvoiceAsync(key,ExpansionCt));
        var operation=Guid.NewGuid();
        var id=await d.UploadInvoiceAsync(operation,owner,file,ExpansionCt);
        Assert.Equal(id,await d.UploadInvoiceAsync(operation,owner,file,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>Upload(file));
        Assert.Equal(id,await d.FindInvoiceAsync(key,ExpansionCt));
        var page=await d.InvoicesAsync(key,WarehouseInvoice.Review,3,100,ExpansionCt);
        Assert.Equal(1,page.Current);
        Assert.Equal(id,Assert.Single(page.Entries).Id);
        var doc=await d.ReviewInvoiceAsync(id,ExpansionCt);
        var source=await d.DownloadAsync(WarehouseInvoice.Key,id,doc.FileId,ExpansionCt);
        Assert.Equal(file.Content,source.Data);
        Assert.Equal("application/octet-stream",source.ContentType);
        Assert.Null(doc.Entry.Receipt);
        Assert.Equal(40m,doc.Total);
        Assert.Equal(2m,Assert.Single(doc.Items).Quantity);
        if(Environment.GetEnvironmentVariable("TONNI_TEST_INVOICE_FIXTURES")=="1" &&
            Environment.GetEnvironmentVariable("TONNI_TEST_WORK") is {Length:>0} folder)
        {
            var example=InboundExample(Fresh());
            await File.WriteAllBytesAsync(Path.Combine(folder,"logistica-nfe.xml"),example.Upload.Content,ExpansionCt);
        }
    }

    [Fact]
    public async Task ExpansionInvoiceRequiresBranchAndSupervisorForDataAndDownload()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var op=await SignIn(db,"tecnico");
        var admin=await SignIn(db,"admin",op.CompanyId,op.BranchId);
        var product=Products.Find("logistica")!;
        var d=new ExpansionDirectory(db,admin,product,new FileVerification(null,0,false));
        var counter=new ExpansionDirectory(db,op,product,new FileVerification(null,0,false));
        var owner=await InvoiceOwner(d);
        var (key,file)=InboundExample(Fresh());
        var id=await d.UploadInvoiceAsync(Guid.NewGuid(),owner,file,ExpansionCt);
        var doc=await d.ReviewInvoiceAsync(id,ExpansionCt);
        await Assert.ThrowsAsync<AccessDenied>(()=>counter.FindInvoiceAsync(key,ExpansionCt));
        await Assert.ThrowsAsync<AccessDenied>(()=>counter.ReviewInvoiceAsync(id,ExpansionCt));
        await Assert.ThrowsAsync<AccessDenied>(()=>counter.DownloadAsync(WarehouseInvoice.Key,id,doc.FileId,ExpansionCt));
        await Assert.ThrowsAsync<AccessDenied>(()=>counter.UploadInvoiceAsync(Guid.NewGuid(),owner,file,ExpansionCt));
        var branch=await new CompanyService(db,admin,new(db,admin)).AddBranchAsync("Filial NF-e "+Fresh(),"Contagem",ExpansionCt);
        var outside=new ExpansionDirectory(db,await SignIn(db,"admin",admin.CompanyId,branch),product,new FileVerification(null,0,false));
        await Assert.ThrowsAsync<InvalidData>(()=>outside.FindInvoiceAsync(key,ExpansionCt));
        await Assert.ThrowsAsync<MissingRecord>(()=>outside.ReviewInvoiceAsync(id,ExpansionCt));
        await Assert.ThrowsAsync<MissingRecord>(()=>outside.DownloadAsync(WarehouseInvoice.Key,id,doc.FileId,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionInvoiceRevalidatesEveryItemAndPostsOnlyAfterCountingOnce()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var op=await SignIn(db,"tecnico");
        var manager=await SignIn(db,"admin",op.CompanyId,op.BranchId);
        var product=Products.Find("logistica")!;
        var d=new ExpansionDirectory(db,manager,product,new FileVerification(null,0,false));
        var counter=new ExpansionDirectory(db,op,product,new FileVerification(null,0,false));
        var owner=await InvoiceOwner(d);
        var code=Fresh();
        var (key,file)=InboundExample(code,pair:true);
        var first=await StockProduct(d,"NFE"+code);
        var second=await StockProduct(d,"NFE"+code+"B","FEFO");
        var id=await d.UploadInvoiceAsync(Guid.NewGuid(),owner,file,ExpansionCt);
        var preview=await d.ReviewInvoiceAsync(id,ExpansionCt);
        Assert.Equal(first.ToString(),preview.Suggested[1]);
        Task<Guid> Submit(ExpansionInput command)=>d.ProcessInvoiceAsync(id,"conferir",command,ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>Submit(InboundLines(1,first)));
        await Assert.ThrowsAsync<InvalidData>(()=>Submit(InboundLines(1,first,second)));
        Assert.Null((await d.ReviewInvoiceAsync(id,ExpansionCt)).Entry.Receipt);
        var input=InboundLines(1,first,second);
        input.Grids!["itens"][1]["validade"]=StockDay(20);
        Assert.Equal(id,await Submit(input));
        Assert.Equal(id,await Submit(input));
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>Submit(input with {Operation=Guid.NewGuid()}));
        var receipt=(await d.ReviewInvoiceAsync(id,ExpansionCt)).Entry.Receipt!.Value;
        Assert.Empty((await d.ListAsync("estoque",code,1,ExpansionCt)).Items);
        var view=await counter.ReadAsync(BlindKey,receipt,ExpansionCt);
        Assert.DoesNotContain("notaEntrada",view.Fields.Keys);
        Assert.All(BlindReceipt.Lines(view.Fields),l=>Assert.DoesNotContain("quantidade",l.Keys));
        await counter.ActAsync(BlindKey,receipt,"contar-entrada",CountReceipt(view,"2","1"),[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,BlindKey,receipt,"aprovar-entrada"));
        var confirmation=ExpansionValues(("motivo","Uma unidade faltante")) with {Version=2};
        await d.ActAsync(BlindKey,receipt,"aprovar-entrada",confirmation,[],ExpansionCt);
        await d.ActAsync(BlindKey,receipt,"aprovar-entrada",confirmation,[],ExpansionCt);
        var saved=BlindReceipt.Lines((await d.ReadAsync(BlindKey,receipt,ExpansionCt)).Fields);
        Assert.Equal("2",saved[1]["quantidade"]);
        var stock=await d.ReadAsync("recebimento",Guid.Parse(saved[1]["loteRecebido"]),ExpansionCt);
        Assert.Equal("1",stock.Fields["fisico"]);
        Assert.Equal(10m,decimal.Parse(stock.Fields["custo"],System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(second.ToString(),stock.Fields["produto"]);
        Assert.Equal(key,stock.Fields["documento"]);
        Assert.Equal(2,(await d.ListAsync("estoque",code,1,ExpansionCt)).Total);
        Assert.Equal(WarehouseInvoice.Posted,(await d.ReviewInvoiceAsync(id,ExpansionCt)).Entry.State);
        await Assert.ThrowsAsync<InvalidData>(()=>d.ProcessInvoiceAsync(id,"reprocessar",InboundLines(3),ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>d.ProcessInvoiceAsync(id,"descartar",InboundLines(3),ExpansionCt));
    }

    [Fact]
    public async Task ExpansionInvoiceRejectedCountingReopensSameOriginalAndAllowsDiscardBeforePosting()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var owner=await InvoiceOwner(d);
        var code=Fresh();
        var (key,file)=InboundExample(code);
        var item=await StockProduct(d,"NFE"+code);
        var id=await d.UploadInvoiceAsync(Guid.NewGuid(),owner,file,ExpansionCt);
        var original=await d.ReviewInvoiceAsync(id,ExpansionCt);
        await d.ProcessInvoiceAsync(id,"conferir",InboundLines(1,item),ExpansionCt);
        var receipt=(await d.ReviewInvoiceAsync(id,ExpansionCt)).Entry.Receipt!.Value;
        await ActExpanded(d,BlindKey,receipt,"recusar-entrada",("motivo","Volumes danificados"));
        Assert.Equal(WarehouseInvoice.Rejected,(await d.ReviewInvoiceAsync(id,ExpansionCt)).Entry.State);
        await d.ProcessInvoiceAsync(id,"reprocessar",InboundLines(3),ExpansionCt);
        var reopened=await d.ReviewInvoiceAsync(id,ExpansionCt);
        Assert.Null(reopened.Entry.Receipt);
        Assert.Equal(original.FileId,reopened.FileId);
        Assert.Equal("Recusada",(await d.ReadAsync(BlindKey,receipt,ExpansionCt)).Record.State);
        await d.ProcessInvoiceAsync(id,"descartar",InboundLines(4),ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>d.FindInvoiceAsync(key,ExpansionCt));
        Assert.Empty((await d.ListAsync("estoque",code,1,ExpansionCt)).Items);
    }

    [Fact]
    public async Task ExpansionInvoiceSeparatesTestNotesAndManualReceiptsInEitherOrder()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var owner=await InvoiceOwner(d);
        var code=Fresh();
        var item=await StockProduct(d,"NFE"+code);
        var (key,file)=InboundExample(code,"2");
        var id=await d.UploadInvoiceAsync(Guid.NewGuid(),owner,file,ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>d.ProcessInvoiceAsync(id,"conferir",InboundLines(1,item),ExpansionCt));
        Task<Guid> Manual(string document)=>AddExpanded(d,"recebimento",("depositante",owner.ToString()),
            ("produto",item.ToString()),("lote","ABCD"),("quantidade","2"),("local","A1"),("data",StockDay()),("documento",document));
        await Assert.ThrowsAsync<InvalidData>(()=>Manual(key));
        var second=InboundExample(code);
        await Manual(second.Key);
        await Assert.ThrowsAsync<InvalidData>(()=>d.UploadInvoiceAsync(Guid.NewGuid(),owner,second.Upload,ExpansionCt));
        Assert.Single((await d.ListAsync("estoque",code,1,ExpansionCt)).Items);
    }

    [Fact]
    public async Task ExpansionInvoiceLabelSearchIsExactAndReturnsOnlyLocalActiveRecords()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var owner=await InvoiceOwner(d);
        var stamp="SKU-"+Fresh();
        var item=await StockProduct(d,stamp);
        var lot=await StockLot(d,owner,item,"LT-"+stamp,7,30);
        var pallet=await AddExpanded(d,"paletes",("nome","BOX-"+stamp),("local","A-10"),("lote",lot.ToString()),("status","Em uso"));
        Task<WarehouseTrace> Scan(string code)=>d.TraceAsync(WarehouseTrace.Labels,code,null,null,null,false,ExpansionCt);
        var results=(await Scan(stamp.ToLowerInvariant())).Results;
        Assert.Equal(2,results.Length);
        Assert.Contains(results,r=>r.Path=="estoque/"+lot);
        Assert.Equal("paletes/"+pallet,Assert.Single((await Scan("BOX-"+stamp)).Results).Path);
        Assert.Empty((await Scan(stamp[..^2])).Results);
        Assert.NotNull((await Scan(new string('X',81))).Warning);
        await ActExpanded(d,"paletes",pallet,"arquivar");
        Assert.Empty((await Scan("BOX-"+stamp)).Results);
        var user=await SignIn(db,"admin");
        var branch=await new CompanyService(db,user,new(db,user)).AddBranchAsync("Galpão "+Fresh(),"Contagem",ExpansionCt);
        var outside=new ExpansionDirectory(db,await SignIn(db,"admin",user.CompanyId,branch),Products.Find("logistica")!,new FileVerification(null,0,false));
        Assert.Empty((await outside.TraceAsync(WarehouseTrace.Labels,stamp,null,null,null,false,ExpansionCt)).Results);
    }

    [Fact]
    public async Task ExpansionInvoiceDocumentTrackingMatchesReferenceAndRespectsExportFilter()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var owner=await InvoiceOwner(d);
        var number=Fresh();
        var lot=await AddExpanded(d,"recebimento",("depositante",owner.ToString()),("nome","Embalagem"),
            ("lote","CX-"+number),("quantidade","4"),("local","A1"),("data",StockDay()),("documento","NF-"+number));
        Task<WarehouseTrace> Find(string term,string type="")=>d.TraceAsync(WarehouseTrace.Documents,term,type,null,"grade",true,ExpansionCt);
        var page=await Find(number,"Entrada");
        Assert.Equal("estoque/"+lot,Assert.Single(page.Results).Path);
        Assert.Equal("NF-"+number,Assert.Single(page.Export())[1]);
        Assert.True(page.Paused);
        Assert.Equal("grade",page.View);
        Assert.Empty((await Find(number,"CT-e")).Results);
        Assert.NotNull((await Find("12")).Warning);
        Assert.Empty((await Find("12")).Results);
    }
}
