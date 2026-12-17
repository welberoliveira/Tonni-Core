using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateRecurrenceFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid? ClientId { get; set; }
    public string Kind { get; set; } = ClimateBilling.Income;
    public string Description { get; set; } = "";
    public string? CategorySelection { get; set; }
    public Guid? SupplierId { get; set; }
    public Guid? CostCenterId { get; set; }
    public string Amount { get; set; } = "";
    public string Frequency { get; set; } = "Mês";
    public int DueDay { get; set; } = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).Day;
    public DateOnly StartsOn { get; set; } = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
    public DateOnly? EndsOn { get; set; }
    public bool Automatic { get; set; }
    public int Version { get; set; }
}

public sealed class ClimateRecurrenceFormModel(ClimateBilling service, ClimateFinancialCategories categories, ClimateSuppliers suppliers,
    ClimateCostCenters centers) : ClimateBillPage(service)
{
    [BindProperty] public ClimateRecurrenceFields Input { get; set; } = new();
    public Guid? EditId { get; private set; }
    public bool HasBills { get; private set; }
    public IReadOnlyList<ClimateChoice> Clients { get; private set; } = [];
    public ClimateFinancialCategoryField CategoryField { get; private set; } = new(null, [], null, null, null);
    public IReadOnlyList<ClimateSupplierOption> SupplierChoices { get; private set; } = [];
    public IReadOnlyList<ClimateCostCenterRow> CenterChoices { get; private set; } = [];
    public string BasePath => $"{Request.PathBase}/recebimentos/recorrencias";
    public string Back => EditId.HasValue ? $"{BasePath}/{EditId:D}" : BasePath;
    public string FormPath => EditId.HasValue ? $"{Back}/editar" : $"{BasePath}/nova";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require(true);
        EditId = id;
        var detail = id is Guid key ? await Service.RecurrenceAsync(key, ct) : null;
        if (detail is not null)
        {
            var row = detail.Plan;
            if (!row.Active) return LocalRedirect(Back);
            Input = new() { Operation = row.Id, Version = row.Version, ClientId = row.ClientUnitId, Kind = row.Kind, Description = row.Description,
                CategorySelection = ClimateFinancialCategoryField.Selected(row.FinancialCategoryId, row.Category), SupplierId = row.SupplierId,
                CostCenterId = row.CostCenterId, Amount = row.Amount.ToString("0.00", Pt), Frequency = row.Frequency, DueDay = row.DueDay,
                StartsOn = row.StartsOn, EndsOn = row.EndsOn, Automatic = row.OwnerId.HasValue };
        }
        await LoadChoicesAsync(detail, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require(true);
        EditId = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da recorrência.");
            var key = await Service.SaveRecurrenceAsync(id, new(Input.Operation, Input.ClientId, Input.Kind, Input.Description, null,
                ReadAmount(Input.Amount), Input.Frequency, Input.DueDay, Input.StartsOn, Input.EndsOn, Input.Automatic, Input.Version,
                ClimateFinancialCategoryField.Read(Input.CategorySelection), Input.SupplierId, Input.CostCenterId), ct);
            TempData["RegistroSalvo"] = "Recorrência salva.";
            return LocalRedirect($"{BasePath}/{key:D}");
        }
        catch (Tonni.Application.InvalidData error) { return await FailureAsync(error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await FailureAsync(error.Message, 409, ct); }
    }

    private async Task<IActionResult> FailureAsync(string error, int status, CancellationToken ct)
    {
        var detail = EditId is Guid key ? await Service.RecurrenceAsync(key, ct) : null;
        await LoadChoicesAsync(detail, ct);
        return FormError(error, status);
    }

    private async Task LoadChoicesAsync(ClimateRecurrenceView? detail, CancellationToken ct)
    {
        CategoryField = new(Input.CategorySelection, await categories.EntryChoicesAsync(ct), detail?.Plan.FinancialCategoryId,
            detail?.Plan.Kind, detail?.Plan.Category);
        SupplierChoices = await suppliers.EntryChoicesAsync(detail?.Plan.SupplierId, ct);
        CenterChoices = await centers.EntryChoicesAsync(detail?.Plan.CostCenterId, ct);
        Clients = await Service.ClientsAsync(ct);
        HasBills = detail?.HasBills == true;
        if (detail?.Plan.ClientUnitId is Guid client && Clients.All(row => row.Id != client))
            Clients = [.. Clients, new(client, detail.Client + " (arquivado)")];
    }
}
