using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterStockCostFormModel(WaterStockCosts costs) : RecordForm
{
    [BindProperty] public WaterCostInput Input { get; set; } = new(0, null, null);
    public WaterCostRow Entry { get; private set; } = null!;

    public async Task OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        Input = new(Entry.Version, Entry.RecordedCost?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR")), Entry.Note);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, string? q, bool? pendentes, int? p, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do custo.");
            await costs.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Custo salvo. O resultado das vendas será recalculado na consulta.";
            return RedirectToPage("/WaterStockCosts", new { q, pendentes = pendentes ?? false, p });
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Entry = await costs.EntryAsync(id, ct);
        if (!costs.MayManage) throw new AccessDenied();
        if (!Entry.CanRecord) throw new InvalidData("O custo desta entrada vem da compra recebida.");
    }
}
