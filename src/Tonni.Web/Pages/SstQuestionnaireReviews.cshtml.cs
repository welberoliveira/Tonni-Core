using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class SstQuestionnaireReviewsModel(SstQuestionnaires service) : SstQuestionnairePageModel(service)
{
    [BindProperty(SupportsGet = true, Name = "questionario")] public Guid? Questionnaire { get; set; }
    [BindProperty(SupportsGet = true, Name = "categoria")] public string? Category { get; set; }
    public SstQuestionnaireReviews? Results { get; private set; }
    public int ReviewPage => Math.Clamp(PageNumber ?? 1, 1, 100_000);
    private SstQuestionnaireReviewFilter Filter => new(Assessment, Site, Employer, Group, Questionnaire, Status, Category);
    public string ReviewLink(int? page = null) => QueryHelpers.AddQueryString(Link("/respostas", page: page ?? ReviewPage),
        new Dictionary<string, string?> { ["questionario"] = Questionnaire?.ToString("D"), ["categoria"] = Category });

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Service.Require();
        try
        {
            Assessments = await Service.AssessmentOptionsAsync(false, ct);
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da revisão.");
            Results = await Service.ReviewListAsync(Filter, ReviewPage, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error)
        {
            return FormError(error.Message);
        }
    }

    public async Task<IActionResult> OnPostAsync(Guid id, SstQuestionnaireReviewInput input, CancellationToken ct)
    {
        Service.Require();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o peso informado.");
            await Service.ReviewTextAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Avaliação da resposta salva.";
            return LocalRedirect(ReviewLink(1));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            await LoadAsync(ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Results = await Service.ReviewListAsync(Filter, ReviewPage, ct);
        Assessments = await Service.AssessmentOptionsAsync(false, ct);
    }
}
