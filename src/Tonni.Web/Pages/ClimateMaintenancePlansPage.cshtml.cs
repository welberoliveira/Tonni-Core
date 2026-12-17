using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateMaintenancePlansPageModel(ClimateMaintenancePlans service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "tipo")] public Guid? Type { get; set; }
    [BindProperty(SupportsGet = true, Name = "equipamento")] public Guid? Equipment { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "tamanho")] public int? Size { get; set; }
    public bool Manage => service.CanManage;
    public IReadOnlyList<ClimateMaintenanceType> Types { get; private set; } = [];
    public ClimateMaintenancePage Directory { get; private set; } = new([], 0, 0, 0, 1, 25);
    public ClimateMaintenanceView? Detail { get; private set; }
    public ClimateMaintenanceView? Suggested { get; private set; }
    public IReadOnlyList<ClimateMaintenanceAssignment> Assignments { get; private set; } = [];
    public IReadOnlyList<ClimateMaintenanceRevisionEntry> History { get; private set; } = [];
    private string Base => $"{Request.PathBase}{ClimateMaintenancePlans.Path}";
    public string Link(string suffix = "", string? status = null, int? page = null, int? revision = null) => QueryHelpers.AddQueryString(Base + suffix,
        new Dictionary<string, string?> { ["q"] = Search, ["tipo"] = Type?.ToString("D"), ["equipamento"] = Equipment?.ToString("D"),
            ["situacao"] = status ?? State, ["p"] = page?.ToString(), ["tamanho"] = Size?.ToString(), ["revisao"] = revision?.ToString() });

    public async Task OnGetAsync(Guid? id, int? revisao, CancellationToken ct)
    {
        if (id is Guid key)
        {
            Detail = await service.GetAsync(key, revisao, ct);
            History = await service.HistoryAsync(key, ct);
            if (Manage) Assignments = await service.AssignmentsAsync(key, Equipment, ct);
            return;
        }
        State = ClimateMaintenancePlans.States.Contains(State) ? State : Equipment.HasValue ? ClimateMaintenancePlans.Active : ClimateMaintenancePlans.All;
        Types = await service.TypesAsync(ct);
        Directory = await service.ListAsync(new(Search, State, Type, PageNumber ?? 1, Size ?? 25, Equipment), ct);
        if (Equipment is Guid asset) Suggested = await service.SuggestedAsync(asset, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            await service.SetActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Plano ativado." : "Plano inativado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error)
        {
            await OnGetAsync(id, null, ct);
            return FormError(error.Message, 409);
        }
    }
}
