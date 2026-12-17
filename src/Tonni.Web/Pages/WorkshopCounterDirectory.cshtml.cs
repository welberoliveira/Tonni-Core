using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class WorkshopCounterPageModel : WorkshopCommercialPageModel
{
    protected override string CommercialPath => "/balcao";
}

public sealed class WorkshopCounterDirectoryModel(WorkshopCounter counter, Access access) : WorkshopCounterPageModel
{
    public bool MayManage => counter.MayManage;
    public bool MayPrepareFiscal => FiscalDocuments.CanManage(access.Unit);
    public WorkshopCommercialPage<WorkshopCounterListRow>? Sales { get; private set; }
    public WorkshopCounterDetail? Detail { get; private set; }

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue) Detail = await counter.DetailAsync(id.Value, ct);
        else
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da frente de caixa.");
            Sales = await counter.DirectoryAsync(Filter, ct);
        }
    }

    public async Task<IActionResult> OnGetReciboAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var pdf = await counter.ReceiptAsync(id, ct);
        return File(pdf.Content, "application/pdf", pdf.Name);
    }

    public Task<IActionResult> OnPostConfirmarAsync([FromRoute] Guid id, int version, CancellationToken ct) =>
        ChangeAsync(id, counter.PostAsync(id, version, ct), "Venda confirmada.", ct);

    public Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, string? motivo, CancellationToken ct) =>
        ChangeAsync(id, counter.CancelAsync(id, version, motivo, ct), "Venda cancelada.", ct);

    private async Task<IActionResult> ChangeAsync(Guid id, Task action, string notice, CancellationToken ct)
    {
        try
        {
            await action;
            TempData["RegistroSalvo"] = notice;
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (InvalidData error) { return await FailureAsync(id, error, 400, ct); }
        catch (ConcurrentEdit error) { return await FailureAsync(id, error, 409, ct); }
    }

    private async Task<IActionResult> FailureAsync(Guid id, Exception error, int status, CancellationToken ct)
    {
        Detail = await counter.DetailAsync(id, ct);
        return FormError(error.Message, status);
    }
}
