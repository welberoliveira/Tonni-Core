using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed partial class ExpansionModel
{
    public DeliveryMap? DeliveryBoard {get;private set;}
    public string? DeliveryCredential {get;private set;}
    public string? WeeklyShare {get;private set;}
    public bool CanConfigureTracking=>Logistics && services.GetRequiredService<Access>().Unit.Administrator;

    private async Task ConfigureDeliveryAsync(ExpansionDirectory directory,string resource,Guid id,CancellationToken ct)
    {
        Response.Headers.CacheControl="private, no-store";
        Response.Headers["Referrer-Policy"]="no-referrer";
        if(!CanConfigureTracking || Detail!.Record.Archived)return;
        if(resource is DeliveryTracking.Driver or DeliveryTracking.Gps or DeliveryTracking.Route)
        {
            if(await DeliveryTracking.GrantAsync(directory,resource,id,ct) is {} grant)
                DeliveryCredential=DeliveryTrackingApi.Issue(services.GetRequiredService<IDataProtectionProvider>(),resource,grant);
        }
        if(resource==DeliveryTracking.Notices && Detail.Fields.GetValueOrDefault("tipo")=="resumo")
        {
            var profiles=await directory.ListAsync(DeliveryTracking.Settings,null,1,ct);
            var active=profiles.Items.FirstOrDefault(row=>row.State=="Ativo" && !row.Archived);
            if(active!=null)
            {
                var fields=(await directory.ReadAsync(DeliveryTracking.Settings,active.Id,ct)).Fields;
                if(fields.GetValueOrDefault("resumo")=="true" && fields.TryGetValue("whatsapp",out var number))
                    WeeklyShare="https://wa.me/"+number+"?text="+Uri.EscapeDataString(Detail.Fields["mensagem"]);
            }
        }
    }

    public async Task<IActionResult> OnGetPosicoesAsync(string resource,CancellationToken ct)
    {
        if(resource!=DeliveryTracking.Map || services.GetService<Product>()?.Slug!="logistica")return NotFound();
        Response.Headers.CacheControl="private, no-store";
        return new JsonResult(await DeliveryTracking.LiveAsync(services.GetRequiredService<ExpansionDirectory>(),ct));
    }
}
