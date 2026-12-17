using System.Text.RegularExpressions;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimateMonitoringBilling
{
    private static readonly Regex PlanCodeFormat = new("^[a-z0-9][a-z0-9-]{0,39}$", RegexOptions.CultureInvariant);

    private IReadOnlyList<ClimateMonitoringPlan> Plans(ClimateMonitoringPlan? current = null)
    {
        var plans = settings.Plans ?? [];
        if (plans.Any(plan => plan is null || !PlanCodeFormat.IsMatch(plan.Code ?? "") ||
            string.IsNullOrWhiteSpace(plan.Name) || plan.Name.Length > 120 || plan.PointLimit is < 1 or > 100 ||
            plan.MonthlyAmount is <= 0 or > 9_999_999.99m || plan.MonthlyAmount != decimal.Round(plan.MonthlyAmount, 2)) ||
            plans.Select(plan => plan.Code).Distinct(StringComparer.Ordinal).Count() != plans.Length)
            throw new InvalidOperationException("Confira os códigos, limites e valores dos planos de monitoramento na configuração.");

        var available = current is null ? plans : plans.Where(plan => plan.Code != current.Code).Append(current);
        return available.OrderBy(plan => plan.MonthlyAmount).ThenBy(plan => plan.PointLimit).ThenBy(plan => plan.Code, StringComparer.Ordinal).ToArray();
    }

    private static ClimateMonitoringPlan? SavedPlan(ClimateMonitoringSubscription? offer) =>
        offer is { PlanCode: { } code, PlanName: { } name, PlanPointLimit: int limit } ? new(code, name, limit, offer.MonthlyAmount) : null;

    private ClimateMonitoringPlan? OfferPlan(ClimateMonitoringSubscription? offer, ClimateMonitoringBillingInput input, int pointCount)
    {
        var current = SavedPlan(offer);
        var code = input.PlanCode ?? current?.Code;
        if (code is null)
        {
            if (input.PlanAmount.HasValue) throw new InvalidData("Selecione o plano correspondente ao valor informado.");
            if (offer is not null || settings.HasPrice) return null;
            throw new InvalidData(Plans().Any() ? "Selecione um plano compatível com os pontos monitorados."
                : "O faturamento do Tonni precisa configurar os planos de monitoramento.");
        }
        var selected = Plans(current).SingleOrDefault(plan => plan.Code == code);
        if (selected is null || selected.PointLimit < pointCount)
            throw new InvalidData("Selecione um plano que comporte todos os pontos monitorados.");
        if (input.PlanAmount is decimal expected && expected != selected.MonthlyAmount)
            throw new ConcurrentEdit("O valor do plano mudou. Confira os planos e confirme o envio novamente.");
        return selected;
    }
}
