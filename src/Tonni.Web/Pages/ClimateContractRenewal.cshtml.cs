using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateContractRenewalModel(ClimatePlans service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public int Version { get; set; }
        public DateOnly? EndsOn { get; set; }
        public string? MonthlyValue { get; set; }
        public string? Reason { get; set; }
        public string? Confirmation { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public ClimateContractView Contract { get; private set; } = null!;
    public ClimateRenewalPreview? Preview { get; private set; }
    public static DateOnly Maximum { get; } = new(2100, 12, 31);
    public bool Finance => service.Finance;
    public bool MayManageFinance => service.MayManageFinance;
    public string Back => $"{Request.PathBase}/contratos/{Contract.Id:D}";
    public string FormPath => $"{Back}/renovar";
    public bool CanRenew => Contract.Active && Contract.MayChangeTerm && Contract.EndsOn < Maximum;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        Contract = await service.ContractAsync(id, ct);
        if (!Contract.MayChangeTerm) throw new AccessDenied();
        if (!CanRenew) return LocalRedirect(Back);
        Input.Version = Contract.Version;
        Input.EndsOn = Contract.EndsOn.Year == 2100 ? Maximum : Contract.EndsOn.AddYears(1);
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid id, CancellationToken ct) => SubmitAsync(id, false, ct);
    public Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid id, CancellationToken ct) => SubmitAsync(id, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid id, bool preview, CancellationToken ct)
    {
        Contract = await service.ContractAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || !Input.EndsOn.HasValue)
                throw new Tonni.Application.InvalidData("Confira a data final e o motivo da renovação.");
            var data = new ClimateRenewalInput(Input.Operation, Input.Version, Input.EndsOn.Value, ReadMonthlyAmount(), Input.Reason, Input.Confirmation);
            if (preview)
            {
                Preview = await service.PreviewRenewalAsync(id, data, ct);
                Input.Confirmation = Preview.Confirmation;
                ModelState.Remove("Input.Confirmation");
                return Page();
            }
            var renewal = await service.RenewContractAsync(id, data, ct);
            TempData["RegistroSalvo"] = "Renovação confirmada.";
            return LocalRedirect($"{Back}#renovacao-{renewal:D}");
        }
        catch (Tonni.Application.InvalidData error) { return Failure(error.Message, 400); }
        catch (ConcurrentEdit error) { return Failure(error.Message, 409); }
    }

    private IActionResult Failure(string message, int status)
    {
        Input.Version = Contract.Version;
        Input.Confirmation = null;
        ModelState.Remove("Input.Version");
        ModelState.Remove("Input.Confirmation");
        return FormError(message, status);
    }

    private decimal? ReadMonthlyAmount()
    {
        if (string.IsNullOrWhiteSpace(Input.MonthlyValue)) return null;
        if (Input.MonthlyValue.Length <= 15 && decimal.TryParse(Input.MonthlyValue.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value)) return value;
        throw new Tonni.Application.InvalidData("Informe o valor mensal em reais com até duas casas decimais.");
    }
}
