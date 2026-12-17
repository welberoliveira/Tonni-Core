using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow
{
    private async Task BindFreightDocumentAsync(ExpansionRecord row,Dictionary<string,string> data,bool checking,CancellationToken ct)
    {
        var revisions=new List<string>();
        async Task<ExpansionRecord> Bind(string source,string field)
        {
            var linked=await RefAsync(source,data,field,ct);
            revisions.Add($"{linked.Id}/{linked.Version}");
            return linked;
        }
        var profile=await Bind(FreightDocuments.Profile(row.Kind),"perfilFiscal");
        var setup=Read(profile);
        await CheckFreightIssuerAsync(setup,ct);
        data["cnpjEmissor"]=setup["cnpj"];
        data["emissor"]=profile.Name;
        data["serie"]=setup["serie"];
        data["ambiente"]=setup["ambiente"];
        data["numeroAnterior"]=setup["ultimo"];
        if(row.Kind==FreightDocuments.Range)
        {
            Need(Number(data,"ano")<=DateTime.Today.Year,"A faixa não pode ser de um ano futuro.");
            Need(Number(data,"inicio")<=Number(data,"fim"),"O número inicial não pode superar o final.");
            Need(data["justificativa"].Length is >=15 and <=255,"Use entre 15 e 255 caracteres na justificativa.");
            await CheckFreightNumbersAsync(data,row.Kind,Number(data,"inicio"),Number(data,"fim"),ct);
            return;
        }
        Need(FreightDocuments.Digits(data["ibgeOrigem"],7) && FreightDocuments.Digits(data["ibgeDestino"],7),
            "Informe os sete dígitos dos códigos de município.");
        if(data.ContainsKey("entrega"))
        {
            var delivery=await Bind("entregas","entrega");
            var vehicle=Read(delivery)["veiculo"];
            Need(!data.TryGetValue("veiculo",out var selected) || selected==vehicle,
                "O veículo precisa ser o mesmo do romaneio.");
            data["veiculo"]=vehicle;
            data["romaneio"]=delivery.Name;
        }
        if(data.ContainsKey("veiculo"))
        {
            var truck=await Bind("frota","veiculo");
            var plate=Read(truck)["placa"];
            Need(Value(data,"placa")=="" || Plate(plate)==Plate(data["placa"]),"A placa difere da ficha do veículo.");
            data["placa"]=plate;
        }
        if(data.ContainsKey("placa"))
        {
            var plate=Plate(data["placa"]);
            Need(plate.Length==7 && plate.All(char.IsAsciiLetterOrDigit),"Use sete caracteres para a placa.");
            data["placa"]=plate;
        }
        if(data.ContainsKey("condutor"))
        {
            var driver=await Bind("motoristas","condutor");
            var info=Read(driver);
            Need(Value(info,"status")=="Ativo","Escolha um motorista ativo.");
            Need(Value(data,"motorista")=="" || driver.Name==data["motorista"],"O nome do condutor difere da ficha.");
            data["motorista"]=driver.Name;
            if(info.TryGetValue("cpf",out var cpf))
            {
                Need(Value(data,"cpf")=="" || BrazilianTaxDocument.Normalize(data["cpf"])==BrazilianTaxDocument.Normalize(cpf),
                    "O CPF difere do cadastro do condutor.");
                data["cpf"]=cpf;
            }
        }
        if(data.TryGetValue("cpf",out var raw))
        {
            var cpf=BrazilianTaxDocument.Normalize(raw);
            if(cpf is not {Length:11} || !BrazilianTaxDocument.HasValidCheckDigits(cpf))
                throw new InvalidData("Confira o CPF do motorista.");
            data["cpf"]=cpf;
        }
        if(checking && data["modal"]=="Rodoviário")
            Need(data.ContainsKey("cpf") && data.ContainsKey("motorista") && data.ContainsKey("placa") && data.ContainsKey("ufVeiculo"),
                "Confira veículo, UF, motorista e CPF para o transporte rodoviário.");
        if(row.Kind==FreightDocuments.Cte)
        {
            Need(FreightDocuments.Digits(data["cfop"],4),"Use quatro dígitos no CFOP.");
            var payer=data["tomador"] switch {"Expedidor"=>"expedidor","Recebedor"=>"recebedor","Outros"=>"outroTomador",
                "Remetente"=>"remetente",_=>"destinatario"};
            Need(!checking || data.ContainsKey(payer),"Identifique o tomador escolhido.");
            foreach(var party in new[]{"remetente","destinatario","expedidor","recebedor"})
                if(data.ContainsKey(party))
                {
                    var person=await Bind("depositantes",party);
                    data["nome_"+party]=person.Name;
                    data["doc_"+party]=Value(Read(person),"documento");
                }
            var total=Number(data,"frete")+Number(data,"pedagio")+Number(data,"outros");
            data["totalFrete"]=Format(total);
            if(data.ContainsKey("icms"))
            {
                Need(data.ContainsKey("base") && data.ContainsKey("aliquota"),"Informe base e alíquota para conferir o ICMS informado.");
                Need(decimal.Round(Number(data,"base")*Number(data,"aliquota")/100m,2,MidpointRounding.AwayFromZero)==Number(data,"icms"),
                    "O valor informado diverge do cálculo simples de base vezes alíquota.");
            }
        }
        await CheckFreightLoadAsync(row,data,checking,revisions,ct);
        if(!checking)return;
        var revision=string.Join(";",revisions);
        Need(!data.TryGetValue("revisoes",out var saved) || saved==revision,
            "Os cadastros vinculados mudaram. Volte ao rascunho e confira a prévia novamente.");
        data["revisoes"]=revision;
        static string Plate(string value)=>value.Replace("-","").ToUpperInvariant();
    }

    private async Task CheckFreightLoadAsync(ExpansionRecord row,Dictionary<string,string> data,bool checking,List<string> revisions,CancellationToken ct)
    {
        var lines=FreightDocuments.Cargo(data);
        Need(!checking || lines.Count>0,"Vincule pelo menos um documento da carga.");
        var manifest=row.Kind==FreightDocuments.Manifest;
        var thirdParty=manifest && data["operacao"]!="Carga própria";
        var keys=new HashSet<string>(StringComparer.Ordinal);
        var refs=new HashSet<string>(StringComparer.Ordinal);
        var descriptions=new List<string>();
        foreach(var line in lines)
        {
            if(thirdParty)
            {
                Need(!line.ContainsKey("chaveDocumento") && line.ContainsKey("conhecimento"),
                    "Para frete de terceiros, selecione somente CT-es autorizados.");
                var cte=await RefAsync(FreightDocuments.Cte,line,"conhecimento",ct);
                var linked=Read(cte);
                Need(cte.State=="Autorizado" && linked["cnpjEmissor"]==data["cnpjEmissor"] && linked["ambiente"]==data["ambiente"],
                    "O CT-e precisa estar autorizado para o mesmo emitente e ambiente.");
                Need(!Earlier(data["data"],linked["retornoEm"]),"O manifesto não pode anteceder a autorização do CT-e.");
                Need(refs.Add(cte.Id.ToString()),"Há um CT-e repetido na carga.");
                revisions.Add($"{cte.Id}/{cte.Version}");
                descriptions.Add(cte.Name+" · "+linked["chave"]);
            }
            else
            {
                var key=Value(line,"chaveDocumento");
                Need(!line.ContainsKey("conhecimento") && FreightDocuments.ValidDocumentKey(key,"55"),
                    "Informe uma chave válida de NF-e de 44 dígitos por linha.");
                Need(keys.Add(key),"Há uma NF-e repetida na carga.");
                descriptions.Add(key);
            }
        }
        if(keys.Count>0)
        {
            var available=keys.ToArray();
            var imports=await directory.Scope(WarehouseInvoice.Key).AsNoTracking()
                .Where(item=>!item.Archived && available.Contains(item.Name)).ToArrayAsync(ct);
            Need(imports.All(item=>Read(item)["ambiente"]==data["ambiente"]),"A NF-e importada pertence a outro ambiente.");
        }
        if(manifest && checking)
        {
            var open=await directory.Scope(FreightDocuments.Manifest).AsNoTracking()
                .Where(m=>!m.Archived && m.State=="Autorizado" && m.Id!=row.Id).ToArrayAsync(ct);
            foreach(var fields in open.Select(Read).Where(m=>m["ambiente"]==data["ambiente"]))
            {
                Need(!FreightDocuments.Cargo(fields).Any(line=>refs.Contains(Value(line,"conhecimento")) || keys.Contains(Value(line,"chaveDocumento"))),
                    "Um dos documentos já está em um manifesto aberto neste ambiente.");
                Need(!data.ContainsKey("placa") || Value(fields,"placa")!=data["placa"],"O veículo já possui um manifesto aberto neste ambiente.");
            }
        }
        data["cargaVinculada"]=string.Join("\n",descriptions);
    }
}
