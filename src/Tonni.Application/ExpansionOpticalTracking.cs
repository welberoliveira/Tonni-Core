using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;
using static Tonni.Application.ExpansionDirectory;

namespace Tonni.Application;

public sealed record OpticalShare(string Ticket, string? Email, string? Mobile);
public sealed record OpticalProgress(string Code, string Glasses, string Stage, string? FirstName,
    string? Expected, decimal? Balance, string? Message, string Until);

public static class OpticalTracking
{
    public const string Key="acompanhamento";
    public static readonly IReadOnlyList<string> Steps=Array.AsReadOnly(new[]
        {"Pedido feito","Lentes no laboratório","Montagem na loja","Pronto para retirar","Retirado"});

    public static string Step(string state) => state switch
    {
        "Rascunho" or "Reservada" => Steps[0],
        "Em laboratório" or "Refação" => Steps[1],
        "Em conferência" => Steps[2],
        "Pronta" => Steps[3],
        "Entregue" => Steps[4],
        _ => throw new InvalidData("Esta ordem não está disponível para acompanhamento.")
    };

    public static bool Expired(IReadOnlyDictionary<string,string> data) =>
        !DateOnly.TryParseExact(data.GetValueOrDefault("validade"),"yyyy-MM-dd",out var end)
        || end < DateOnly.FromDateTime(DateTime.Today);

    internal static void Rotate(Dictionary<string,string> values)
    {
        values["chavePortal"]=Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        values["codigo"]=Convert.ToHexString(RandomNumberGenerator.GetBytes(5));
    }

    internal static void Disable(ExpansionRecord row,Dictionary<string,string> values)
    {
        row.State=values["status"]="Desativado";
        values.Remove("chavePortal");
    }

    private static bool IsAvailable(ExpansionRecord row,Dictionary<string,string> values) =>
        !row.Archived && row.State=="Ativo" && !Expired(values) && values.GetValueOrDefault("chavePortal")?.Length==48;

    internal static bool SameOrder(ExpansionRecord row, Guid id) => Read(row).GetValueOrDefault("os")==id.ToString();

    public static async Task<Guid?> FindAsync(ExpansionDirectory directory,Guid order,CancellationToken ct)
    {
        directory.Resolve(Key);
        var reference=order.ToString();
        var matches=await directory.Scope(Key).AsNoTracking().Where(r=>!r.Archived && r.Data.Contains(reference)).ToListAsync(ct);
        return matches.SingleOrDefault(r=>SameOrder(r,order))?.Id;
    }

    public static async Task<OpticalShare?> ShareAsync(ExpansionDirectory directory, Guid id, CancellationToken ct)
    {
        directory.Resolve(Key);
        var record=await directory.GetAsync(Key,id,ct);
        var fields=Read(record);
        if(!IsAvailable(record,fields)) return null;
        var client=await directory.GetAsync("clientes",Guid.Parse(fields["cliente"]),ct);
        if(client.State!="Ativo") return null;
        if(fields.TryGetValue("os",out var orderId))
        {
            var order=await directory.GetAsync("ordens-servico",Guid.Parse(orderId),ct);
            if(order.State=="Cancelada" || Read(order).GetValueOrDefault("cliente")!=fields["cliente"]) return null;
        }
        var customer=Read(client);
        return new(id.ToString("N")+"."+fields["chavePortal"],customer.GetValueOrDefault("email"),
            customer.GetValueOrDefault("whatsapp")??customer.GetValueOrDefault("telefone"));
    }

    // A consulta anônima começa sem contexto de usuário. Validar a chave antes de
    // bloquear a filial e validar novamente depois de obter o bloqueio da escrita.
    public static async Task<OpticalProgress?> VisitAsync(TonniDb db,string? ticket,CancellationToken ct)
    {
        if(db.ProductSlug!="oticas" || ticket is not { Length:81 } || ticket[32]!='.'
            || !Guid.TryParseExact(ticket[..32],"N",out var id) || !ticket[33..].All(char.IsAsciiHexDigit)) return null;
        bool Valid(ExpansionRecord row)
        {
            var values=Read(row);
            return IsAvailable(row,values) && CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(ticket[33..]),Encoding.ASCII.GetBytes(values["chavePortal"]));
        }
        var candidates=db.ExpansionRecords.IgnoreQueryFilters().Where(r=>r.Id==id && r.Kind==Key && !r.Archived);
        var original=await candidates.AsNoTracking().SingleOrDefaultAsync(ct);
        if(original==null || !Valid(original)) return null;
        if(db.Database.CurrentTransaction is null) throw new InvalidOperationException("A consulta exige uma transação.");
        if(!await DbScope.LockCompanyAsync(db,original.CompanyId,ct,true) ||
            !await DbScope.LockActiveBranchAsync(db,original.CompanyId,original.BranchId,ct)) return null;
        var row=await candidates.SingleOrDefaultAsync(r=>r.CompanyId==original.CompanyId && r.BranchId==original.BranchId,ct);
        if(row==null || !Valid(row)) return null;
        var fields=Read(row);
        var scoped=db.ExpansionRecords.IgnoreQueryFilters().AsNoTracking().Where(r=>!r.Archived &&
            r.CompanyId==row.CompanyId && r.BranchId==row.BranchId);
        var clientId=Guid.Parse(fields["cliente"]);
        var client=await scoped.SingleOrDefaultAsync(r=>r.Kind=="clientes" && r.Id==clientId && r.State=="Ativo",ct);
        if(client==null) return null;
        if(fields.TryGetValue("os",out var service))
        {
            var orderId=Guid.Parse(service);
            var order=await scoped.SingleOrDefaultAsync(r=>r.Kind=="ordens-servico" && r.Id==orderId,ct);
            if(order==null || order.State=="Cancelada" || Read(order).GetValueOrDefault("cliente")!=fields["cliente"]) return null;
            if(fields["modo"]=="Pela ordem de serviço") fields["etapa"]=Step(order.State);
        }
        var stage=fields["etapa"];
        var first=fields.GetValueOrDefault("mostrarNome")=="true" ? client.Name.Split(' ',StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() : null;
        decimal? balance=stage!=Steps[4] && fields.GetValueOrDefault("mostrarSaldo")=="true"
            && decimal.TryParse(fields.GetValueOrDefault("saldo"),CultureInfo.InvariantCulture,out var amount) ? amount : null;
        var result=new OpticalProgress(fields["codigo"],row.Name,stage,first,stage==Steps[4]?null:fields.GetValueOrDefault("previsao"),
            balance,fields.GetValueOrDefault("recado"),fields["validade"]);
        // A leitura não deve invalidar a edição em andamento nem alterar a data publicada.
        fields["acessos"]=(long.Parse(fields["acessos"],CultureInfo.InvariantCulture)+1).ToString(CultureInfo.InvariantCulture);
        row.Data=System.Text.Json.JsonSerializer.Serialize(fields);
        await db.SaveChangesAsync(ct);
        return result;
    }
}

internal sealed partial class ExpansionWorkflow
{
    private async Task<ExpansionRecord?> TrackingForOrderAsync(Guid order,CancellationToken ct)
    {
        var reference=order.ToString();
        var rows=await directory.Scope(OpticalTracking.Key).Where(r=>!r.Archived && r.Data.Contains(reference)).ToListAsync(ct);
        return rows.SingleOrDefault(r=>OpticalTracking.SameOrder(r,order));
    }

    private static void CheckTrackingDate(string date)
    {
        var today=DateOnly.FromDateTime(DateTime.Today);
        Need(DateOnly.TryParseExact(date,"yyyy-MM-dd",out var end) && end>=today && end<=today.AddDays(365),
            "O link deve vencer entre hoje e os próximos 365 dias.");
    }

    private async Task SaveTrackingAsync(ExpansionRecord row,Dictionary<string,string> data,bool editing,CancellationToken ct)
    {
        var previous=editing?Read(row):new Dictionary<string,string>();
        var active=data["status"]=="Ativo";
        var auto=data["modo"]=="Pela ordem de serviço";
        var customer=await RefAsync("clientes",data,"cliente",ct);
        Need(!active || customer.State=="Ativo","O cliente deve estar ativo para publicar o acompanhamento.");
        Need(Value(data,"recado").Length<=300,"O recado público aceita até 300 caracteres.");
        Need(Value(data,"mostrarSaldo")!="true" || data.ContainsKey("saldo"),"Informe o saldo que será publicado.");
        Need(!auto || data.ContainsKey("os"),"Selecione uma ordem para atualizar a etapa automaticamente.");
        if(active) CheckTrackingDate(data["validade"]);
        if(data.ContainsKey("os"))
        {
            var order=await RefAsync("ordens-servico",data,"os",ct);
            Need(Read(order).GetValueOrDefault("cliente")==data["cliente"],"A ordem pertence a outro cliente.");
            Need(!active || order.State!="Cancelada","Não é possível publicar uma ordem cancelada.");
            var used=await TrackingForOrderAsync(order.Id,ct);
            Need(used==null || used.Id==row.Id,"Esta ordem já possui acompanhamento. Edite o link existente.");
            if(auto && order.State!="Cancelada") data["etapa"]=OpticalTracking.Step(order.State);
        }
        bool changed=!editing || Value(previous,"os")!=Value(data,"os") || Value(previous,"cliente")!=data["cliente"];
        data["acessos"]=changed?"0":previous["acessos"];
        if(changed || OpticalTracking.Expired(previous) || !previous.ContainsKey("chavePortal"))
            OpticalTracking.Rotate(data);
        else
        {
            data["codigo"]=previous["codigo"];
            data["chavePortal"]=previous["chavePortal"];
        }
        row.State=data["status"];
        if(!active) OpticalTracking.Disable(row,data);
    }

    private async Task RenewTrackingAsync(ExpansionRecord row,Dictionary<string,string> data,Dictionary<string,string> fields,CancellationToken ct)
    {
        data["validade"]=fields["validade"];
        await SaveTrackingAsync(row,data,true,ct);
        OpticalTracking.Rotate(data);
    }

    private async Task SyncTrackingAsync(ExpansionRecord order,CancellationToken ct)
    {
        var record=await TrackingForOrderAsync(order.Id,ct);
        if(record==null) return;
        var values=Read(record);
        if(order.State=="Cancelada") OpticalTracking.Disable(record,values);
        else
        {
            if(values["modo"]!="Pela ordem de serviço") return;
            var next=OpticalTracking.Step(order.State);
            if(values["etapa"]==next) return;
            values["etapa"]=next;
        }
        directory.Write(record,values,true);
    }
}
