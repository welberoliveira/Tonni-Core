using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SstExamValueModel(SstExams service) : SstExamPageModel(service)
{
    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");
    [BindProperty] public Guid Operation { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Amount { get; set; }
    [BindProperty] public string? Reason { get; set; }
    public SstExamValue Detail { get; private set; } = null!;
    public string FormAddress => Link($"/{Detail.Exam:D}/valor");
    public string Back => Link($"/{Detail.Exam:D}");
    public static string Display(decimal amount) => amount.ToString("C", Brazil);

    public async Task OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        Detail = await Service.ReadValueAsync(id, ct);
        Version = Detail.Version;
        Operation = Guid.NewGuid();
        Amount = Detail.Amount?.ToString("0.00", Brazil);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do valor do exame.");
            decimal? amount = null;
            if (!string.IsNullOrWhiteSpace(Amount))
            {
                if (!decimal.TryParse(Amount.Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, Brazil, out var parsed))
                    throw new Tonni.Application.InvalidData("Informe o valor em reais, com vírgula para os centavos.");
                amount = parsed;
            }
            await Service.SaveValueAsync(id, new(Operation, Version, amount, Reason), ct);
            TempData["RegistroSalvo"] = "Valor do exame salvo.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error)
        {
            Detail = await Service.ReadValueAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            await OnGetAsync(id, ct);
            ModelState.Clear();
            return FormError(error.Message, 409);
        }
    }
}
