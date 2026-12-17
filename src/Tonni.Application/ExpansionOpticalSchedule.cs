using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;
using static Tonni.Application.ExpansionDirectory;

namespace Tonni.Application;

public sealed record OpticalSlot(Guid Id,string Name,string Staff,string Status,string Time);
public sealed record OpticalSchedule(string Day,string Staff,string Start,string Finish,int Minutes,
    IReadOnlyList<ExpansionOption> People,List<OpticalSlot> Bookings,List<OpticalSlot> Queue,List<string> Open)
{
    internal static bool Parse(string? value,out DateTime time)=>DateTime.TryParseExact(value,
        ["yyyy-MM-dd'T'HH:mm","yyyy-MM-dd'T'HH:mm:ss"],CultureInfo.InvariantCulture,DateTimeStyles.None,out time);
    internal static bool Released(string status)=>status is "Cancelada" or "Não compareceu";

    internal static bool Overlap(ExpansionRecord record,DateTime start,DateTime end,string person,string client)
    {
        if(Released(record.State)) return false;
        var data=Read(record);
        var same=(person!="" && data.GetValueOrDefault("responsavel")==person) ||
            (client!="" && data.GetValueOrDefault("cliente")==client);
        return same && Parse(data.GetValueOrDefault("inicio"),out var time)
            && int.TryParse(data.GetValueOrDefault("duracao"),out var duration)
            && duration is >0 and <=1440 && time<end && time.AddMinutes(duration)>start;
    }

    public static async Task<OpticalSchedule> ReadAsync(ExpansionDirectory directory,string? day,string? staff,
        string? start,string? finish,string? minutes,CancellationToken ct)
    {
        var resource=directory.Resolve("agenda");
        directory.Resolve("fila-balcao");
        var people=await directory.OptionsAsync(resource.Fields.Single(f=>f.Key=="responsavel"),ct);
        staff??="";
        day=string.IsNullOrEmpty(day)?DateTime.Today.ToString("yyyy-MM-dd"):day;
        start=string.IsNullOrEmpty(start)?"08:00":start;
        finish=string.IsNullOrEmpty(finish)?"18:00":finish;
        minutes=string.IsNullOrEmpty(minutes)?"30":minutes;
        if(!DateOnly.TryParseExact(day,"yyyy-MM-dd",out var date) || date==DateOnly.MaxValue ||
            !TimeOnly.TryParseExact(start,"HH:mm",out var from) || !TimeOnly.TryParseExact(finish,"HH:mm",out var to)
            || from>=to || !int.TryParse(minutes,out var length) || length is <5 or >480
            || staff!="" && !people.Any(p=>p.Value==staff))
            throw new InvalidData("Confira o dia, o intervalo, o profissional e a duração de 5 a 480 minutos.");
        var labels=people.ToDictionary(p=>p.Value,p=>p.Label);
        var rows=await directory.Scope("agenda").AsNoTracking().Where(r=>!r.Archived && r.Data.Contains(day)).ToListAsync(ct);
        var waiting=await directory.Scope("fila-balcao").AsNoTracking().Where(r=>!r.Archived &&
            (r.Data.Contains(day) || r.State=="Na fila" || r.State=="Em atendimento")).ToListAsync(ct);
        var result=new OpticalSchedule(day,staff,start,finish,length,people,[],[],[]);
        var now=DateTime.Now;
        if(staff!="")
        {
            for(var slot=date.ToDateTime(from); slot.AddMinutes(length)<=date.ToDateTime(to);slot=slot.AddMinutes(length))
                if(slot>=now && !rows.Any(r=>Overlap(r,slot,slot.AddMinutes(length),staff,"")))
                    result.Open.Add(slot.ToString("HH:mm"));
        }
        foreach(var r in rows.Concat(waiting).OrderBy(r=>Read(r).GetValueOrDefault(r.Kind=="agenda"?"inicio":"chegada"),StringComparer.Ordinal).ThenBy(r=>r.Id))
        {
            var data=Read(r);
            var person=data.GetValueOrDefault("responsavel")??"";
            if(staff!="" && person!=staff) continue;
            var label=person==""?"Sem profissional":labels.GetValueOrDefault(person)??"Profissional inativo";
            if(r.Kind=="agenda" && Parse(data.GetValueOrDefault("inicio"),out var when) && DateOnly.FromDateTime(when)==date
                && int.TryParse(data.GetValueOrDefault("duracao"),out var duration) && duration is >0 and <=1440)
                result.Bookings.Add(new(r.Id,r.Name,label,r.State,when.ToString("HH:mm")+" – "+when.AddMinutes(duration).ToString("HH:mm")));
            if(r.Kind=="fila-balcao")
            {
                var arrived=DateTime.TryParse(data.GetValueOrDefault("chegada"),CultureInfo.InvariantCulture,DateTimeStyles.None,out var saved)
                    ? saved:r.Changed.LocalDateTime;
                var same=DateOnly.FromDateTime(arrived)==date;
                if(same || date==DateOnly.FromDateTime(now) && arrived<now && r.State is "Na fila" or "Em atendimento")
                    result.Queue.Add(new(r.Id,r.Name,label,r.State,arrived.ToString(same?"HH:mm":"dd/MM HH:mm")));
            }
        }
        return result;
    }
}

internal sealed partial class ExpansionWorkflow
{
    private static void ProtectQueuePin(Dictionary<string,string> data,ExpansionRecord row,bool editing)
    {
        var previous=editing?Read(row):[];
        var pin=Value(data,"pin");
        data.Remove("pin");
        if(pin=="" && previous.TryGetValue("pinHash",out var stored)) {data["pinHash"]=stored;return;}
        if(pin=="") pin=Value(previous,"pin");
        if(pin=="") return;
        Need(pin.Length is >=4 and <=12 && pin.All(char.IsAsciiDigit),"Use entre 4 e 12 números no PIN da fila.");
        var salt=RandomNumberGenerator.GetBytes(16);
        data["pinHash"]=Convert.ToHexString(salt)+"."+Convert.ToHexString(
            Rfc2898DeriveBytes.Pbkdf2(pin,salt,310_000,HashAlgorithmName.SHA256,32));
    }

    private async Task SaveOpticalAppointmentAsync(ExpansionRecord row,Dictionary<string,string> values,CancellationToken ct)
    {
        var staff=Value(values,"responsavel");
        var customer=Value(values,"cliente");
        Need(OpticalSchedule.Parse(values["inicio"],out var start) && start.Second==0 && start.Date<DateTime.MaxValue.Date,
            "Informe uma data e hora válidas para o agendamento.");
        Need(int.TryParse(values["duracao"],out var duration),"Informe a duração em minutos inteiros.");
        Need(duration is >0 and <=1440 && start.AddMinutes(duration)<=start.Date.AddDays(1),"O agendamento deve terminar no mesmo dia.");
        Need(values["tipo"]!="Bloqueio" || staff!="","Escolha o profissional para bloquear o horário.");
        if(!OpticalSchedule.Released(values["status"]) && (staff!="" || customer!=""))
        {
            var date=start.ToString("yyyy-MM-dd");
            var others=await directory.Scope("agenda").AsNoTracking().Where(r=>!r.Archived && r.Id!=row.Id && r.Data.Contains(date)).ToListAsync(ct);
            Need(!others.Any(r=>OpticalSchedule.Overlap(r,start,start.AddMinutes(duration),staff,customer)),
                "Horário ocupado para este profissional ou cliente. Escolha outro horário.");
        }
        values["inicio"]=start.ToString("yyyy-MM-dd'T'HH:mm");
        row.State=values["status"];
    }

    private static void StampArrival(Dictionary<string,string> values,ExpansionRecord row,bool editing)
    {
        var previous=editing?Read(row):[];
        var stamp=editing?Value(previous,"chegada",row.Changed.LocalDateTime.ToString("O")):DateTime.Now.ToString("O");
        if(previous.TryGetValue("agenda",out var source))
        {
            Need(Value(previous,"cliente")==Value(values,"cliente") && Value(previous,"responsavel")==Value(values,"responsavel"),
                "Para trocar o cliente ou o profissional, registre a desistência e faça um novo agendamento.");
            values["agenda"]=source;
        }
        values["chegada"]=stamp;
        values["data"]=stamp[..10];
    }

    private void OpticalArrival(ExpansionRecord row,Dictionary<string,string> data)
    {
        directory.Resolve("fila-balcao");
        Need(data["tipo"]!="Bloqueio","Um bloqueio de horário não entra na fila.");
        Need(data["inicio"].StartsWith(Today()+"T",StringComparison.Ordinal),"Registre a chegada no dia agendado.");
        Need(Value(data,"responsavel")!="","Edite a agenda e indique um profissional antes de registrar a chegada.");
        Need(!data.ContainsKey("fila"),"A chegada já foi registrada.");
        var queue=new Dictionary<string,string>{{"nome",row.Name},{"agenda",row.Id.ToString()},{"obs",data["tipo"]}};
        foreach(var key in new[]{"cliente","responsavel"}) if(data.TryGetValue(key,out var value)) queue[key]=value;
        var record=Add("fila-balcao",row.Name,"Na fila",queue);
        StampArrival(queue,record,false);
        directory.Write(record,queue);
        data["fila"]=record.Id.ToString();
        row.State=data["status"]="Na fila";
    }

    private async Task OpticalQueueAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        ExpansionRecord? appointment=null;
        if(data.ContainsKey("agenda"))
        {
            appointment=await RefAsync("agenda",data,"agenda",ct);
            Need(appointment.State==row.State && Value(Read(appointment),"fila")==row.Id.ToString(),
                "O agendamento mudou. Confira a fila.");
        }
        var now=DateTime.Now.ToString("O");
        if(action=="chamar")
        {
            var staff=Value(data,"responsavel");
            Need(staff!="","Edite a entrada e escolha um profissional antes de chamar.");
            var person=await RefAsync("equipe",data,"responsavel",ct);
            var stored=Value(Read(person),"pinHash").Split('.');
            Need(person.State=="Ativo" && stored.Length==2,"Confira o profissional e configure o PIN na equipe.");
            var pin=fields["pin"];
            Need(pin.Length is >=4 and <=12 && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(stored[1]),
                Rfc2898DeriveBytes.Pbkdf2(pin,Convert.FromHexString(stored[0]),310_000,HashAlgorithmName.SHA256,32)),
                "Confira o PIN do profissional.");
            var running=await directory.Scope("fila-balcao").AsNoTracking().Where(r=>!r.Archived && r.State=="Em atendimento"
                && r.Data.Contains(staff)).ToListAsync(ct);
            Need(!running.Any(r=>Value(Read(r),"responsavel")==staff),"Este profissional já está em atendimento.");
            data["chamada"]=now;
            row.State="Em atendimento";
        }
        else
        {
            var cancel=action=="cancelar-fila";
            var result=cancel?"Desistência":fields["resultado"];
            Need(result=="Ganho" || Value(fields,"motivo")!="","Informe o motivo da perda ou da desistência.");
            data["encerrado"]=now;
            data["resultado"]=result;
            if(fields.TryGetValue("motivo",out var reason)) data["motivo"]=reason;
            row.State=cancel?"Cancelada":"Encerrado";
        }
        if(appointment==null) return;
        var linked=Read(appointment);
        appointment.State=linked["status"]=row.State=="Encerrado"?"Concluída":row.State;
        directory.Write(appointment,linked,true);
    }
}
