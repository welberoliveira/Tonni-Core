using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalLocationFormModel(RentalLocations locations) : RecordForm
{
    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? AddressText { get; set; }
    [BindProperty] public bool Pickup { get; set; } = true;
    [BindProperty] public bool Returns { get; set; } = true;
    [BindProperty] public int Version { get; set; }
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid? Id { get; private set; }
    public string Title => Id.HasValue ? "Editar local" : "Novo local";
    public string Back => DirectoryAddress(Request, RentalLocations.Path, Id, Search, PageNumber, Archived);

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        locations.Require();
        Id = id;
        if (id is not Guid key) return;
        var row = await locations.ReadAsync(key, ct);
        Name = row.Name;
        AddressText = row.Address;
        Pickup = row.Pickup;
        Returns = row.Returns;
        Version = row.Version;
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        locations.Require();
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do local.");
            var saved = await locations.SaveAsync(id, new(Name, AddressText, Pickup, Returns, Version, Operation), ct);
            TempData["RegistroSalvo"] = "Local operacional salvo.";
            return LocalRedirect(DirectoryAddress(Request, RentalLocations.Path, saved, Search, PageNumber, Archived));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
