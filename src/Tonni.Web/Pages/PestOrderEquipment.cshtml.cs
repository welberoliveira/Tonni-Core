using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestOrderEquipmentModel(PestEquipmentService equipment) : PestEquipmentPageModel(equipment)
{
    public PestEquipmentOrder Detail { get; private set; } = null!;
    public string OrderPath => $"/ordem/{Detail.Id:D}";

    public async Task OnGetAsync([FromRoute] Guid ordem, CancellationToken ct) => Detail = await Equipment.OrderAsync(ordem, Search, ct);

    public Task<IActionResult> OnPostRetirarAsync([FromRoute] Guid ordem, Guid operation, Guid equipment, CancellationToken ct) => ChangeAsync(ordem, async () =>
    {
        await Equipment.IssueAsync(ordem, new(operation, equipment), ct);
    }, "Retirada registrada.", ct);

    public Task<IActionResult> OnPostDevolverAsync([FromRoute] Guid ordem, Guid use, Guid operation, bool block, string? notes, CancellationToken ct) =>
        ChangeAsync(ordem, () => Equipment.ReturnAsync(ordem, use, new(operation, block, notes), ct), "Devolução registrada.", ct);

    private async Task<IActionResult> ChangeAsync(Guid order, Func<Task> action, string message, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da movimentação.");
            await action();
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(Link($"/ordem/{order:D}"));
        }
        catch (ConcurrentEdit error) { Detail = await Equipment.OrderAsync(order, Search, ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { Detail = await Equipment.OrderAsync(order, Search, ct); return FormError(error.Message); }
    }
}
