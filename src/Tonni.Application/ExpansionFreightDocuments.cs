using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public static class FreightDocuments
{
    public const string Cte="conhecimentos", Manifest="manifestos", Range="faixas-cte",
        CteProfile="perfil-cte", ManifestProfile="perfil-mdfe", CteBoard="painel-cte", ManifestBoard="painel-mdfe";
    public static bool ManifestKind(string key)=> key is Manifest or ManifestProfile or ManifestBoard;
    public static string Profile(string key)=>ManifestKind(key)?ManifestProfile:CteProfile;
    public static string Register(string key)=>ManifestKind(key)?Manifest:Cte;
    public static string Board(string key)=>ManifestKind(key)?ManifestBoard:CteBoard;
    public static string Model(string key)=>ManifestKind(key)?"MDF-e":"CT-e";
    public static string[] States(string key)=>ManifestKind(key)
        ?["Rascunho","Conferido","Rejeitado","Autorizado","Encerrado","Cancelado"]
        :["Rascunho","Conferido","Rejeitado","Autorizado","Cancelado"];
    public static List<Dictionary<string,string>> Cargo(IReadOnlyDictionary<string,string> data)=>
        JsonSerializer.Deserialize<List<Dictionary<string,string>>>(data.GetValueOrDefault("documentosCarga")??"[]")??[];
    internal static bool ValidDocumentKey(string key,string model) => NfeXml.ValidKey(key) && key.Substring(20,2)==model
        && key.AsSpan(25,9).ContainsAnyExcept('0') && BrazilianTaxDocument.HasValidCheckDigits(key.Substring(6,14));
    internal static bool Digits(string input,int length)=>input.Length==length && input.All(char.IsAsciiDigit);
    internal static string Cnpj(string value)
    {
        var cnpj=BrazilianTaxDocument.Normalize(value);
        if(cnpj is not { Length:14 } || !BrazilianTaxDocument.HasValidCheckDigits(cnpj))
            throw new InvalidData("Confira o CNPJ do emitente.");
        return cnpj;
    }
}

internal sealed partial class ExpansionWorkflow
{
    private async Task SaveFreightDocumentAsync(ExpansionRecord row,Dictionary<string,string> data,bool editing,CancellationToken ct)
    {
        foreach(var key in new[]{"serie","ultimo","ano","inicio","fim","volumes"})
            if(data.ContainsKey(key))data[key]=Number(data,key).ToString("0",CultureInfo.InvariantCulture);
        var registry=Value(data,"rntrc");
        Need(registry.Length<=8 && registry.All(char.IsAsciiDigit),"Informe até oito dígitos para o RNTRC.");
        if(row.Kind is FreightDocuments.CteProfile or FreightDocuments.ManifestProfile)
        {
            var tax=data["cnpj"]=FreightDocuments.Cnpj(data["cnpj"]);
            await CheckFreightIssuerAsync(data,ct);
            if(row.Kind==FreightDocuments.CteProfile)
                Need(FreightDocuments.Digits(data["cfopLocal"],4) && FreightDocuments.Digits(data["cfopFora"],4),
                    "Use quatro dígitos nos dois CFOPs.");
            if(editing)
            {
                var previous=Read(row);
                if(new[]{"cnpj","serie","ambiente","cadastro"}.Any(k=>Value(previous,k)!=Value(data,k)))
                {
                    var reference=row.Id.ToString();
                    Need(!await directory.Db.ExpansionRecords.AnyAsync(r=>r.CompanyId==row.CompanyId && !r.Archived
                        && r.Id!=row.Id && r.Data.Contains(reference),ct),"O perfil está em uso. Crie outro para trocar emitente, ambiente ou série.");
                }
            }
            var profiles=await directory.Db.ExpansionRecords.AsNoTracking()
                .Where(r=>r.CompanyId==row.CompanyId && r.Kind==row.Kind && !r.Archived && r.Id!=row.Id && r.Data.Contains(tax)).ToArrayAsync(ct);
            Need(!profiles.Select(Read).Any(p=>p["cnpj"]==tax && p["serie"]==data["serie"] && p["ambiente"]==data["ambiente"]),
                "A empresa já possui esta série para o emitente e o ambiente.");
            return;
        }
        row.State="Rascunho";
        data["situacao"]=row.State;
        await BindFreightDocumentAsync(row,data,false,ct);
    }

    private async Task CheckFreightIssuerAsync(Dictionary<string,string> profile,CancellationToken ct)
    {
        if(!profile.ContainsKey("cadastro"))return;
        var source=await RefAsync("cadastro-fiscal",profile,"cadastro",ct);
        var details=Read(source);
        Need(BrazilianTaxDocument.Normalize(details["cnpj"])==profile["cnpj"] && Value(details,"status")!="Inativo",
            "O cadastro fiscal deve estar ativo e ter o mesmo CNPJ do emitente.");
    }

    // Todas as gravações passam pelo bloqueio de empresa e de filial do diretório.
    private async Task CheckFreightNumbersAsync(Dictionary<string,string> data,string kind,decimal start,decimal end,
        CancellationToken ct)
    {
        var profile=data["perfilFiscal"];
        var documents=await directory.Scope(FreightDocuments.Register(kind)).AsNoTracking()
            .Where(r=>!r.Archived && (r.State=="Autorizado" || r.State=="Encerrado" || r.State=="Cancelado")
                && r.Data.Contains(profile)).ToArrayAsync(ct);
        bool Conflicts(Dictionary<string,string> other) => other["perfilFiscal"]==profile &&
            ((Number(other,"numero")>=start && Number(other,"numero")<=end)
              || data.ContainsKey("protocolo") && data["protocolo"]==other["protocolo"]);
        Need(!documents.Select(Read).Any(Conflicts),"O número ou protocolo já foi registrado nesta série, inclusive entre os cancelados.");
        if(kind==FreightDocuments.Manifest)return;
        var ranges=await directory.Scope(FreightDocuments.Range).AsNoTracking()
            .Where(r=>!r.Archived && r.State=="Inutilizada" && r.Data.Contains(profile)).ToArrayAsync(ct);
        Need(!ranges.Select(Read).Any(r=>r["perfilFiscal"]==profile && (Number(r,"inicio")<=end && Number(r,"fim")>=start
            || data.ContainsKey("protocolo") && r["protocolo"]==data["protocolo"])),
            "A numeração ou o protocolo coincide com uma faixa de inutilização registrada.");
    }

    private async Task RegisterFreightReturnAsync(ExpansionRecord row,Dictionary<string,string> data,
        Dictionary<string,string> input,CancellationToken ct)
    {
        var key=input["chave"];
        var issued=input["retornoEm"];
        Need(!Earlier(issued,data["data"]) && !Earlier(Today(),issued),"O retorno deve estar entre a data da operação e hoje.");
        Need(FreightDocuments.ValidDocumentKey(key,row.Kind==FreightDocuments.Cte?"57":"58")
            && key.Substring(6,14)==data["cnpjEmissor"] && key.Substring(22,3)==data["serie"].PadLeft(3,'0')
            && key.Substring(2,4)==issued.Substring(2,2)+issued.Substring(5,2),
            "Confira o modelo, dígito, mês, CNPJ e série da chave de acesso.");
        data["chave"]=key;
        data["numero"]=key.Substring(25,9).TrimStart('0');
        data["protocolo"]=input["protocolo"];
        data["retornoEm"]=issued;
        var number=Number(data,"numero");
        Need(number>Number(data,"numeroAnterior"),"O número informado deve superar o último número anterior ao controle local.");
        await CheckFreightNumbersAsync(data,row.Kind,number,number,ct);
        row.State="Autorizado";
    }

    private async Task ActFreightDocumentAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        switch(action)
        {
            case "inutilizacao-externa":
                Need(!Earlier(Today(),fields["retornoEm"]) && !Earlier(fields["retornoEm"],data["ano"]+"-01-01"),
                    "Informe uma data de retorno entre o início do ano da faixa e hoje.");
                data["protocolo"]=fields["protocolo"];
                data["retornoEm"]=fields["retornoEm"];
                await BindFreightDocumentAsync(row,data,true,ct);
                row.State="Inutilizada";
                break;
            case "revisar-transporte":
                await BindFreightDocumentAsync(row,data,true,ct);
                data.Remove("motivo");
                row.State="Conferido";
                break;
            case "reabrir-transporte":
            case "rejeicao-transporte":
                data.Remove("revisoes");
                row.State=action=="reabrir-transporte"?"Rascunho":"Rejeitado";
                if(row.State=="Rejeitado")data["motivo"]=fields["motivo"];
                break;
            case "autorizar-transporte":
                await BindFreightDocumentAsync(row,data,true,ct);
                await RegisterFreightReturnAsync(row,data,fields,ct);
                break;
            case "cancelar-transporte":
            case "encerrar-manifesto":
                Need(!Earlier(fields["eventoEm"],data["retornoEm"]) && !Earlier(Today(),fields["eventoEm"]),
                    "O evento deve ocorrer entre a autorização e hoje.");
                Need(fields["evento"]!=data["protocolo"],"Use o protocolo do evento, diferente do de autorização.");
                if(row.Kind==FreightDocuments.Cte)
                {
                    var code=row.Id.ToString();
                    var related=await directory.Scope(FreightDocuments.Manifest).AsNoTracking()
                        .Where(r=>!r.Archived && r.State=="Autorizado" && r.Data.Contains(code)).ToListAsync(ct);
                    Need(!related.Any(r=>FreightDocuments.Cargo(Read(r)).Any(line=>Value(line,"conhecimento")==code)),
                        "O CT-e integra um manifesto em aberto. Confira o retorno do manifesto antes de cancelar.");
                }
                data["evento"]=fields["evento"];
                data["eventoEm"]=fields["eventoEm"];
                row.State=action=="cancelar-transporte"?"Cancelado":"Encerrado";
                if(row.State=="Cancelado")data["motivo"]=fields["motivo"];
                break;
            default:throw new InvalidData("Evento de transporte indisponível.");
        }
        data["situacao"]=row.State;
    }
}
