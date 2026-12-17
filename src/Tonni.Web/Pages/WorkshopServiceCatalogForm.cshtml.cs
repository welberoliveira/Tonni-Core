using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopServiceCatalogFormModel(WorkshopServiceCatalog catalog) : RecordForm
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? Kind { get; set; }
    [BindProperty] public string? TaxCode { get; set; }
    [BindProperty] public string? IssRate { get; set; }
    [BindProperty] public string? DefaultPrice { get; set; }
    [BindProperty] public bool Active { get; set; } = true;
    public Guid? Id { get; private set; }
    public string Back => Link(Id is Guid id ? $"/{id:D}" : "");
    public string FormPath => Link(Id is Guid id ? $"/{id:D}/editar" : "/novo");

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        catalog.Require(true);
        Id = id;
        if (id is not Guid key) return;
        var row = await catalog.ReadAsync(key, ct);
        Name = row.Name;
        Kind = row.Kind;
        TaxCode = row.TaxCode;
        IssRate = row.IssRate?.ToString("0.##", Pt);
        DefaultPrice = row.DefaultPrice?.ToString("0.00", Pt);
        Version = row.Version;
        Active = row.Active;
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        catalog.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do serviço.");
            var price = string.IsNullOrWhiteSpace(DefaultPrice) ? (decimal?)null : CommercialNumber.Parse(DefaultPrice, "Valor padrão");
            var rate = string.IsNullOrWhiteSpace(IssRate) ? (decimal?)null : CommercialNumber.Parse(IssRate, "Alíquota de ISS");
            var key = await catalog.SaveAsync(id, new(Operation, Version, Name, Kind, TaxCode, rate, price, Active), ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Serviço atualizado." : "Serviço cadastrado.";
            return LocalRedirect(Link($"/{key:D}"));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private string Link(string path) => QueryHelpers.AddQueryString(Request.PathBase + WorkshopServiceCatalog.Path + path, new Dictionary<string, string?>
    {
        ["q"] = Search, ["situacao"] = Request.Query["situacao"].FirstOrDefault(),
        ["pagina"] = Request.Query["pagina"].FirstOrDefault()
    });
}
