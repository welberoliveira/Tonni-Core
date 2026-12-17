using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstQuestionnaireOption(string Label, int Weight);
public sealed record SstQuestionnaireRule(string Question, string Kind, string? Category, string? Severity, SstQuestionnaireOption[] Options)
{
    public string[] DisplayOptions() => Kind == SstQuestionnaires.Descriptive ? [] : [.. Options.Select(option => option.Label), SstQuestionnaires.Abstain];
}
public sealed record SstQuestionnaireWeightInput(int Position, string? Kind, string? Category, string? Severity, string[]? Labels, int[]? Weights);
public sealed record SstQuestionnaireWeightChange(int Version, SstQuestionnaireWeightInput[]? Questions, bool SeverityOnly = false);
public sealed record SstQuestionnaireWeightSheet(SstQuestionnaireRow Survey, IReadOnlyList<SstQuestionnaireRule> Questions, IReadOnlyList<int> ScaleWeights);

public sealed partial class SstQuestionnaires
{
    public const string Scale = "Escala";
    public const string Binary = "Sim/Não";
    public const string Multiple = "Múltipla escolha";
    public const string Descriptive = "Texto";
    public const string Abstain = "Prefiro não responder";
    public const int MaxOptions = 8;
    public const int MaxWeight = 10;
    public static IReadOnlyList<string> Kinds { get; } = [Scale, Binary, Multiple, Descriptive];
    public static IReadOnlyList<string> Severities { get; } = ["Baixa", "Alta", "Grave"];
    public static IReadOnlyList<string> Categories { get; } =
        ["Ambiente de trabalho", "Condições físicas", "Natureza do trabalho", "Organização do trabalho", "Riscos ambientais", "Carga de trabalho",
         "Trabalho em equipe", "Comunicação", "Mudanças", "Liderança", "Assédio moral", "Assédio sexual"];
    public static IReadOnlyList<string> BinaryLabels { get; } = ["Sim", "Não"];

    public async Task<SstQuestionnaireWeightSheet> ReadWeightsAsync(Guid id, CancellationToken ct)
    {
        Require();
        var record = await Rows.SingleOrDefaultAsync(row => row.Item.Id == id, ct) ?? throw new MissingRecord();
        await LogAsync(id, "sst.psicossocial_consultar_pesos", ct);
        return new(record.Display(), QuestionRulesOf(record.Item), WeightsOf(record.Item));
    }

    public async Task SaveWeightsAsync(Guid id, SstQuestionnaireWeightChange input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Status != Draft) throw new InvalidData("Edite pesos e criticidade enquanto a coleta está em rascunho.");
        var effective = QuestionRulesOf(row);
        if (input.Questions is not { Length: >= 1 and <= MaxQuestions } questions
            || questions.Any(question => question is null || question.Position < 0 || question.Position >= effective.Length)
            || questions.Select(question => question.Position).Distinct().Count() != questions.Length)
            throw new InvalidData("Selecione perguntas diferentes e válidas do questionário.");

        var configured = ReadRules(row);
        foreach (var change in questions)
        {
            var current = effective[change.Position];
            var severity = ValidateItem(change.Severity, Severities, "Escolha uma criticidade válida.");
            if (input.SeverityOnly)
            {
                var stored = configured.GetValueOrDefault(current.Question) ?? current with { Options = [] };
                configured[current.Question] = stored with { Severity = severity };
            }
            else configured[current.Question] = ValidateRule(current.Question, change, severity);
        }
        row.QuestionRules = JsonSerializer.Serialize(configured.Values.ToArray());
        ResetCounts(row);
        row.Version++;
        await LogAsync(id, input.SeverityOnly ? "sst.psicossocial_salvar_criticidades" : "sst.psicossocial_salvar_pesos", ct);
    }

    private static SstQuestionnaireRule ValidateRule(string question, SstQuestionnaireWeightInput input, string? severity)
    {
        var category = ValidateItem(input.Category, Categories, "Escolha uma categoria válida.");
        if (input.Kind == Descriptive)
        {
            if (input.Labels is { Length: > 0 } || input.Weights is { Length: > 0 })
                throw new InvalidData("Atribua o peso do texto na revisão das respostas.");
            return new(question, Descriptive, category, severity, []);
        }
        var labels = input.Kind switch
        {
            Scale => Choices.Take(DefaultWeights.Count).ToArray(),
            Binary => BinaryLabels.ToArray(),
            Multiple when input.Labels is { Length: >= 2 and <= MaxOptions } =>
                input.Labels.Select(label => CompanyService.Text(label, "Opção da pergunta", 120)).ToArray(),
            Multiple => throw new InvalidData("Informe de duas a oito opções para a pergunta de múltipla escolha."),
            _ => throw new InvalidData("Escolha um tipo de pergunta válido.")
        };
        if (labels.Distinct(StringComparer.OrdinalIgnoreCase).Count() != labels.Length || labels.Contains(Abstain, StringComparer.OrdinalIgnoreCase))
            throw new InvalidData("Use opções diferentes. Prefiro não responder já está disponível.");
        if (input.Weights is not { } weights || weights.Length != labels.Length || weights.Any(value => value is < -MaxWeight or > MaxWeight))
            throw new InvalidData("Informe um peso inteiro de −10 a 10 para cada opção.");
        return new(question, input.Kind!, category, severity, labels.Zip(weights, (name, weight) => new SstQuestionnaireOption(name, weight)).ToArray());
    }

    private static string? ValidateItem(string? value, IReadOnlyList<string> options, string message)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!options.Contains(value)) throw new InvalidData(message);
        return value;
    }

    private static Dictionary<string, SstQuestionnaireRule> ReadRules(SstQuestionnaire row) =>
        (row.QuestionRules is null ? [] : JsonSerializer.Deserialize<SstQuestionnaireRule[]>(row.QuestionRules) ?? [])
            .ToDictionary(rule => rule.Question, StringComparer.OrdinalIgnoreCase);

    internal static SstQuestionnaireRule[] QuestionRulesOf(SstQuestionnaire row)
    {
        var configured = ReadRules(row);
        var scale = Choices.Zip(WeightsOf(row), (name, weight) => new SstQuestionnaireOption(name, weight)).ToArray();
        return QuestionsOf(row).Select(question => configured.TryGetValue(question, out var rule)
            ? rule with { Question = question, Options = rule.Kind == Scale && rule.Options.Length == 0 ? scale : rule.Options }
            : new SstQuestionnaireRule(question, Scale, null, null, scale)).ToArray();
    }

    private static void RetainQuestionRules(SstQuestionnaire row, string[] questions)
    {
        if (row.QuestionRules is null) return;
        var remaining = ReadRules(row).Values.Where(rule => questions.Contains(rule.Question, StringComparer.OrdinalIgnoreCase)).ToArray();
        row.QuestionRules = remaining.Length == 0 ? null : JsonSerializer.Serialize(remaining);
    }

    private static void ResetCounts(SstQuestionnaire row) => row.Counts = JsonSerializer.Serialize(
        QuestionRulesOf(row).Select(rule => rule.Kind == Descriptive ? Array.Empty<int>() : new int[rule.Options.Length + 1]).ToArray());
}
