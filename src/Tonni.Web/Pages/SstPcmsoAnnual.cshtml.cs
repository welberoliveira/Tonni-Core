using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SstPcmsoAnnualModel(SstPcmso service, SstPcmsoAnnualIssuance issuance) : SstPcmsoPageModel(service)
{
    [BindProperty] public DateOnly? De { get; set; }
    [BindProperty] public DateOnly? Ate { get; set; }
    [BindProperty] public string? Consideracoes { get; set; }
    [BindProperty] public string? Discussao { get; set; }
    [BindProperty] public Guid Operacao { get; set; } = Guid.NewGuid();
    public SstPcmsoAnnual? Report { get; private set; }
    public SstPcmsoAnnualReview? Review { get; private set; }
    public bool CanIssue { get; private set; }
    public Guid Id { get; private set; }
    public string FormAddress => Link($"/{Id:D}/relatorio-anual");

    public async Task OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        Id = id;
        Report = await Service.AnnualAsync(id, null, null, null, ct);
        CanIssue = await issuance.CanReviewAsync(id, ct);
        De = Report.From;
        Ate = Report.To;
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, string? formato, CancellationToken ct)
    {
        Id = id;
        CanIssue = await issuance.CanReviewAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || De is null || Ate is null)
                throw new Tonni.Application.InvalidData("Informe o início e o fim do período.");
            if (formato is "pdf" or "word")
            {
                var file = await Service.AnnualFileAsync(id, De, Ate, Consideracoes, formato == "word", ct);
                return File(file.Content, file.MediaType, file.Name);
            }
            if (formato == "revisar")
            {
                Review = await issuance.ReviewAsync(id, new(Operacao, De, Ate, Consideracoes, Discussao), ct);
                Report = Review.Report;
            }
            else if (formato == "previa") Report = await Service.AnnualAsync(id, De, Ate, Consideracoes, ct);
            else throw new Tonni.Application.InvalidData("Escolha uma ação do relatório anual.");
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostEmitirAsync([FromRoute] Guid id, string? proof, CancellationToken ct)
    {
        Id = id;
        try
        {
            var issue = await issuance.IssueAsync(id, new(proof), ct);
            TempData["RegistroSalvo"] = "Relatório anual emitido.";
            return LocalRedirect(Link($"/{id:D}/relatorio-anual/emissoes/{issue:D}"));
        }
        catch (Tonni.Application.InvalidData error)
        {
            CanIssue = await issuance.CanReviewAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            CanIssue = await issuance.CanReviewAsync(id, ct);
            return FormError(error.Message, 409);
        }
    }
}
