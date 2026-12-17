using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimatePlanFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public int Version { get; set; }
    public Guid? Client { get; set; }
    public string? Name { get; set; }
    public string? Instructions { get; set; }
    public Guid? ProcedureId { get; set; }
    public int Months { get; set; } = 1;
    public DateOnly? StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public string? MonthlyValue { get; set; }
    public int? BillingDay { get; set; }
    public bool AutomaticBilling { get; set; }
    public Guid[] Equipment { get; set; } = [];
    public Guid? Asset { get; set; }
    public Guid? Contract { get; set; }
    public Guid? Technician { get; set; }
    public DateOnly? NextDay { get; set; }
    public bool Automatic { get; set; }
}

public sealed class ClimatePlanFormModel(ClimatePlans service, ClimateProcedures procedures) : ClimatePlanPage(service)
{
    [BindProperty] public ClimatePlanFields Input { get; set; } = new();
    [BindProperty(SupportsGet = true, Name = "origem")] public string? Origin { get; set; }
    public Guid? Id { get; private set; }
    public IReadOnlyList<ClimatePlanAsset> Assets { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Contracts { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Technicians { get; private set; } = [];
    public IReadOnlyList<ClimateProcedureChoice> Procedures { get; private set; } = [];
    public bool LockContract => Id is null && Origin == "contrato" && ContractFilter.HasValue;
    public bool LockAsset => Id.HasValue || Origin == "equipamento" && EquipmentFilter.HasValue;
    public bool LockTerm { get; private set; }
    public bool LockBillableTerm { get; private set; }
    public ClimateContractView? Contract { get; private set; }
    private string? OriginLink => IsContract ? null : Origin switch
    {
        "contrato" when ContractFilter is Guid contract => $"{Request.PathBase}/contratos/{contract:D}",
        "equipamento" when EquipmentFilter is Guid equipment => $"{Request.PathBase}/equipamentos/{equipment:D}",
        _ => null
    };
    public string Back => Id is Guid id ? Link($"/{id:D}") : OriginLink ?? Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct)
    {
        SetResource(recurso, true);
        Id = id;
        if (id is Guid key && IsContract)
        {
            var row = await Service.ContractAsync(key, ct);
            if (!row.Active) return LocalRedirect(Back);
            LoadTerm(row);
            Input = new() { Client = row.ClientId, Name = row.Name, Instructions = row.Scope, Months = row.Months, StartsOn = row.StartsOn,
                EndsOn = row.EndsOn, Version = row.Version, MonthlyValue = row.MonthlyValue?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR")),
                Equipment = (await Service.AssetsAsync(key, ct)).Select(asset => asset.Id).ToArray(), BillingDay = row.BillingDay, AutomaticBilling = row.AutomaticBilling };
        }
        else if (id is Guid routineId)
        {
            var row = await Service.RoutineAsync(routineId, ct);
            if (!row.Active || row.PlanApplicationId.HasValue) return LocalRedirect(Back);
            Input = new() { Name = row.Name, Instructions = row.Procedure, ProcedureId = row.ProcedureId, Months = row.Months, NextDay = row.NextDay, Version = row.Version,
                Asset = row.EquipmentId, Contract = row.ContractId, Technician = row.TechnicianId, Automatic = row.Automatic };
        }
        else if (!IsContract)
        {
            Input.Contract = ContractFilter;
            Input.Asset = EquipmentFilter;
            if (ContractFilter.HasValue) Input.Months = (await Service.ContractAsync(ContractFilter.Value, ct)).Months;
        }
        await OptionsAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct)
    {
        SetResource(recurso, true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do formulário.");
            if (id is null && !IsContract && (LockContract && ContractFilter != Input.Contract || LockAsset && EquipmentFilter != Input.Asset))
                throw new Tonni.Application.InvalidData("Mantenha o contrato ou equipamento da ficha de origem.");
            var saved = IsContract
                ? await Service.SaveContractAsync(id, new(Input.Operation, Input.Client ?? Guid.Empty, Input.Name ?? "", Input.Instructions ?? "",
                    Input.StartsOn ?? default, Input.EndsOn ?? default, Input.Months, MonthlyValue(), Input.Equipment, Input.Version,
                    Input.BillingDay, MayManageFinance || Input.AutomaticBilling ? Input.AutomaticBilling : null), ct)
                : await Service.SaveRoutineAsync(id, new(Input.Operation, Input.Asset ?? Guid.Empty, Input.Contract, Input.Technician ?? Guid.Empty,
                    Input.Name ?? "", Input.Instructions ?? "", Input.NextDay ?? default, Input.Months, Input.Version, Input.Automatic, Input.ProcedureId), ct);
            TempData["RegistroSalvo"] = "Cadastro salvo.";
            return LocalRedirect(!id.HasValue ? OriginLink ?? Link($"/{saved:D}") : Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return await FailureAsync(error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await FailureAsync(error.Message, 409, ct); }
    }

    private async Task<IActionResult> FailureAsync(string message, int status, CancellationToken ct)
    {
        if (IsContract && Id is Guid id) LoadTerm(await Service.ContractAsync(id, ct));
        await OptionsAsync(ct);
        return FormError(message, status);
    }

    private void LoadTerm(ClimateContractView contract)
    {
        Contract = contract;
        LockTerm = contract.HasRenewals;
        LockBillableTerm = !contract.MayChangeTerm;
    }

    private decimal? MonthlyValue()
    {
        if (string.IsNullOrWhiteSpace(Input.MonthlyValue)) return null;
        if (Input.MonthlyValue.Length <= 15 && decimal.TryParse(Input.MonthlyValue.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value)) return value;
        throw new Tonni.Application.InvalidData("Informe o valor mensal em reais com até duas casas decimais.");
    }

    private async Task OptionsAsync(CancellationToken ct)
    {
        var sourceContract = !IsContract && LockContract ? ContractFilter : null;
        var assets = await Service.AssetsAsync(sourceContract, ct);
        Assets = assets.OrderBy(row => row.Client).ThenBy(row => row.Place).ThenBy(row => row.Room).ThenBy(row => row.Code).ToArray();
        if (IsContract) return;
        Contracts = await Service.ContractChoicesAsync(ct);
        Technicians = await Service.TechniciansAsync(ct);
        Procedures = await procedures.ChoicesAsync("Preventiva", ct);
    }
}
