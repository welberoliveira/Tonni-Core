using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstQuestionnaireFormModel(SstQuestionnaires service) : SstQuestionnairePageModel(service)
{
    public sealed class Fields
    {
        public Guid Operation { get; set; }
        public int Version { get; set; }
        public Guid? Assessment { get; set; }
        public string? Title { get; set; }
        public DateOnly? Deadline { get; set; }
        public int Minimum { get; set; } = SstQuestionnaires.MinResponses;
        public string? Questions { get; set; }
        public int[] Weights { get; set; } = SstQuestionnaires.DefaultWeights.ToArray();
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public SstQuestionnaireDetail? Detail { get; private set; }
    public IReadOnlyList<SstQuestionnaireAssessment> Choices { get; private set; } = [];
    public string Back => Detail is { } existing ? Link($"/{existing.Row.Id:D}") : Link();
    public string Action => Detail is { } existing ? Link($"/{existing.Row.Id:D}/editar") : Link("/novo");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a avaliação escolhida.");
        await LoadAsync(id, ct);
        if (Detail is { Row.Status: not SstQuestionnaires.Draft }) return LocalRedirect(Back);
        Input.Operation = Guid.NewGuid();
        if (Detail is { } record)
        {
            Input.Version = record.Row.Version;
            Input.Assessment = record.Row.Assessment;
            Input.Title = record.Row.Title;
            Input.Deadline = record.Row.Deadline;
            Input.Minimum = record.Minimum;
            Input.Weights = record.Weights.ToArray();
            Input.Questions = string.Join("\n", record.Questions);
        }
        else
        {
            Input.Assessment = Choices.Any(choice => choice.Id == Assessment) ? Assessment : null;
            Input.Deadline = SstTrainings.Today.AddDays(30);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || Input.Questions is { Length: > 4820 }) throw new Tonni.Application.InvalidData("Confira os campos do questionário.");
            var questions = Input.Questions?.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var saved = await Service.SaveAsync(id, new(Input.Operation, Input.Version, Input.Assessment, Input.Title, Input.Deadline, Input.Minimum,
                questions, Input.Weights), ct);
            TempData["RegistroSalvo"] = "Questionário salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            if (Input.Weights.Length != SstQuestionnaires.DefaultWeights.Count)
                Input.Weights = (Detail?.Weights ?? SstQuestionnaires.DefaultWeights).ToArray();
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (id is Guid key) Detail = await Service.DetailAsync(key, ct);
        else Choices = await Service.AssessmentOptionsAsync(true, ct);
    }
}
