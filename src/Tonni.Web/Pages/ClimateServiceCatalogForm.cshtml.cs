using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateServiceCatalogFormModel(ClimateServiceCatalog catalog, ClimateOrderCatalogRegistration registration) : ClimateServiceCatalogPage
{
    [BindProperty(SupportsGet = true, Name = "rascunhoItem")] public Guid? OrderDraft { get; set; }
    [BindProperty] public int DraftVersion { get; set; }
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? Unit { get; set; }
    [BindProperty] public string? DefaultPrice { get; set; }
    [BindProperty] public bool Active { get; set; } = true;
    public Guid? Id { get; private set; }
    public string FormPath => Link(Id is Guid id ? $"/{id:D}/editar" : "/novo");
    public string Back => OrderDraft is Guid draft ? ClimateOrderLinks.Draft(Request, draft) : Link(Id is Guid id ? $"/{id:D}" : "");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        catalog.Require(true);
        Id = id;
        if (Request.Query.ContainsKey("rascunhoItem") && !OrderDraft.HasValue) throw new MissingRecord();
        if (OrderDraft is Guid draft)
        {
            if (id.HasValue) throw new MissingRecord();
            DraftVersion = (await registration.OpenAsync(draft, product: false, ct)).Opening.DraftVersion;
        }
        if (id is Guid key)
        {
            var row = await catalog.ReadAsync(key, ct);
            Name = row.Name;
            Unit = row.Unit;
            DefaultPrice = row.DefaultPrice?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
            Version = row.Version;
            Active = row.Active;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        catalog.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do serviço.");
            var price = string.IsNullOrWhiteSpace(DefaultPrice) ? (decimal?)null : CommercialNumber.Parse(DefaultPrice, "Valor padrão");
            var input = new ClimateServiceCatalogInput(Operation, Version, Name, Unit, price, Active);
            if (OrderDraft is Guid draft)
            {
                if (id.HasValue) throw new MissingRecord();
                await registration.RegisterServiceAsync(draft, new(DraftVersion, input), ct);
                TempData["RegistroSalvo"] = "Serviço cadastrado e incluído no rascunho.";
                return LocalRedirect(Back);
            }
            var key = await catalog.SaveAsync(id, input, ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Serviço atualizado." : "Serviço cadastrado.";
            return LocalRedirect(Link($"/{key:D}"));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
