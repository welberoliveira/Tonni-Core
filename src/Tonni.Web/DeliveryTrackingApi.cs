using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

internal static class DeliveryTrackingApi
{
    private const string Header="X-Rastreio-Token";
    private static IDataProtector ProtectFor(IDataProtectionProvider keys,string kind)=>
        keys.CreateProtector("Tonni.Logistica.Entrega.v1",kind);

    internal static string Issue(IDataProtectionProvider keys,string kind,DeliveryGrant grant)=>
        ProtectFor(keys,kind).Protect(JsonSerializer.Serialize(grant));

    private static DeliveryGrant? Read(HttpContext http,IDataProtectionProvider keys,string kind)
    {
        var header=http.Request.Headers[Header];
        if(header.Count!=1 || header[0] is not {Length:>0 and <=1024} value)return null;
        try { return JsonSerializer.Deserialize<DeliveryGrant>(ProtectFor(keys,kind).Unprotect(value)); }
        catch(Exception ex) when(ex is CryptographicException or JsonException or FormatException){return null;}
    }

    private static async Task<IResult> UseAsync(HttpContext http,TonniDb db,IDataProtectionProvider keys,string kind,
        Func<DeliveryGrant,CancellationToken,Task<object?>> action)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var grant=Read(http,keys,kind);
        if(grant==null)return Results.NotFound();
        var ct=http.RequestAborted;
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct);
        try
        {
            var data=await action(grant,ct);
            if(data==null)return Results.NotFound();
            await tx.CommitAsync(ct);
            return Results.Json(data);
        }
        catch(Tonni.Application.InvalidData error){return Results.BadRequest(new{erro=error.Message});}
        catch(DbUpdateConcurrencyException){return Results.Conflict();}
    }

    public static void MapDeliveryTracking(this WebApplication app)
    {
        var group=app.MapGroup("/api/v1").AllowAnonymous().RequireRateLimiting("publico-expansao")
            .WithMetadata(new RequestSizeLimitAttribute(8192));
        group.MapPost("/rastreamento/gps",(HttpContext http,TonniDb db,IDataProtectionProvider keys,GpsReport report)=>
            UseAsync(http,db,keys,DeliveryTracking.Gps,async (grant,ct)=>
                await DeliveryTracking.ReceiveAsync(db,grant,report,ct)?new{recebido=true,teste=report.Teste}:null));
        group.MapPost("/motorista/entregas",(HttpContext http,TonniDb db,IDataProtectionProvider keys)=>
            UseAsync(http,db,keys,DeliveryTracking.Driver,async (grant,ct)=>await DeliveryTracking.ScheduleAsync(db,grant,ct)));
        group.MapPost("/entrega/avisos",(HttpContext http,TonniDb db,IDataProtectionProvider keys)=>
            UseAsync(http,db,keys,DeliveryTracking.Route,async (grant,ct)=>await DeliveryTracking.CustomerAsync(db,grant,null,ct)));
        group.MapPost("/entrega/avaliar",(HttpContext http,TonniDb db,IDataProtectionProvider keys,DeliveryReview review)=>
            UseAsync(http,db,keys,DeliveryTracking.Route,async (grant,ct)=>await DeliveryTracking.CustomerAsync(db,grant,review,ct)));
    }
}
