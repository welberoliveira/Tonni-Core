using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateMonitoringBillingFormModel(ClimateMonitoringBilling service) : PageModel
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public int Version { get; set; }
        public Guid Client { get; set; }
        public Guid Payer { get; set; }
        public Guid[] Points { get; set; } = [];
        public string? Plan { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public string? Error { get; private set; }
    public ClimateMonitoringBillingOptions Options { get; private set; } = new([], [], [], null);
    public decimal? UnitPrice { get; private set; }
    public bool LegacyOffer { get; private set; }
    public string Base => Request.PathBase + ClimateMonitoringBilling.Path;
    public string Back => Id is Guid id ? $"{Base}/{id:D}" : Base;
    public string Address => Id.HasValue ? Back + "/editar" : Base + "/novo";

    public async Task<IActionResult> OnGetAsync(Guid? id, Guid? cliente, CancellationToken ct)
    {
        service.Require(manage: true);
        Id = id;
        if (id is Guid key)
        {
            var current = await service.DetailAsync(key, ct);
            if (current.Subscription.Status != ClimateMonitoringBilling.Pending) return LocalRedirect(Back);
            Input = new() { Version = current.Subscription.Version, Client = current.Subscription.ClientId,
                Payer = current.Subscription.PayerId, Points = current.Points.Select(point => point.Id).ToArray(),
                Plan = current.Subscription.Plan is { } plan ? PlanToken(plan) : null };
            OpenTerms(current.Subscription);
        }
        else Input.Client = cliente ?? Guid.Empty;
        await LoadAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        service.Require(manage: true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira o cliente, o responsável e os pontos da proposta.");
            var (code, amount) = ReadPlan();
            var saved = await service.SaveAsync(id, new(Input.Operation, Input.Version, Input.Client, Input.Payer, Input.Points, code, amount), ct);
            TempData["RegistroSalvo"] = "Proposta disponível no Espaço do Cliente.";
            return LocalRedirect($"{Base}/{saved:D}");
        }
        catch (InvalidData error) { return await ErrorAsync(error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ErrorAsync(error.Message, 409, ct); }
    }

    private async Task<IActionResult> ErrorAsync(string message, int status, CancellationToken ct)
    {
        if (Id is Guid key) OpenTerms((await service.DetailAsync(key, ct)).Subscription);
        await LoadAsync(ct);
        Error = message;
        Response.StatusCode = status;
        return Page();
    }

    public static string PlanToken(ClimateMonitoringPlan plan) => $"{plan.Code}:{plan.MonthlyAmount.ToString("0.00", CultureInfo.InvariantCulture)}";

    private (string? Code, decimal? Amount) ReadPlan()
    {
        if (string.IsNullOrEmpty(Input.Plan)) return (null, null);
        var pieces = Input.Plan.Split(':');
        if (pieces.Length != 2 || !decimal.TryParse(pieces[1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
            throw new InvalidData("Confira o plano de monitoramento escolhido.");
        return (pieces[0], amount);
    }

    private void OpenTerms(ClimateMonitoringBillingRow offer)
    {
        LegacyOffer = offer.Plan is null;
        if (LegacyOffer) UnitPrice = offer.PointPrice;
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Options = await service.OptionsAsync(Input.Client == Guid.Empty ? null : Input.Client, Id, ct);
        UnitPrice ??= Options.PointPrice;
    }
}
