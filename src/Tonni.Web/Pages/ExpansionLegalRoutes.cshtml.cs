using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed partial class ExpansionModel
{
    public LegalItinerary? Itinerary {get;private set;}
    public bool MayConfigureRoutes {get;private set;}

    public async Task<IActionResult> OnPostPercursoAsync(string resource,CancellationToken ct)
    {
        if(resource!=LegalRoutes.Plan || services.GetService<Product>()?.Slug!="advocacia")
            return NotFound();
        var input=await Request.ReadFormAsync(ct);
        if(input["autorizo"]!="sim" || string.IsNullOrEmpty(input["prova"]))throw new Tonni.Application.InvalidData("Autorize o cálculo externo para esta seleção.");
        var directory=services.GetRequiredService<ExpansionDirectory>();
        Resource=directory.Resolve(resource);
        LawOffice=true;
        return await ShowItineraryAsync(directory,resource,input["q"],true,ct);
    }

    private async Task<IActionResult> ShowItineraryAsync(ExpansionDirectory directory,string resource,string? search,bool remote,CancellationToken ct)
    {
        var form=remote?await Request.ReadFormAsync(ct):null;
        string? ValueOf(string field)=>form==null?Request.Query[field].ToString():form[field].ToString();
        // O GET converte uma busca vazia em null e o formulário envia uma string vazia.
        // As duas representações devem produzir a mesma prova para a mesma seleção.
        search=string.IsNullOrWhiteSpace(search)?null:search;
        var provider=services.GetRequiredService<ExtinguisherGoogleRouting>();
        Response.Headers.CacheControl="private, no-store";
        MayConfigureRoutes=directory.Resolve(LegalRoutes.Bases).Create;
        Itinerary=await LegalRoutes.ReadAsync(directory,resource,ValueOf("data"),search,ValueOf("origem"),
            ValueOf("veiculos"),provider,remote?ValueOf("prova"):null,ct);
        return Page();
    }
}
