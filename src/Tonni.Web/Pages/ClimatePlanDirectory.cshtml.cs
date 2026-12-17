using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed record ClimatePlanStatus(Guid Id, bool Active, int Version, ClimatePlanPage Page);

public abstract class ClimatePlanPage(ClimatePlans service) : RecordForm
{
    protected ClimatePlans Service { get; } = service;
    [BindProperty(SupportsGet = true, Name = "contrato")] public Guid? ContractFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "equipamento")] public Guid? EquipmentFilter { get; set; }
    public bool IsContract { get; private set; }
    public bool Manage => Service.Manage;
    public bool Finance => Service.Finance;
    public bool MayManageFinance => Service.MayManageFinance;
    public bool MayReadQuotes => Service.MayReadQuotes;
    public string Resource => IsContract ? "contratos" : "rotinas";
    public string Title => IsContract ? "Contratos de manutenção" : "Rotinas de manutenção";
    public string RecordName => IsContract ? "contrato" : "rotina";

    protected void SetResource(string resource, bool manager = false)
    {
        IsContract = resource == "contratos";
        Service.Require(manager || IsContract);
    }

    public string Link(string suffix = "", int? page = null) => QueryHelpers.AddQueryString($"{Request.PathBase}/{Resource}{suffix}",
        new Dictionary<string, string?> { ["q"] = Search, ["arquivados"] = Archived ? "true" : null,
            ["contrato"] = ContractFilter?.ToString("D"), ["equipamento"] = EquipmentFilter?.ToString("D"),
            ["p"] = (page ?? PageNumber) is > 1 and { } index ? index.ToString(System.Globalization.CultureInfo.InvariantCulture) : null });
}

public sealed class ClimatePlanDirectoryModel(ClimatePlans service, ClimateBilling billing) : ClimatePlanPage(service)
{
    public ClimateContractView? Contract { get; private set; }
    public ClimateRoutineView? Routine { get; private set; }
    public IReadOnlyList<ClimateContractView> Contracts { get; private set; } = [];
    public IReadOnlyList<ClimateRoutineView> Routines { get; private set; } = [];
    public IReadOnlyList<ClimatePlanAsset> Assets { get; private set; } = [];
    public IReadOnlyList<ClimatePlannedWork> History { get; private set; } = [];
    public IReadOnlyList<ClimateRenewalRow> Renewals { get; private set; } = [];
    public ClimateBillingStatus? Billing { get; private set; }
    public Guid Operation { get; } = Guid.NewGuid();
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public async Task<IActionResult> OnGetAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct)
    {
        SetResource(recurso);
        if (id.HasValue) await DetailAsync(id.Value, ct);
        else if (IsContract) Contracts = await Service.ContractsAsync(Search, Archived, Index, ct);
        else Routines = await Service.RoutinesAsync(Search, Archived, ContractFilter, EquipmentFilter, Index, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] string recurso, [FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        SetResource(recurso, true);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação do registro.");
            if (IsContract) await Service.SetContractActiveAsync(id, active, version, ct);
            else await Service.SetRoutineActiveAsync(id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Registro restaurado." : "Registro arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await DetailAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await DetailAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostGerarAsync([FromRoute] string recurso, [FromRoute] Guid id, Guid operation, int version, CancellationToken ct)
    {
        SetResource(recurso, true);
        if (IsContract) return NotFound();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do ciclo.");
            var order = await Service.GenerateAsync(id, operation, version, ct);
            TempData["RegistroSalvo"] = "Ordem vinculada ao ciclo da rotina.";
            return RedirectToPage("/Orders", new { id = order });
        }
        catch (Tonni.Application.InvalidData error) { await DetailAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await DetailAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostMensalidadeAsync([FromRoute] string recurso, [FromRoute] Guid id, DateOnly due, CancellationToken ct)
    {
        SetResource(recurso, true);
        if (!IsContract) return NotFound();
        try
        {
            if (!ModelState.IsValid || due == default) throw new Tonni.Application.InvalidData("Confira o vencimento da mensalidade.");
            var bill = await billing.GenerateMonthlyAsync(id, due, ct);
            TempData["RegistroSalvo"] = "Mensalidade disponível.";
            return LocalRedirect($"{Request.PathBase}/recebimentos/{bill:D}");
        }
        catch (Tonni.Application.InvalidData error) { await DetailAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await DetailAsync(id, ct); return FormError(error.Message, 409); }
    }

    private async Task DetailAsync(Guid id, CancellationToken ct)
    {
        if (IsContract)
        {
            Contract = await Service.ContractAsync(id, ct);
            Assets = await Service.AssetsAsync(id, ct);
            if (Contract.HasRenewals) Renewals = await Service.RenewalsAsync(id, ct);
            if (Finance) Billing = await billing.StatusAsync(id, ct);
        }
        else
        {
            Routine = await Service.RoutineAsync(id, ct);
            History = await Service.HistoryAsync(id, Index, ct);
        }
    }
}
