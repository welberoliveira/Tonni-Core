using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalAvailabilityModel(RentalAvailability availability, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "filial")] public Guid? Branch { get; set; }
    [BindProperty(SupportsGet = true, Name = "equipamento")] public string? Equipment { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? Until { get; set; }
    [BindProperty(SupportsGet = true, Name = "quantidade")] public int Quantity { get; set; } = 1;
    public IReadOnlyList<AllowedUnit> Branches { get; private set; } = [];
    public RentalAvailabilityView? Data { get; private set; }
    public bool CurrentBranch => Branch == access.BranchId;
    public bool CanQuote => CurrentBranch && access.Unit.Can(Tonni.Modules.Permission.Finance);
    public string Base => $"{Request.PathBase}/disponibilidade";
    public string Link(int page = 1, DateOnly? from = null, DateOnly? until = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    {
        ["filial"] = Branch?.ToString("D"), ["equipamento"] = Equipment, ["inicio"] = (from ?? From)?.ToString("yyyy-MM-dd"),
        ["fim"] = (until ?? Until)?.ToString("yyyy-MM-dd"), ["quantidade"] = Quantity.ToString(), ["p"] = page > 1 ? page.ToString() : null
    });

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Branches = availability.Branches();
        Branch ??= access.BranchId;
        From ??= RentalAvailability.Today;
        if (From.Value.Year is >= 2000 and <= 2100) Until ??= From.Value.AddDays(7);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira o período e a quantidade da consulta.");
            Data = await availability.ReadAsync(new(Branch, Equipment, From, Until, Quantity, PageNumber ?? 1), ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }
}
