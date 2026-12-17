using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateCommissionRuleFormModel(ClimateCosts costs) : ClimateCostPage(costs)
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Technician { get; set; }
        public string Mode { get; set; } = ClimateCosts.CommissionPercent;
        public string Rate { get; set; } = "";
        public bool Active { get; set; } = true;
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public IReadOnlyList<ClimateChoice> People { get; private set; } = [];
    public string Back => Link("/comissoes/regras");
    public string FormPath => Link(Id is Guid key ? $"/comissoes/regras/{key:D}/editar" : "/comissoes/regras/nova");

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Costs.Require(true);
        Id = id;
        if (id is Guid key)
        {
            var row = await Costs.CommissionRuleAsync(key, ct);
            Input = new() { Operation = key, Technician = row.Technician, Mode = row.Mode, Rate = row.Rate.ToString("0.##", Portuguese),
                Active = row.Active, Version = row.Version };
        }
        await LoadPeopleAsync(ct);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Costs.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da regra.");
            await Costs.SaveCommissionRuleAsync(id, new(Input.Operation, Input.Technician, Input.Mode,
                ReadDecimal(Input.Rate, "valor da regra") ?? 0, Input.Active, Input.Version), ct);
            TempData["RegistroSalvo"] = "Regra de comissão salva.";
            return LocalRedirect(Back);
        }
        catch (Tonni.Application.InvalidData error) { await LoadPeopleAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadPeopleAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task LoadPeopleAsync(CancellationToken ct)
    {
        if (Id is Guid key)
        {
            var row = await Costs.CommissionRuleAsync(key, ct);
            People = [new(row.Technician, row.Name)];
        }
        else People = await Costs.CommissionTechniciansAsync(ct, withoutRule: true);
    }
}
