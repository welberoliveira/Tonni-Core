using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityPlanFormModel(SecurityScheduling scheduling, SecurityOperations security, SecurityChecklists checklists, SecurityAssets assets) : SecurityScheduleForm
{
    [BindProperty(SupportsGet = true, Name = "contrato")] public Guid? SourceContract { get; set; }
    [BindProperty] public MaintenanceInput Input { get; set; } = new("", Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, 1,
        SecurityScheduling.LocalDate(DateTimeOffset.UtcNow), new TimeOnly(8, 0), 60);
    public MaintenanceRow? Detail { get; private set; }
    public SecurityPlanContract? Contract { get; private set; }
    public IEnumerable<SecurityOption> Equipment => Contract is { } contract
        ? Systems.Where(item => item.ParentId == contract.SiteId && (contract.Systems.Length == 0 || contract.Systems.Contains(item.Id))) : Systems;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { } row)
        {
            var plan = row.Plan;
            if (!plan.Active) return RedirectToPage("/SecurityPlans", new { id });
            Input = new(plan.Name, plan.SiteId, plan.SystemId, plan.ChecklistId, plan.TechnicianId, plan.Months, plan.NextDate,
                plan.StartTime, plan.Duration, plan.Version, Contract?.Id, plan.AssetId);
        }
        else if (Contract is { } contract)
        {
            var day = Input.NextDate < contract.StartsOn ? contract.StartsOn : Input.NextDate;
            if (!contract.Covers(day)) throw new Tonni.Application.InvalidData("Selecione um contrato ativo com vigência disponível.");
            Input = Input with { Name = $"Preventiva do contrato {contract.Code}", SiteId = contract.SiteId, Months = contract.Months,
                NextDate = day, ContractId = contract.Id, SystemId = contract.Systems.Length == 1 ? contract.Systems[0] : Guid.Empty };
        }
        else if (AssetFilter is Guid assetId)
        {
            var asset = (await assets.DetailAsync(assetId, ct)).Asset;
            Input = Input with { SiteId = asset.SiteId, SystemId = asset.SystemId, AssetId = asset.Id };
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Input.ContractId != Contract?.Id)
            return FormError("Mantenha o contrato de origem do plano.");
        return await PersistAsync(() => scheduling.SavePlanAsync(id, Input, ct), "/SecurityPlans", "Plano salvo.");
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        await LoadOptionsAsync(security, checklists, ct);
        if (id.HasValue && SourceContract.HasValue) throw new Tonni.Application.InvalidData("O plano conserva o contrato de origem.");
        if (id.HasValue) Detail = await scheduling.PlanAsync(id.Value, ct);
        Assets = await assets.OptionsAsync(ct, Detail?.Plan.AssetId);
        Contract = SourceContract is Guid source ? await scheduling.ContractOptionsAsync(source, ct) : Detail?.Contract;
    }
}
