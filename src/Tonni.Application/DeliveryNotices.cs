using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;
using static Tonni.Application.ExpansionDirectory;

namespace Tonni.Application;

public sealed record DeliveryMessage(string Title,string Text,string Date);
public sealed record DeliveryInbox(DeliveryMessage[] Messages,bool MayReview,int? Stars);
public sealed record DeliveryReview(int Nota,string? Comentario=null);

public static partial class DeliveryTracking
{
    internal static readonly string[] CustomerEvents=["saida","proximo","avaliar","insucesso"];
    private static bool Enabled(Dictionary<string,string> fields,string key)=>fields.GetValueOrDefault(key)=="true";
    internal static Task<ExpansionRecord?> SettingsAsync(TonniDb db,ExpansionRecord row,CancellationToken ct)=>
        Unit(db,row,Settings).AsNoTracking().SingleOrDefaultAsync(x=>x.State=="Ativo",ct);

    private static void Notice(TonniDb db,ExpansionRecord owner,string name,string code,string text,
        DateTimeOffset now,bool queued,Guid? route=null,string? monday=null)
    {
        var fields=new Dictionary<string,string>{
            ["nome"]=name,["tipo"]=code,["criado"]=Stamp(now),["mensagem"]=text
        };
        if(route!=null)fields["roteiro"]=route.Value.ToString();
        if(monday!=null)fields["semana"]=monday;
        if(!queued)fields["publicado"]=Stamp(now);
        db.ExpansionRecords.Add(new ExpansionRecord{CompanyId=owner.CompanyId,BranchId=owner.BranchId,Kind=Notices,
            Name=name,State=queued?"Em fila":"Disponível",Changed=now,AuthorId=owner.AuthorId,Data=JsonSerializer.Serialize(fields)});
    }

    internal static async Task<bool> NotifyAsync(TonniDb db,ExpansionRecord route,Dictionary<string,string> data,
        string code,DateTimeOffset now,CancellationToken ct,Dictionary<string,string>? gps=null)
    {
        if(!data.ContainsKey("acessoRota"))return false;
        var profile=await SettingsAsync(db,route,ct);
        if(profile==null)return false;
        var config=Read(profile);
        if(!Enabled(config,code))return false;
        var (title,key,defaultText)=code switch {
            "saida"=>("Saiu para entrega","textoSaida","Olá, {nome}! Seu pedido saiu para entrega."),
            "proximo"=>("Estamos chegando","textoProximo","Olá, {nome}! Sua entrega está próxima."),
            "insucesso"=>("Tentativa de entrega","textoInsucesso","Olá, {nome}! Não foi possível concluir a entrega. Aguarde o reagendamento."),
            "avaliar"=>("Avalie sua entrega","textoAvaliacao","Olá, {nome}! Como foi a entrega? Escolha uma nota de 1 a 5."),
            _=>throw new InvalidOperationException("Evento de entrega desconhecido.")
        };
        var text=config.GetValueOrDefault(key,defaultText);
        var arrival=code is "saida" or "proximo" && Enabled(config,"previsaoAvisos")?Estimate(data,config,gps,now):null;
        var withTime=text.Contains("{previsao}",StringComparison.Ordinal);
        var message=Regex.Replace(text,@"\{(nome|pedido|previsao)\}",m=>m.Groups[1].Value switch{
            "nome"=>data["destinatario"],"pedido"=>route.Name,_=>arrival??"sem previsão"
        });
        if(arrival!=null && !withTime)message+=" Previsão de chegada em "+arrival+".";
        Notice(db,route,title,code,message,now,Enabled(config,"fila"),route.Id);
        return true;
    }

    internal static async Task CancelPendingAsync(TonniDb db,ExpansionRecord row,Dictionary<string,string> data,CancellationToken ct)
    {
        var pending=await Unit(db,row,Notices).Where(x=>x.State=="Em fila").ToListAsync(ct);
        foreach(var item in pending)
        {
            var fields=Read(item);
            if(row.Kind==Route ? fields.GetValueOrDefault("roteiro")!=row.Id.ToString() :
                !row.Archived && row.State=="Ativo" && Enabled(data,fields["tipo"]))continue;
            item.State="Cancelado";
            Store(item,fields,DateTimeOffset.UtcNow);
        }
    }

    public static async Task<DeliveryInbox?> CustomerAsync(TonniDb db,DeliveryGrant grant,DeliveryReview? review,CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow;
        var route=await AuthorizeAsync(db,Route,grant,now,ct);
        if(route==null)return null;
        var routeId=route.Id.ToString();
        var data=Read(route);
        var entries=await Unit(db,route,Notices).AsNoTracking()
            .Where(x=>x.State=="Disponível" && x.Data.Contains(routeId)).OrderByDescending(x=>x.Changed).ThenBy(x=>x.Id).ToArrayAsync(ct);
        var messages=entries.Select(x=>(Row:x,Data:Read(x))).Where(x=>x.Data.GetValueOrDefault("roteiro")==routeId).ToArray();
        int? rating=int.TryParse(data.GetValueOrDefault("avaliacao"),out var previous)?previous:null;
        var mayReview=rating==null && data.ContainsKey("entregueEm") && messages.Any(x=>x.Data["tipo"]=="avaliar");
        if(review!=null)
        {
            var comment=review.Comentario?.Trim()??"";
            if(!mayReview || review.Nota is <1 or >5 || comment.Length>500)
                throw new InvalidData("A avaliação exige uma entrega pendente de nota, de 1 a 5 e até 500 caracteres.");
            data["avaliacao"]=review.Nota.ToString(Inv);
            if(comment.Length>0)data["comentario"]=comment;
            rating=review.Nota;
            mayReview=false;
            Store(route,data,now);
            await db.SaveChangesAsync(ct);
        }
        return new(messages.Select(x=>new DeliveryMessage(x.Row.Name,x.Data["mensagem"],x.Data["publicado"])).ToArray(),mayReview,rating);
    }

    private static async Task<string> ReportAsync(TonniDb db,ExpansionRecord owner,DateOnly start,DateOnly end,CancellationToken ct)
    {
        bool InWeek(Dictionary<string,string> fields,string date)=>DateOnly.TryParseExact(fields.GetValueOrDefault(date),"yyyy-MM-dd",Inv,
            DateTimeStyles.None,out var day) && day>=start && day<end;
        decimal Value(Dictionary<string,string> fields,string key)=>decimal.TryParse(fields.GetValueOrDefault(key),Inv,out var n)?n:0;
        var journeys=await Unit(db,owner,"viagens").AsNoTracking().Where(x=>x.State=="Concluída").ToListAsync(ct);
        var trips=journeys.Select(Read).Where(x=>InWeek(x,"retorno")).ToArray();
        var cost=trips.Sum(x=>Value(x,"custo"));
        var km=trips.Sum(x=>Value(x,"distancia"));
        var br=CultureInfo.GetCultureInfo("pt-BR");
        var price=km>0?(cost/km).ToString("C2",br)+"/km":"sem quilometragem para custo médio";
        var fuel=await Unit(db,owner,"abastecimentos").AsNoTracking().Where(x=>x.State=="Confirmado").ToListAsync(ct);
        var alerts=fuel.Select(Read).Count(x=>InWeek(x,"data") && x.ContainsKey("alerta"));
        return $"Frota de {start:dd/MM/yyyy} a {end.AddDays(-1):dd/MM/yyyy} · {trips.Length} viagens concluídas, "+
            km.ToString("N0",br)+" km, custos de viagem de "+cost.ToString("C2",br)+", "+price+
            $". Alertas de consumo abaixo da meta na semana · {alerts}.";
    }

    // A fila publica somente no portal do destinatário. O compartilhamento externo é uma ação humana separada.
    public static async Task<int> PublishAsync(TonniDb db,DateTimeOffset now,CancellationToken ct)
    {
        if(db.ProductSlug!="logistica")return 0;
        if(db.Database.CurrentTransaction==null)throw new InvalidOperationException("A publicação exige uma transação.");
        var profiles=await db.ExpansionRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(x=>x.Kind==Settings && !x.Archived && x.State=="Ativo").OrderBy(x=>x.CompanyId).ThenBy(x=>x.BranchId).ToArrayAsync(ct);
        int count=0;
        var local=TimeZoneInfo.ConvertTime(now,Zone);
        var monday=DateOnly.FromDateTime(local.Date);
        var week=monday.ToString("yyyy-MM-dd",Inv);
        foreach(var candidate in profiles)
        {
            if(!await DbScope.LockCompanyAsync(db,candidate.CompanyId,ct,true) ||
               !await DbScope.LockActiveBranchAsync(db,candidate.CompanyId,candidate.BranchId,ct))continue;
            var profile=await SettingsAsync(db,candidate,ct);
            if(profile==null)continue;
            var config=Read(profile);
            var items=await Unit(db,profile,Notices).Where(x=>x.State=="Em fila").OrderBy(x=>x.Changed).Take(200).ToListAsync(ct);
            foreach(var item in items)
            {
                var fields=Read(item);
                var routeId=Guid.Parse(fields["roteiro"]);
                var route=await Unit(db,profile,Route).AsNoTracking().SingleOrDefaultAsync(x=>x.Id==routeId,ct);
                if(route==null || !Valid(route,Read(route),now) || !Enabled(config,fields["tipo"]))
                    item.State="Cancelado";
                else
                {
                    item.State="Disponível";
                    fields["publicado"]=Stamp(now);
                    count++;
                }
                Store(item,fields,now);
            }
            if(!Enabled(config,"resumo") || local.DayOfWeek!=DayOfWeek.Monday || local.Hour<7)continue;
            var reports=await Unit(db,profile,Notices).AsNoTracking().Where(x=>x.Name=="Resumo semanal da frota" && x.Data.Contains(week)).ToListAsync(ct);
            if(reports.Any(x=>Read(x).GetValueOrDefault("semana")==week))continue;
            Notice(db,profile,"Resumo semanal da frota","resumo",
                await ReportAsync(db,profile,monday.AddDays(-7),monday,ct),now,false,monday:week);
            count++;
        }
        await db.SaveChangesAsync(ct);
        return count;
    }
}
