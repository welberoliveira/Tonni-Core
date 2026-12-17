using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarCatalogFormModel(SolarEngineering service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public string Category { get; set; } = SolarEngineering.Module;
        public string? Name { get; set; }
        public string? Manufacturer { get; set; }
        public string? Model { get; set; }
        public string? Supplier { get; set; }
        public string? Power { get; set; }
        public string? Area { get; set; }
        public string? Price { get; set; }
        public int Version { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public bool Finance => service.Finance;
    public string Back => $"{Request.PathBase}/catalogo" + (Id.HasValue ? $"/{Id:D}" : "");
    public string FormAddress => Id.HasValue ? $"{Back}/editar" : $"{Back}/novo";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require(manage: true);
        Id = id;
        if (id is Guid key)
        {
            var row = await service.ReadItemAsync(key, ct);
            if (!row.Active) return LocalRedirect(Back);
            Input = new() { Operation = row.Id, Category = row.Category, Name = row.Name, Manufacturer = row.Manufacturer, Model = row.Model,
                Supplier = row.Supplier, Power = SolarNumber.Format(row.PowerWatts), Area = SolarNumber.Format(row.Area),
                Price = SolarNumber.Format(row.Price), Version = row.Version };
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require(manage: true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do item.");
            var saved = await service.SaveItemAsync(id, new(Input.Operation, Input.Category, Input.Name, Input.Manufacturer, Input.Model,
                Input.Supplier, SolarNumber.Parse(Input.Power, "potência"), SolarNumber.Parse(Input.Area, "área"),
                SolarNumber.Parse(Input.Price, "preço de referência"), Input.Version), ct);
            return Saved("/SolarProjectCatalog", saved, "Item do projeto salvo.");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
