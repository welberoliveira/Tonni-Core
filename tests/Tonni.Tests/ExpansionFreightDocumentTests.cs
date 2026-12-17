using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;
using static Tonni.Application.FreightDocuments;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private const string FreightTax="92123456000167", FreightDate="2026-10-11";
    private static string FreightKey(string model,int number,string tax=FreightTax,int series=7)
    {
        var code=$"312610{tax}{model}{series:D3}{number:D9}112345678";
        var sum=code.Reverse().Select((value,index)=>(value-'0')*(index%8+2)).Sum();
        return code+(sum%11<2?0:11-sum%11);
    }

    private static ExpansionInput FreightSetup(bool manifest=false,string environment="Homologação")
    {
        var form=ExpansionValues(("nome","Perfil "+Fresh()),("cnpj",FreightTax),("ambiente",environment),
            ("serie","7"),("ultimo","5"),("modal","Rodoviário"));
        var values=form.Fields!;
        if(manifest)
        {
            values["operacao"]="Frete para terceiros";
            values["transportador"]="ETC";
            values["unidade"]="kg";
        }
        else
        {
            values["cfopLocal"]="5353";
            values["cfopFora"]="6353";
            values["cst"]="00";
            values["natureza"]="Frete de teste";
            values["servico"]="Normal";
        }
        return form;
    }

    private static async Task<ExpansionInput> FreightFields(ExpansionDirectory directory,bool manifest=false,Guid? linked=null,
        string environment="Homologação",Guid? existing=null)
    {
        var setup=existing??await directory.SaveAsync(manifest?ManifestProfile:CteProfile,null,FreightSetup(manifest,environment),[],ExpansionCt);
        var form=ExpansionValues(("nome","Frete "+Fresh()),("data",FreightDate),("perfilFiscal",setup.ToString()),
            ("ufOrigem","MG"),("ibgeOrigem","3106200"),("municipioOrigem","Belo Horizonte"),
            ("ufDestino","MG"),("ibgeDestino","3118601"),("municipioDestino","Contagem"),
            ("modal","Rodoviário"),("cpf","52998224725"),("placa","ABC1D23"),("ufVeiculo","MG"),("motorista","Equipe de teste"),
            ("peso","250.55"),("carga","380.15"));
        var values=form.Fields!;
        if(!manifest)
        {
            values["modelo"]="57";
            values["tipo"]=values["servico"]="Normal";
            values["tomador"]="Remetente";
            values["remetente"]=(await AddExpanded(directory,"depositantes",("nome","Remetente "+Fresh()))).ToString();
            values["destinatario"]=(await AddExpanded(directory,"depositantes",("nome","Destinatário "+Fresh()))).ToString();
            values["cfop"]="5353";
            values["natureza"]="Serviço de frete";
            values["produto"]="Caixas";
            values["volumes"]="2";
            values["frete"]="55.20";
            values["pedagio"]="5.30";
            values["outros"]="1.15";
            values["cst"]="00";
            values["aliquota"]="12";
            values["base"]="100.00";
            values["icms"]="12.00";
        }
        else
        {
            values["unidade"]="kg";
            values["operacao"]=linked.HasValue?"Frete para terceiros":"Carga própria";
        }
        var line=linked.HasValue?new Dictionary<string,string>{{"conhecimento",linked.Value.ToString()}}:
            new Dictionary<string,string>{{"chaveDocumento",FreightKey("55",111)}};
        return form with {Grids=new(){["documentosCarga"]=[line]}};
    }

    private static async Task<Guid> FreightPreview(ExpansionDirectory d,string kind,ExpansionInput form)
    {
        var id=await d.SaveAsync(kind,null,form,[],ExpansionCt);
        await ActExpanded(d,kind,id,"revisar-transporte");
        return id;
    }

    private static Task<Guid> FreightReturn(ExpansionDirectory d,string kind,Guid id,int number)=>
        ActExpanded(d,kind,id,"autorizar-transporte",("chave",FreightKey(kind==Cte?"57":"58",number)),
            ("protocolo",Fresh()),("retornoEm",FreightDate));
    private static Task<Guid> FreightEvent(ExpansionDirectory d,string kind,Guid id,bool close=false)=>
        ActExpanded(d,kind,id,close?"encerrar-manifesto":"cancelar-transporte",("evento",Fresh()),
            ("eventoEm",FreightDate),("motivo","Evento fictício de conferência"));

    private static ExpansionInput FreightRange(Guid profile,int first=10,int last=20)=>
        ExpansionValues(("nome","Faixa "+Fresh()),("perfilFiscal",profile.ToString()),("ano","2026"),
            ("inicio",first.ToString()),("fim",last.ToString()),("justificativa","Faixa confirmada no ensaio local"));

    [Fact]
    public async Task ExpansionFreightDocumentCteTotalsReplayAndCancel()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var fields=await FreightFields(d);
        fields.Fields!["protocolo"]="não autorizado";
        var id=await FreightPreview(d,Cte,fields);
        var preview=await d.ReadAsync(Cte,id,ExpansionCt);
        Assert.Equal("61.65",preview.Fields["totalFrete"]);
        Assert.False(preview.Fields.ContainsKey("protocolo"));
        var response=ExpansionValues(("chave",FreightKey("57",21)),("retornoEm",FreightDate),("protocolo",Fresh())) with {Version=2};
        await d.ActAsync(Cte,id,"autorizar-transporte",response,[],ExpansionCt);
        await d.ActAsync(Cte,id,"autorizar-transporte",response,[],ExpansionCt);
        var returned=await d.ReadAsync(Cte,id,ExpansionCt);
        Assert.Equal(3,returned.Record.Version);
        Assert.Equal("21",returned.Fields["numero"]);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Cte,id,"arquivar"));
        await FreightEvent(d,Cte,id);
        var second=await FreightPreview(d,Cte,fields with {Operation=Guid.NewGuid()});
        await Assert.ThrowsAsync<InvalidData>(()=>FreightReturn(d,Cte,second,21));
        Assert.Equal("Cancelado",(await d.ReadAsync(Cte,id,ExpansionCt)).Record.State);
    }

    [Fact]
    public async Task ExpansionFreightDocumentBlocksInvalidatedRangeAndDuplicateProtocol()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var fields=await FreightFields(d);
        var profile=Guid.Parse(fields.Fields!["perfilFiscal"]);
        var rangeId=await d.SaveAsync(FreightDocuments.Range,null,FreightRange(profile),[],ExpansionCt);
        var response=ExpansionValues(("protocolo",Fresh()),("retornoEm",FreightDate)) with {Version=1};
        await d.ActAsync(FreightDocuments.Range,rangeId,"inutilizacao-externa",response,[],ExpansionCt);
        await d.ActAsync(FreightDocuments.Range,rangeId,"inutilizacao-externa",response,[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(FreightDocuments.Range,null,FreightRange(profile,20,22),[],ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,FreightDocuments.Range,rangeId,"arquivar"));
        var id=await FreightPreview(d,Cte,fields);
        foreach(var n in new[]{5,10,18,20})await Assert.ThrowsAsync<InvalidData>(()=>FreightReturn(d,Cte,id,n));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Cte,id,"autorizar-transporte",("chave",FreightKey("57",21)),
            ("protocolo",response.Fields!["protocolo"]),("retornoEm",FreightDate)));
        await FreightReturn(d,Cte,id,21);
        Assert.Equal("Inutilizada",(await d.ReadAsync(FreightDocuments.Range,rangeId,ExpansionCt)).Record.State);
    }

    [Fact]
    public async Task ExpansionFreightDocumentRechecksRangeAndReason()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var fields=await FreightFields(d);
        var profile=Guid.Parse(fields.Fields!["perfilFiscal"]);
        var form=FreightRange(profile);
        form.Fields!["justificativa"]="curta";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(FreightDocuments.Range,null,form,[],ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(FreightDocuments.Range,null,FreightRange(profile,20,19),[],ExpansionCt));
        var draft=await d.SaveAsync(FreightDocuments.Range,null,FreightRange(profile),[],ExpansionCt);
        var cte=await FreightPreview(d,Cte,fields);
        await FreightReturn(d,Cte,cte,17);
        await FreightEvent(d,Cte,cte);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,FreightDocuments.Range,draft,"inutilizacao-externa",("protocolo",Fresh()),("retornoEm",FreightDate)));
        Assert.Equal("Rascunho",(await d.ReadAsync(FreightDocuments.Range,draft,ExpansionCt)).Record.State);
    }

    [Fact]
    public async Task ExpansionFreightDocumentManifestProtectsCteUntilClosure()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var cte=await FreightPreview(d,Cte,await FreightFields(d));
        await FreightReturn(d,Cte,cte,29);
        var fields=await FreightFields(d,true,cte);
        var first=await FreightPreview(d,Manifest,fields);
        var competing=await FreightPreview(d,Manifest,fields with {Operation=Guid.NewGuid()});
        await FreightReturn(d,Manifest,first,29);
        await Assert.ThrowsAsync<InvalidData>(()=>FreightReturn(d,Manifest,competing,30));
        await Assert.ThrowsAsync<InvalidData>(()=>FreightEvent(d,Cte,cte));
        await FreightEvent(d,Manifest,first,true);
        await Assert.ThrowsAsync<InvalidData>(()=>FreightEvent(d,Manifest,first));
        await FreightEvent(d,Cte,cte);
        await Assert.ThrowsAsync<InvalidData>(()=>FreightReturn(d,Manifest,competing,30));
        Assert.Equal("Encerrado",(await d.ReadAsync(Manifest,first,ExpansionCt)).Record.State);
        Assert.Equal("Conferido",(await d.ReadAsync(Manifest,competing,ExpansionCt)).Record.State);
    }

    [Fact]
    public async Task ExpansionFreightDocumentManifestValidatesOwnCargoAndVehicle()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var form=await FreightFields(d,true);
        var own=await FreightPreview(d,Manifest,form);
        await FreightReturn(d,Manifest,own,9);
        form.Grids!["documentosCarga"][0]["chaveDocumento"]=FreightKey("55",113);
        var other=await d.SaveAsync(Manifest,null,form with {Operation=Guid.NewGuid()},[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Manifest,other,"revisar-transporte"));
        await FreightEvent(d,Manifest,own);
        await ActExpanded(d,Manifest,other,"revisar-transporte");
        await FreightReturn(d,Manifest,other,10);
        Assert.Equal("Autorizado",(await d.ReadAsync(Manifest,other,ExpansionCt)).Record.State);
    }

    [Fact]
    public async Task ExpansionFreightDocumentRejectsMixedCargoAndEnvironment()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var cte=await FreightPreview(d,Cte,await FreightFields(d));
        await FreightReturn(d,Cte,cte,19);
        var fields=await FreightFields(d,true,cte,"Produção");
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(Manifest,null,fields,[],ExpansionCt));
        var mixed=await FreightFields(d,true,cte);
        mixed.Grids!["documentosCarga"][0]["chaveDocumento"]=FreightKey("55",11);
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(Manifest,null,mixed,[],ExpansionCt));
        mixed.Fields!["operacao"]="Carga própria";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(Manifest,null,mixed,[],ExpansionCt));
    }

    [Fact]
    public async Task ExpansionFreightDocumentValidatesKeysAndEventDates()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var fields=await FreightFields(d);
        var id=await FreightPreview(d,Cte,fields);
        var key=FreightKey("57",42);
        var bad=key[..43]+(key[43]=='1'?'0':'1');
        foreach(var sample in new[]{bad,FreightKey("58",42),FreightKey("57",42,"50123456000117"),FreightKey("57",42,series:8)})
            await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Cte,id,"autorizar-transporte",("chave",sample),
                ("protocolo",Fresh()),("retornoEm",FreightDate)));
        foreach(var date in new[]{"2026-10-09","2026-11-01","2100-10-11"})
            await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Cte,id,"autorizar-transporte",("chave",key),
                ("protocolo",Fresh()),("retornoEm",date)));
        await FreightReturn(d,Cte,id,42);
        var record=await d.ReadAsync(Cte,id,ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Cte,id,"cancelar-transporte",("evento",record.Fields["protocolo"]),
            ("eventoEm",FreightDate),("motivo","Evento incorreto")));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Cte,id,"cancelar-transporte",("evento",Fresh()),
            ("eventoEm","2026-10-10"),("motivo","Evento anterior")));
    }

    [Fact]
    public async Task ExpansionFreightDocumentGuardsTaxAndRequiredCargo()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var fields=await FreightFields(d);
        fields.Fields!["icms"]="11.99";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(Cte,null,fields,[],ExpansionCt));
        fields.Fields["icms"]="12.00";
        fields.Grids!["documentosCarga"].Add(new(fields.Grids["documentosCarga"][0]));
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(Cte,null,fields,[],ExpansionCt));
        fields.Grids["documentosCarga"].Clear();
        var draft=await d.SaveAsync(Cte,null,fields,[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Cte,draft,"revisar-transporte"));
        fields.Grids["documentosCarga"].Add(new(){{"chaveDocumento",FreightKey("55",17)}});
        fields.Fields.Remove("cpf");
        await d.SaveAsync(Cte,draft,fields with {Operation=Guid.NewGuid(),Version=1},[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Cte,draft,"revisar-transporte"));
    }

    [Fact]
    public async Task ExpansionFreightDocumentProtectsProfileAndReviewSnapshots()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var form=await FreightFields(d);
        var profile=Guid.Parse(form.Fields!["perfilFiscal"]);
        var id=await FreightPreview(d,Cte,form);
        var fields=FreightSetup() with {Version=1};
        fields.Fields!["serie"]="9";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(CteProfile,profile,fields,[],ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,CteProfile,profile,"arquivar"));
        fields.Fields["serie"]="7";
        await d.SaveAsync(CteProfile,profile,fields,[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>FreightReturn(d,Cte,id,14));
        await ActExpanded(d,Cte,id,"reabrir-transporte");
        await ActExpanded(d,Cte,id,"revisar-transporte");
        await ActExpanded(d,Cte,id,"rejeicao-transporte",("motivo","Conferir operação"));
        Assert.Equal("Rejeitado",(await d.ReadAsync(Cte,id,ExpansionCt)).Record.State);
        form.Fields["carga"]="380.17";
        await d.SaveAsync(Cte,id,form with {Operation=Guid.NewGuid(),Version=5},[],ExpansionCt);
        await ActExpanded(d,Cte,id,"revisar-transporte");
        await FreightReturn(d,Cte,id,14);
        Assert.Equal("380.17",(await d.ReadAsync(Cte,id,ExpansionCt)).Fields["carga"]);
    }

    [Fact]
    public async Task ExpansionFreightDocumentProfileIdentityAndPermissions()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var fields=FreightSetup();
        await d.SaveAsync(CteProfile,null,fields,[],ExpansionCt);
        fields.Fields!["serie"]="007";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(CteProfile,null,fields with {Operation=Guid.NewGuid()},[],ExpansionCt));
        var bad=FreightSetup(true);
        bad.Fields!["cnpj"]="11222333000100";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(ManifestProfile,null,bad,[],ExpansionCt));
        await d.SaveAsync(CteProfile,null,FreightSetup(false,"Produção"),[],ExpansionCt);
        var restricted=new ExpansionDirectory(db,await SignIn(db,"tecnico"),Products.Find("logistica")!,new(null,0,false));
        foreach(var name in new[]{Cte,Manifest,CteProfile,ManifestProfile,FreightDocuments.Range,ManifestBoard,CteBoard})
            Assert.Throws<AccessDenied>(()=>restricted.Resolve(name));
        await Assert.ThrowsAsync<AccessDenied>(()=>restricted.FreightChoicesAsync(Cte,ExpansionCt));
        await Assert.ThrowsAsync<AccessDenied>(()=>restricted.FreightBoardAsync(CteBoard,"","","","","","",false,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionFreightDocumentBoardFiltersByIssuerMonthStateAndCargo()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var fields=await FreightFields(d);
        var id=await FreightPreview(d,Cte,fields);
        await FreightReturn(d,Cte,id,22);
        await d.SaveAsync(Cte,null,fields with {Operation=Guid.NewGuid()},[],ExpansionCt);
        var profile=fields.Fields!["perfilFiscal"];
        var board=await d.FreightBoardAsync(CteBoard,"2026-10",FreightKey("55",111),"Autorizado","Homologação",profile,"grade",true,ExpansionCt);
        var row=Assert.Single(board.Results);
        Assert.Equal(id,row.Id);
        Assert.Equal("22",row.Number);
        Assert.Equal(380.15m,row.Amount);
        Assert.Equal("grade",board.View);
        Assert.True(board.Paused);
        Assert.Empty((await d.FreightBoardAsync(CteBoard,"2026-09","","","",profile,"",false,ExpansionCt)).Results);
        Assert.Empty((await d.FreightBoardAsync(CteBoard,"","","","Produção",profile,"",false,ExpansionCt)).Results);
        await Assert.ThrowsAsync<InvalidData>(()=>d.FreightBoardAsync(CteBoard,"","","Encerrado","","","",false,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>d.FreightBoardAsync(CteBoard,"","","","",Fresh(),"",false,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionFreightDocumentMatchesShipmentAndFindsLinkedKeyWithoutChangingStock()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var fields=await FreightFields(d);
        var lot=await AddExpanded(d,"recebimento",("nome","Caixas"),("lote",Fresh()),("quantidade","4"),
            ("data","2026-10-10"),("depositante",fields.Fields!["destinatario"]),("depois","true"));
        await ActExpanded(d,"estoque",lot,"alocar",("local","D-11"));
        var name="Saída "+Fresh();
        var order=await AddExpanded(d,"pedidos",("nome",name),("lote",lot.ToString()),("quantidade","2"),("data",FreightDate));
        await ActExpanded(d,"pedidos",order,"separar");
        var plate=Fresh()[..7].ToUpperInvariant();
        var car=await AddExpanded(d,"frota",("nome","Teste "+Fresh()),("placa",plate),("km","1"),("status","Disponível"));
        await ActExpanded(d,"pedidos",order,"romaneio",("veiculo",car.ToString()),("destino","Depósito de teste"));
        var delivery=Assert.Single((await d.ListAsync("entregas",name,1,ExpansionCt)).Items);
        fields.Fields["entrega"]=delivery.Id.ToString();
        fields.Fields["placa"]="XYZ9K99";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(Cte,null,fields,[],ExpansionCt));
        fields.Fields.Remove("placa");
        var cte=await FreightPreview(d,Cte,fields);
        await FreightReturn(d,Cte,cte,77);
        var doc=await d.ReadAsync(Cte,cte,ExpansionCt);
        Assert.Equal(car.ToString(),doc.Fields["veiculo"]);
        Assert.Equal(plate,doc.Fields["placa"]);
        var trace=await d.TraceAsync(WarehouseTrace.Documents,doc.Fields["chave"],"CT-e","Em rota","grade",false,ExpansionCt);
        var match=Assert.Single(trace.Results);
        Assert.Equal(Cte+"/"+cte,match.Path);
        Assert.Equal(delivery.Name,match.Title);
        Assert.Equal("77",match.Code);
        Assert.Equal("2",(await d.ReadAsync("estoque",lot,ExpansionCt)).Fields["saldo"]);
    }
}
