using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityStockMoveModel(SecurityInventory inventory, WorkService work, Access access) : SecurityRecordForm
{
    [BindProperty] public SecurityMovementInput Input { get; set; } = new("", 0, null, "", Guid.NewGuid(), 0);
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? OrderFilter { get; set; }
    public SecurityPartRow Detail { get; private set; } = null!;
    public IReadOnlyList<SecurityOption> Orders { get; private set; } = [];
    public bool IsAdministrator => access.Unit.Administrator;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await LoadAsync(id, OrderFilter, ct);
        if (!Detail.Part.Active) return RedirectToPage("/SecurityParts", new { id });
        var kind = IsAdministrator && OrderFilter is null ? SecurityInventory.Arrival : SecurityInventory.Issue;
        if (OrderFilter is Guid order)
        {
            var selected = (await work.GetAsync(order, false, ct)).Order;
            if (selected.Archived || selected.Closed.HasValue) kind = SecurityInventory.Return;
        }
        Input = Input with { Kind = kind, Version = Detail.Part.Version, OrderId = OrderFilter };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await LoadAsync(id, Input.OrderId, ct);
        if (!ModelState.IsValid) return FormError("Confira o tipo de movimento, a quantidade e a ordem de referência.");
        if (OrderFilter.HasValue && OrderFilter != Input.OrderId) return FormError("A movimentação pertence à ordem indicada.");
        try
        {
            var result = await inventory.MoveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = result.Repeated ? "A movimentação já está registrada." : "Movimentação registrada.";
            return OrderFilter.HasValue ? RedirectToPage("/Orders", new { id = OrderFilter }) : RedirectToPage("/SecurityParts", new { id });
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }

    private async Task LoadAsync(Guid id, Guid? selected, CancellationToken ct)
    {
        Detail = await inventory.GetAsync(id, ct);
        Orders = await inventory.OrderOptionsAsync(selected, ct);
    }
}
