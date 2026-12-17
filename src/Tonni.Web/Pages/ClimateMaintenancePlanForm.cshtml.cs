using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateMaintenanceItemFields
{
    public string? Description { get; set; }
    public string? Component { get; set; }
    public string? Category { get; set; } = "Inspeção";
    public string? Frequency { get; set; }
    public int? UsageHours { get; set; }
    public string? Performer { get; set; } = ClimateMaintenancePlans.Internal;
    public string? OnDue { get; set; } = ClimateMaintenancePlans.Notify;
    public bool Always { get; set; }

    public ClimateMaintenanceItem Record => new(Description, Component, Category, Frequency, UsageHours, Performer, OnDue, Always);
    public static ClimateMaintenanceItemFields From(ClimateMaintenanceItem item) => new()
    {
        Description = item.Description, Component = item.Component, Category = item.Category, Frequency = item.Frequency,
        UsageHours = item.UsageHours, Performer = item.Performer, OnDue = item.OnDue, Always = item.Always
    };
}

public sealed class ClimateMaintenancePlanFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public int Version { get; set; }
    public string? Name { get; set; }
    public string Frequency { get; set; } = "Mensal";
    public string? Notes { get; set; }
    public bool Active { get; set; } = true;
    public Guid[] Types { get; set; } = [];
    public List<ClimateMaintenanceItemFields> Items { get; set; } = [];
}

public sealed class ClimateMaintenancePlanFormModel(ClimateMaintenancePlans service) : RecordForm
{
    [BindProperty] public ClimateMaintenancePlanFields Input { get; set; } = new();
    [BindProperty(SupportsGet = true, Name = "equipamento")] public Guid? Equipment { get; set; }
    public Guid? Id { get; private set; }
    public IReadOnlyList<ClimateMaintenanceType> Types { get; private set; } = [];
    private string Path(string suffix = "") => QueryHelpers.AddQueryString($"{Request.PathBase}{ClimateMaintenancePlans.Path}{suffix}",
        new Dictionary<string, string?> { ["equipamento"] = Equipment?.ToString("D") });
    public string Back => Id is Guid id ? Path($"/{id:D}") : Path();

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require(true);
        Id = id;
        ClimateMaintenanceView? plan = null;
        if (id is Guid key)
        {
            plan = await service.GetAsync(key, null, ct);
            Input = new() { Name = plan.Name, Frequency = plan.Frequency, Notes = plan.Notes, Active = plan.Active, Version = plan.Version,
                Types = plan.Types.Select(type => type.Id).ToArray(), Items = plan.Items.Select(ClimateMaintenanceItemFields.From).ToList() };
        }
        else Input.Items.Add(new());
        await OptionsAsync(plan, ct);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do plano e as horas de uso.");
            var saved = await service.SaveAsync(id, new(Input.Operation, Input.Version, Input.Name, Input.Frequency, Input.Notes,
                Input.Active, Input.Types, Input.Items.Select(item => item.Record).ToArray()), ct);
            TempData["RegistroSalvo"] = "Plano de manutenção salvo.";
            return LocalRedirect(Path($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return await FailureAsync(error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await FailureAsync(error.Message, 409, ct); }
    }

    private async Task<IActionResult> FailureAsync(string message, int status, CancellationToken ct)
    {
        await OptionsAsync(Id is Guid id ? await service.GetAsync(id, null, ct) : null, ct);
        if (Input.Items.Count == 0) Input.Items.Add(new());
        return FormError(message, status);
    }

    private async Task OptionsAsync(ClimateMaintenanceView? plan, CancellationToken ct) =>
        Types = (await service.TypesAsync(ct)).Concat(plan?.Types ?? []).DistinctBy(type => type.Id).OrderBy(type => type.Name).ToArray();
}
