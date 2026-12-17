using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopReceivableScheduleModel(WorkshopReceivables service) : WorkshopReceivablePage
{
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Schedule { get; set; }
    public ReceivableDetail Detail { get; private set; } = null!;
    public IReadOnlyList<PayablePartInput> Preview { get; private set; } = [];
    public string Back => Link($"/{Detail.Header.Id:D}");
    public string ScheduleAddress => Link($"/{Detail.Header.Id:D}/parcelar");

    internal static string FormatParts(IEnumerable<ReceivablePartRow> rows) =>
        string.Join('\n', rows.Select(row => $"{Iso(row.DueOn)}: {WorkshopPayableFormModel.UiAmount(row.Amount)}"));

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        service.Require(manage: true);
        Detail = await service.GetAsync(id, ct);
        if (Detail.Header.Cancelled || Detail.Header.ActivityRecorded || Detail.Header.SupplyCharge is not null) return LocalRedirect(Back);
        Version = Detail.Header.Version;
        Schedule = FormatParts(Detail.Parts);
        return Page();
    }

    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid id, CancellationToken ct) => ApplyAsync(id, true, ct);
    public Task<IActionResult> OnPostAsync([FromRoute] Guid id, CancellationToken ct) => ApplyAsync(id, false, ct);

    private async Task<IActionResult> ApplyAsync(Guid id, bool preview, CancellationToken ct)
    {
        service.Require(manage: true);
        Detail = await service.GetAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a versão e os dados das parcelas.");
            var input = new ReceivableScheduleInput(Version, WorkshopPayableFormModel.ReadParts(Schedule));
            if (preview)
            {
                Preview = await service.PreviewScheduleAsync(id, input, ct);
                return Page();
            }
            await service.SetScheduleAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Parcelas da cobrança salvas.";
            return LocalRedirect(Back);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
