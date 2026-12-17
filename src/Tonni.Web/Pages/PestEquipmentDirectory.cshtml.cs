using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class PestEquipmentPageModel(PestEquipmentService equipment) : RecordForm
{
    protected PestEquipmentService Equipment { get; } = equipment;
    public bool MayManage => Equipment.MayManage;
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "responsavel")] public Guid? Responsible { get; set; }
    public string Root => $"{Request.PathBase}/equipamentos";
    public int PageIndex => Math.Clamp(PageNumber ?? 1, 1, 3000);

    public string Link(string suffix = "", int? page = null, string? handler = null, Guid? order = null) =>
        QueryHelpers.AddQueryString(Root + suffix, new Dictionary<string, string?>
        {
            ["q"] = Search, ["tipo"] = Kind, ["situacao"] = State, ["responsavel"] = Responsible?.ToString("D"),
            ["p"] = (page ?? PageIndex) > 1 ? (page ?? PageIndex).ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
            ["handler"] = handler, ["ordem"] = order?.ToString("D")
        });

    public static string Day(DateOnly? value) => value?.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) ?? "—";
}

public sealed class PestEquipmentDirectoryModel(PestEquipmentService equipment) : PestEquipmentPageModel(equipment)
{
    [BindProperty] public PestEquipmentReviewInput Review { get; set; } = new(Guid.Empty, 0, default, null, true, null);
    public PestEquipmentPage? Results { get; private set; }
    public PestEquipmentDetail? Detail { get; private set; }
    public IReadOnlyList<PestChoice> Technicians { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de equipamentos e EPIs.");
        if (id.HasValue)
        {
            Detail = await Equipment.DetailAsync(id.Value, ct);
            Review = new(Guid.NewGuid(), Detail.Item.Record.Version, PestMonitoring.Today, null, true, null);
        }
        else
        {
            Results = await Equipment.ListAsync(Search, Kind, State, Responsible, PageIndex, ct);
            if (MayManage) Technicians = await Equipment.TechniciansAsync(ct);
        }
        return Page();
    }

    public Task<IActionResult> OnPostRevisarAsync([FromRoute] Guid id, CancellationToken ct) => ChangeAsync(id, async () =>
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a data e o resultado da revisão.");
        await Equipment.ReviewAsync(id, Review, ct);
    }, "Revisão registrada.", ct);

    public Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct) =>
        ChangeAsync(id, () => Equipment.SetActiveAsync(id, new(Active: active, Version: version), ct), active ? "Item restaurado." : "Item arquivado.", ct);

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> action, string message, CancellationToken ct)
    {
        Equipment.Require(manage: true);
        try
        {
            await action();
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { Detail = await Equipment.DetailAsync(id, ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { Detail = await Equipment.DetailAsync(id, ct); return FormError(error.Message); }
    }
}
