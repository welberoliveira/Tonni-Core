using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateCommissionRulesModel(ClimateCosts costs) : ClimateCostPage(costs)
{
    public IReadOnlyList<ClimateCommissionRuleView> Rules { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken ct) => Rules = await Costs.CommissionRulesAsync(Index, ct);
}
