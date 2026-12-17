using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("publico-expansao")]
public sealed class PublicOpportunitiesModel(IServiceProvider services) : PageModel
{
    public string Grupo => Request.Query.TryGetValue("grupo",out var value) ? value.ToString() : "me";
    [BindProperty(SupportsGet=true)] public int P { get; set; } = 1;
    [BindProperty(SupportsGet=true)] public string? Uf { get; set; }
    [BindProperty(SupportsGet=true)] public string? Municipio { get; set; }
    [BindProperty(SupportsGet=true)] public string? Processo { get; set; }
    [BindProperty(SupportsGet=true)] public string? Objeto { get; set; }
    [BindProperty(SupportsGet=true)] public string? Orgao { get; set; }
    [BindProperty(SupportsGet=true)] public string? Ordem { get; set; }
    public OpportunityPage? Result { get; private set; }
    public string? Error { get; private set; }
    public PortalCity[] Cities { get; private set; } = [];
    public string? City => Cities.FirstOrDefault(c=>c.Value==Municipio)?.Label;
    private PublicProcurement? Portal => services.GetService<Product>()?.Slug=="editais" ? services.GetService<PublicProcurement>() : null;

    public async Task<IActionResult> OnGetMunicipiosAsync(CancellationToken ct)
    {
        if (Portal is not { } portal) return NotFound();
        try { return new JsonResult(await portal.CitiesAsync(Uf??"",ct)); }
        catch (InvalidData) { return BadRequest(); }
        catch (ExternalUnavailable) { return StatusCode(503); }
    }

    public async Task<IActionResult> OnGetAsync(bool buscar, bool csv, CancellationToken ct)
    {
        if (Portal is not { } portal) return NotFound();
        try
        {
            if (!ModelState.IsValid || !PublicProcurement.Filters.ContainsKey(Grupo) || P is <1 or >10000)
                throw new InvalidData("Confira a classificação e a página solicitada.");
            if (!string.IsNullOrEmpty(Uf)) Cities = await portal.CitiesAsync(Uf,ct);
            if (!buscar && !csv) return Page();
            Result = await portal.SearchOpportunitiesAsync(new(Grupo,P,Objeto,Processo,Orgao,Uf,Municipio,Ordem),ct);
            if(csv)
            {
                var file=new StringBuilder("Filtro do portal;Processo;Situação;Objeto;Abertura;Modalidade;Comprador;UF;Município filtrado;Exclusivo ME;Benefício local;Link\r\n");
                foreach(var row in Result.Items)
                {
                    var fields = new[] { PublicProcurement.Filters[Grupo], row.Number,row.Status,row.Summary,row.Opening,
                        row.Modality,row.Buyer,row.State,City??"",row.Exclusive?"Sim":"Sem indicação",
                        row.LocalBenefit?"Sim":"Sem indicação",row.Link };
                    file.AppendLine(string.Join(';',fields.Select(PublicTendersModel.Csv)));
                }
                return File(Encoding.UTF8.GetBytes(file.ToString()),"text/csv; charset=utf-8",$"oportunidades-{Grupo}-{P}.csv");
            }
        }
        catch (InvalidData e) { Response.StatusCode=400; Error=e.Message; }
        catch (ExternalUnavailable e) { Response.StatusCode=503; Error=e.Message; }
        return Page();
    }

    public string Link(int page, bool csv=false)
    {
        var query=new QueryBuilder { {"grupo",Grupo},{"p",page.ToString(CultureInfo.InvariantCulture)},{csv?"csv":"buscar","true"} };
        foreach (var (key,value) in new[]{("uf",Uf),("municipio",Municipio),("processo",Processo),
                     ("objeto",Objeto),("orgao",Orgao),("ordem",Ordem)})
            if(!string.IsNullOrWhiteSpace(value)) query.Add(key,value);
        return Request.PathBase + "/consulta/oportunidades" + query.ToQueryString();
    }
}
