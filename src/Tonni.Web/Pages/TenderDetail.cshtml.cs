using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("publico-expansao")]
public sealed class TenderDetailModel(IServiceProvider services) : PageModel
{
    public TenderDetail? Tender { get; private set; }
    public string? Notice { get; private set; }

    public string Back
    {
        get
        {
            var query = new QueryBuilder { { "buscar", "true" } };
            foreach (var key in new[] { "inicio", "fim", "uf", "esfera", "q", "modalidade", "p", "tipo", "cnpj",
                "objeto", "processo", "orgao", "municipio", "situacao", "prazo", "ordem" })
                if (Request.Query.TryGetValue(key,out var value) && value.Count == 1 && value[0] is { } item && item.Length <= (key=="objeto" ? 250 : 120))
                    query.Add(key,item);
            return Request.PathBase + "/consulta" + query.ToQueryString();
        }
    }

    public async Task<IActionResult> OnGetAsync(string taxId, int year, int sequence, CancellationToken ct)
    {
        if (services.GetService<Product>()?.Slug != "editais" || services.GetService<ExpansionTenders>() is not { } tenders)
            return NotFound();
        try { Tender = await tenders.DetailAsync(taxId,year,sequence,ct); }
        catch (MissingRecord) { return NotFound(); }
        catch (ExternalUnavailable error) { Notice = error.Message; Response.StatusCode = 503; }
        return Page();
    }
}
