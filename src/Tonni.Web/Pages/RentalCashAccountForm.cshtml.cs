using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalCashAccountFormModel(RentalCashAccounts accounts) : RecordForm
{
    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? Kind { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid? Id { get; private set; }
    public string Back => Request.PathBase + RentalCashAccounts.Path + (Id is Guid id ? $"/{id:D}" : "");
    public string FormPath => Back + (Id.HasValue ? "/editar" : "/nova");
    public string Title => Id.HasValue ? "Editar conta de caixa" : "Nova conta de caixa";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        accounts.Require(true);
        Id = id;
        if (id == Guid.Empty) return LocalRedirect(Back);
        if (id.HasValue)
        {
            var row = await accounts.ReadAsync(id.Value, ct);
            Name = row.Name;
            Kind = row.Kind;
            Version = row.Version;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        accounts.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da conta.");
            var saved = await accounts.SaveAsync(id, new(Name, Kind, Version, Operation), ct);
            TempData["RegistroSalvo"] = "Conta de caixa salva.";
            return LocalRedirect($"{Request.PathBase}{RentalCashAccounts.Path}/{saved:D}");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
