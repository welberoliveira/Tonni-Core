using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;
using static Tonni.Application.OfficeInvoices;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private const string OfficeIssuer="92123456000167", OfficeCustomer="50123456000117";
    private const string OfficeDay="2026-10-10";

    private static ExpansionInput IssuerFields(string? firm=null)
    {
        var input=ExpansionValues(("nome","Perfil "+Fresh()),("municipio","3106200"),("cnpj",OfficeIssuer),
            ("ambiente","Homologação"),("modo","Homologação"),("regime","Simples Nacional"),("serie","1"),
            ("municipal","12345"),("ie",NfeStateRegistration),("item","14.01"),("iss","2"),("codigoServico","140101"),
            ("mensal","true"),("clienteEmail","true"),("contador","analise@example.test"));
        if(firm!=null)input.Fields!["empresa"]=firm;
        return input;
    }

    private static async Task<ExpansionInput> OfficeNoteFields(ExpansionDirectory d,bool books=false,bool goods=false)
    {
        var firm=books?(await FiscalFirm(d,OfficeIssuer)).ToString():null;
        var client=books?await AddExpanded(d,"terceiros",("empresa",firm!),("nome","Destinatário "+Fresh()),("tipo","Ambos"),
            ("pessoa","Jurídica"),("documento",OfficeCustomer),("email","exemplo@example.test"),("uf","MG")):
            await AddExpanded(d,"clientes",("nome","Cliente "+Fresh()),("documento",OfficeCustomer),("email","exemplo@example.test"));
        var issuer=await d.SaveAsync(Issuers,null,IssuerFields(firm),[],ExpansionCt);
        var input=ExpansionValues(("nome","Nota "+Fresh()),("emitente",issuer.ToString()),("cliente",client.ToString()),("tipo",goods?"NF-e":"NFS-e"),
            ("data",OfficeDay),("descricao","Serviço fictício"),("valor","40"));
        if(books)input.Fields!["empresa"]=firm!;
        if(goods)
        {
            input.Fields!["modalidade"]="Emitente";
            input.Fields["frete"]="5";
            input.Fields["desconto"]="5";
            input=input with {Grids=new(){["itensNota"]=[new(){["codigo"]="P01",["produto"]="Produto fictício",["quantidade"]="2",["unitario"]="20"}]}};
        }
        return input;
    }

    private static async Task<Guid> ReviewedOfficeNote(ExpansionDirectory d,ExpansionInput fields)
    {
        var id=await d.SaveAsync(Notes,null,fields,[],ExpansionCt);
        await ActExpanded(d,Notes,id,"conferir-nota");
        return id;
    }

    [Fact]
    public async Task ExpansionOfficeInvoiceReplaysExternalReturnAndProtectsCancelledNumber()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var fields=await OfficeNoteFields(d);
        fields.Fields!["situacao"]="Emitida";
        var id=await ReviewedOfficeNote(d,fields);
        var input=ExpansionValues(("numero","0081"),("protocolo",Fresh()),("emitidaEm",OfficeDay)) with {Version=2};
        await d.ActAsync(Notes,id,"retorno-nota",input,[],ExpansionCt);
        await d.ActAsync(Notes,id,"retorno-nota",input,[],ExpansionCt);
        var detail=await d.ReadAsync(Notes,id,ExpansionCt);
        Assert.Equal("Emitida",detail.Record.State);
        Assert.Equal(3,detail.Record.Version);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Notes,id,"arquivar"));
        await ActExpanded(d,Notes,id,"cancelamento-nota",("motivo","Cancelamento informado"),("cancelamento",Fresh()));
        var duplicate=await ReviewedOfficeNote(d,fields with {Operation=Guid.NewGuid()});
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Notes,duplicate,"retorno-nota",("numero","81"),("protocolo",Fresh()),("emitidaEm",OfficeDay)));
        Assert.Equal("Cancelada",(await d.ReadAsync(Notes,id,ExpansionCt)).Record.State);
        Assert.Equal("Conferida",(await d.ReadAsync(Notes,duplicate,ExpansionCt)).Record.State);
    }

    [Fact]
    public async Task ExpansionOfficeInvoiceChecksProfileAfterEditAndKeepsCustomerSnapshot()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var fields=await OfficeNoteFields(d);
        var id=await ReviewedOfficeNote(d,fields);
        var issuer=Guid.Parse(fields.Fields!["emitente"]);
        var changed=IssuerFields() with {Version=1};
        changed.Fields!["contador"]="novo@example.test";
        await d.SaveAsync(Issuers,issuer,changed,[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Notes,id,"retorno-nota",("numero","1"),("protocolo","R1"),("emitidaEm",OfficeDay)));
        var prior=ExpansionDirectory.FrozenIssuer((await d.ReadAsync(Notes,id,ExpansionCt)).Fields);
        Assert.Equal("analise@example.test",prior["contador"]);
        await ActExpanded(d,Notes,id,"revisar-nota");
        await ActExpanded(d,Notes,id,"conferir-nota");
        Assert.Equal("novo@example.test",ExpansionDirectory.FrozenIssuer((await d.ReadAsync(Notes,id,ExpansionCt)).Fields)["contador"]);
    }

    [Fact]
    public async Task ExpansionOfficeInvoiceRejectsWrongCompanyAndMixedDestinations()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var fields=await OfficeNoteFields(d,true);
        var original=fields.Fields!["empresa"];
        var other=(await FiscalFirm(d,"11222333000181")).ToString();
        fields.Fields["empresa"]=other;
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(Notes,null,fields,[],ExpansionCt));
        fields.Fields["empresa"]=original;
        var id=await ReviewedOfficeNote(d,fields);
        fields.Fields["cliente"]=(await AddExpanded(d,"terceiros",("empresa",other),("nome","Outra pessoa"),("tipo","Ambos"),("pessoa","Física"),("uf","MG"))).ToString();
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(Notes,null,fields with {Operation=Guid.NewGuid()},[],ExpansionCt));
        var visible=await d.OfficeBoardAsync("2026-10",original,"","","","Homologação",true,"",ExpansionCt);
        Assert.Equal(id,Assert.Single(visible.Notes).Id);
        Assert.Empty((await d.OfficeBoardAsync("",other,"","","","",false,"",ExpansionCt)).Notes);
        await Assert.ThrowsAsync<InvalidData>(()=>d.OfficeBoardAsync("",other,fields.Fields["emitente"],"","","",false,"",ExpansionCt));
    }

    [Fact]
    public async Task ExpansionOfficeInvoiceRequiresExactTotalsFreightAndDate()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var fields=await OfficeNoteFields(d,true,true);
        fields.Fields!["valor"]="39.99";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(Notes,null,fields,[],ExpansionCt));
        fields.Fields["valor"]="40";
        fields.Fields["modalidade"]="Sem transporte";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(Notes,null,fields,[],ExpansionCt));
        fields.Fields["modalidade"]="Próprio do emitente";
        var id=await ReviewedOfficeNote(d,fields);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Notes,id,"retorno-nota",("numero","81"),("protocolo","abc"),("emitidaEm","2026-10-09")));
        await ActExpanded(d,Notes,id,"erro-nota",("motivo","Dados inconsistentes"));
        var detail=await d.ReadAsync(Notes,id,ExpansionCt);
        Assert.Equal("Erro",detail.Record.State);
        await d.SaveAsync(Notes,id,fields with {Version=detail.Record.Version,Operation=Guid.NewGuid()},[],ExpansionCt);
        Assert.Equal("Pendente",(await d.ReadAsync(Notes,id,ExpansionCt)).Record.State);
    }

    [Fact]
    public async Task ExpansionOfficeInvoiceRejectsDuplicateProfileAndBadSettings()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        foreach(var (key,value) in new[]{("modo","MEI"),("modo","Gateway"),("cnpj","00000000000000"),("ambiente","Produção"),
                    ("municipio","123"),("gateway","https://example.test/api?chave=exemplo"),("contador",""),("codigoServico","9")})
        {
            var input=IssuerFields();
            input.Fields![key]=value;
            await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(Issuers,null,input,[],ExpansionCt));
        }
        await d.SaveAsync(Issuers,null,IssuerFields(),[],ExpansionCt);
        var duplicate=IssuerFields();
        duplicate.Fields!["serie"]="001";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(Issuers,null,duplicate,[],ExpansionCt));
    }

    [Fact]
    public async Task ExpansionOfficeInvoiceRequiresAdministrationAndProtectsProfile()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var fields=await OfficeNoteFields(d,true);
        await d.SaveAsync(Notes,null,fields,[],ExpansionCt);
        var id=Guid.Parse(fields.Fields!["emitente"]);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Issuers,id,"arquivar"));
        var changed=IssuerFields(fields.Fields["empresa"]) with {Version=1};
        changed.Fields!["serie"]="2";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(Issuers,id,changed,[],ExpansionCt));
        var restricted=new ExpansionDirectory(db,await SignIn(db,"tecnico"),Products.Find("contabilidade")!,new(null,0,false));
        foreach(var key in new[]{Board,Notes,Issuers})Assert.Throws<AccessDenied>(()=>restricted.Resolve(key));
        await Assert.ThrowsAsync<AccessDenied>(()=>restricted.OfficeOptionsAsync(ExpansionCt));
    }

    private static X509Certificate2 OfficeTestCertificate(RSA key) =>
        new CertificateRequest("CN=Documento ficticio Tonni",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddDays(3));

    [Fact]
    public async Task ExpansionOfficeInvoiceReadsCertificateWithoutKeepingPasswordOrFile()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var id=await d.SaveAsync(Issuers,null,IssuerFields(),[],ExpansionCt);
        using var rsa=RSA.Create(2048);
        using var certificate=OfficeTestCertificate(rsa);
        var password=Fresh();
        var correct=certificate.Export(X509ContentType.Pkcs12,password);
        var wrong=correct.ToArray();
        var result=await d.TestOfficeCertificateAsync(id,correct,password,ExpansionCt);
        Assert.Equal(certificate.GetCertHashString(HashAlgorithmName.SHA256),result.Fingerprint);
        await Assert.ThrowsAsync<InvalidData>(()=>d.TestOfficeCertificateAsync(id,wrong,Fresh(),ExpansionCt));
        Assert.All(correct.Concat(wrong),item=>Assert.Equal((byte)0,item));
        var detail=await d.ReadAsync(Issuers,id,ExpansionCt);
        Assert.Empty(detail.Attachments);
        Assert.DoesNotContain(password,detail.Fields.Values);
        Assert.Equal(1,detail.Record.Version);
    }

    [Fact]
    public async Task ExpansionOfficeInvoiceValidatesDpsSignatureServiceAndRepeatedOperation()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var fields=await OfficeNoteFields(d);
        var id=await ReviewedOfficeNote(d,fields);
        using var rsa=RSA.Create(2048);
        using var certificate=OfficeTestCertificate(rsa);
        var dpsId="DPS31062002"+OfficeIssuer+"00001000000000000001";
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".xsd");
        try
        {
            File.WriteAllText(path,"<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema' targetNamespace='http://www.sped.fazenda.gov.br/nfse'><xs:element name='DPS' type='xs:anyType'/></xs:schema>");
            var service=new NfseTransport((_,_)=>new(null,null,path));
            var disabled=new NfeTransport((_,_)=>new(null,null,null));
            var input=ExpansionValues() with {Version=2};
            ExpansionUpload Payload(string title)=>new("xml","assinada.xml",SignedDps(dpsId,"1",new(2026,10,10),OfficeCustomer,title,
                rsa,certificate,40,issuerTaxId:OfficeIssuer));
            var mismatch=await Assert.ThrowsAsync<InvalidData>(()=>d.CheckOfficeXmlAsync(id,input,Payload("Divergente"),service,disabled,ExpansionCt));
            Assert.Contains("discriminação",mismatch.Message);
            var file=Payload(fields.Fields!["descricao"]);
            await d.CheckOfficeXmlAsync(id,input,file,service,disabled,ExpansionCt);
            await d.CheckOfficeXmlAsync(id,input,file,service,disabled,ExpansionCt);
            var detail=await d.ReadAsync(Notes,id,ExpansionCt);
            Assert.Equal("XML conferido",detail.Record.State);
            Assert.Equal(dpsId,detail.Fields["xmlId"]);
            Assert.Equal(3,detail.Record.Version);
            Assert.Equal(Convert.ToHexString(SHA256.HashData(file.Content)),detail.Fields["xmlHash"]);
            await ActExpanded(d,Notes,id,"revisar-nota");
            Assert.DoesNotContain("xmlId",(await d.ReadAsync(Notes,id,ExpansionCt)).Fields.Keys);
        }
        finally {File.Delete(path);}
    }

    [Fact]
    public async Task ExpansionOfficeInvoiceMatchesSignedGoodsAndRefusesOtherInvoiceNumber()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var id=await ReviewedOfficeNote(d,await OfficeNoteFields(d,true,true));
        using var rsa=RSA.Create(2048);
        using var certificate=OfficeTestCertificate(rsa);
        using var schemas=new NfeTestSchemas(null);
        var goods=new NfeTransport((_,_)=>new(schemas.Path,NfeStateRegistration,certificate.GetCertHashString(HashAlgorithmName.SHA256)));
        var service=new NfseTransport((_,_)=>new(null,null,null));
        var input=ExpansionValues() with {Version=2};
        var day=DateOnly.ParseExact(OfficeDay,"yyyy-MM-dd",CultureInfo.InvariantCulture);
        var invalid=SignedNfe(rsa,certificate,day,"P02",40,5,5,issuerTaxId:OfficeIssuer,recipientTaxId:OfficeCustomer);
        await Assert.ThrowsAsync<InvalidData>(()=>d.CheckOfficeXmlAsync(id,input,new("xml","invalida.xml",invalid.Bytes),service,goods,ExpansionCt));
        var file=SignedNfe(rsa,certificate,day,"P01",40,5,5,issuerTaxId:OfficeIssuer,recipientTaxId:OfficeCustomer);
        await d.CheckOfficeXmlAsync(id,input,new("xml","assinada.xml",file.Bytes),service,goods,ExpansionCt);
        Assert.Equal(file.Key,(await d.ReadAsync(Notes,id,ExpansionCt)).Fields["xmlId"]);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Notes,id,"retorno-nota",("numero","1000000000"),("protocolo","QA"),("emitidaEm",OfficeDay)));
        await ActExpanded(d,Notes,id,"retorno-nota",("numero",file.Key.Substring(25,9)),("protocolo","QA"),("emitidaEm",OfficeDay));
        Assert.Equal("Emitida",(await d.ReadAsync(Notes,id,ExpansionCt)).Record.State);
    }
}
