using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class SstQuestionnaireWeightsModel(SstQuestionnaires service) : SstQuestionnairePageModel(service)
{
    public sealed class WeightRow
    {
        public int Position { get; set; }
        public string Kind { get; set; } = SstQuestionnaires.Scale;
        public string? Category { get; set; }
        public string? Severity { get; set; }
        public int?[] ScaleWeights { get; set; } = SstQuestionnaires.DefaultWeights.Select(weight => (int?)weight).ToArray();
        public int?[] BinaryWeights { get; set; } = [0, 0];
        public string?[] Labels { get; set; } = new string?[SstQuestionnaires.MaxOptions];
        public int?[] MultipleWeights { get; set; } = new int?[SstQuestionnaires.MaxOptions];

        public SstQuestionnaireWeightInput ToInput(bool severityOnly)
        {
            if (severityOnly) return new(Position, null, null, Severity, null, null);
            if (Kind == SstQuestionnaires.Scale) return new(Position, Kind, Category, Severity, null, Required(ScaleWeights));
            if (Kind == SstQuestionnaires.Binary) return new(Position, Kind, Category, Severity, null, Required(BinaryWeights));
            if (Kind == SstQuestionnaires.Descriptive) return new(Position, Kind, Category, Severity, null, null);
            var options = Enumerable.Range(0, SstQuestionnaires.MaxOptions)
                .Select(index => (Label: Labels.ElementAtOrDefault(index), Weight: MultipleWeights.ElementAtOrDefault(index)))
                .Where(option => !string.IsNullOrWhiteSpace(option.Label) || option.Weight.HasValue).ToArray();
            return new(Position, Kind, Category, Severity, options.Select(option => option.Label ?? "").ToArray(),
                Required(options.Select(option => option.Weight)));
        }

        private static int[] Required(IEnumerable<int?> weights) => weights.Select(weight =>
            weight ?? throw new Tonni.Application.InvalidData("Preencha os pesos de todas as opções usadas.")).ToArray();
    }

    [BindProperty(SupportsGet = true, Name = "categoria")] public string? Category { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "criticidade")] public string? Severity { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public List<WeightRow> Edits { get; set; } = [];
    public SstQuestionnaireWeightSheet Sheet { get; private set; } = null!;
    public bool Editable => Sheet.Survey.Status == SstQuestionnaires.Draft;
    public string Path => WeightPath(Sheet.Survey.Id);
    public string FilteredPath => FilteredLink(Sheet.Survey.Id);
    private static string WeightPath(Guid id) => $"/{id:D}/pesos";
    private string FilteredLink(Guid id) => QueryHelpers.AddQueryString(Link(WeightPath(id), page: 1), new Dictionary<string, string?>
        { ["categoria"] = Category, ["tipo"] = Kind, ["criticidade"] = Severity });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, string? aplicar, CancellationToken ct)
    {
        Service.Require();
        try
        {
            CheckFilters();
            if (Edits.Count is < 1 or > SstQuestionnaires.MaxQuestions)
                throw new Tonni.Application.InvalidData("Selecione perguntas do questionário.");
            var severityOnly = aplicar == "criticidades";
            var rows = aplicar switch
            {
                "todas" or "criticidades" => Edits.ToArray(),
                _ when int.TryParse(aplicar, NumberStyles.None, CultureInfo.InvariantCulture, out var position) =>
                    Edits.Where(row => row.Position == position).ToArray(),
                _ => []
            };
            await Service.SaveWeightsAsync(id, new(Version, rows.Select(row => row.ToInput(severityOnly)).ToArray(), severityOnly), ct);
            TempData["RegistroSalvo"] = severityOnly ? "Criticidades salvas." : "Pesos salvos.";
            return LocalRedirect(FilteredLink(id));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            var posted = Edits;
            await LoadAsync(id, ct, validate: false);
            if (error is not ConcurrentEdit && Editable)
            {
                Edits = Edits.Select(row => posted.FirstOrDefault(input => input.Position == row.Position) ?? row).ToList();
            }
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct, bool validate = true)
    {
        Service.Require();
        if (validate) CheckFilters();
        Sheet = await Service.ReadWeightsAsync(id, ct);
        Version = Sheet.Survey.Version;
        Edits = Sheet.Questions.Select((rule, index) => (Rule: rule, Position: index))
            .Where(row => (string.IsNullOrEmpty(Category) || row.Rule.Category == Category)
                && (string.IsNullOrEmpty(Kind) || row.Rule.Kind == Kind)
                && (string.IsNullOrEmpty(Severity) || row.Rule.Severity == Severity))
            .Select(row => FromRule(row.Rule, row.Position, Sheet.ScaleWeights)).ToList();
    }

    private void CheckFilters()
    {
        if (!ModelState.IsValid || !Valid(Category, SstQuestionnaires.Categories) || !Valid(Kind, SstQuestionnaires.Kinds)
            || !Valid(Severity, SstQuestionnaires.Severities))
            throw new Tonni.Application.InvalidData("Confira os filtros e os campos das perguntas.");
    }

    private static bool Valid(string? value, IReadOnlyList<string> choices) => string.IsNullOrEmpty(value) || choices.Contains(value);

    private static WeightRow FromRule(SstQuestionnaireRule rule, int position, IReadOnlyList<int> scaleWeights)
    {
        var row = new WeightRow { Position = position, Kind = rule.Kind, Category = rule.Category, Severity = rule.Severity,
            ScaleWeights = scaleWeights.Select(weight => (int?)weight).ToArray() };
        var weights = rule.Options.Select(option => (int?)option.Weight).ToArray();
        if (rule.Kind == SstQuestionnaires.Scale) row.ScaleWeights = weights;
        else if (rule.Kind == SstQuestionnaires.Binary) row.BinaryWeights = weights;
        else
        {
            for (var index = 0; index < rule.Options.Length; index++)
            {
                row.Labels[index] = rule.Options[index].Label;
                row.MultipleWeights[index] = weights[index];
            }
        }
        return row;
    }
}
