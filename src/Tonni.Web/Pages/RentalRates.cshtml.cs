using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalRatesModel(RentalPricing pricing) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "equipamento")] public Guid? Asset { get; set; }
    public RentalRatePage Rates { get; private set; } = new([], 1, false);
    public RentalRateView? Detail { get; private set; }
    public bool Manage => pricing.Manage;
    public string Base => $"{Request.PathBase}/tabela-precos";
    public string Back { get; private set; } = "";
    public string List(int page = 1) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["equipamento"] = Asset?.ToString("D"), ["q"] = Search, ["arquivados"] = Archived ? "true" : null, ["p"] = page > 1 ? page.ToString() : null });
    public string Open(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", Detail is null ? List(Rates.Page) : Back);
    public string New() => QueryHelpers.AddQueryString($"{Base}/novo", new Dictionary<string, string?> { ["equipamento"] = Asset?.ToString("D"), ["voltar"] = List(Rates.Page) });
    public string Edit(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}/editar", "voltar", Open(id));

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da tabela de preços.");
            if (id.HasValue) await LoadAsync(id.Value, voltar, ct);
            else Rates = await pricing.ListAsync(Asset, Search, Archived, PageNumber ?? 1, ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid id, string? voltar, CancellationToken ct)
    {
        Detail = await pricing.ReadAsync(id, ct);
        Back = LocalReturn(voltar, "/tabela-precos", "/cadastros") ?? Base;
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, string? voltar, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação e a versão da tabela.");
            await pricing.SetActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Tabela restaurada." : "Tabela arquivada.";
            await LoadAsync(id, voltar, ct);
            return LocalRedirect(Open(id));
        }
        catch (InvalidData error) { await LoadAsync(id, voltar, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, voltar, ct); return FormError(error.Message, 409); }
    }
}
