using Tonni.Modules;

namespace Tonni.Application;

public sealed record StageTransition(string Executor, string? Destination, string Condition, string? Field, string? Value);
public sealed record StageTransitionInput(string? Title, string? Executor, string? Destination, string? Condition, string? Field,
    string? Value, int Version = 1, string[]? Required = null, string? After = null, string? Classification = null,
    bool FieldWork = false, bool PhotoRequired = false, bool SignatureRequired = false);
public sealed record StageTransitionsView(int Version, IReadOnlyDictionary<string, FlowRule> Rules, Stage[] Stages);
public sealed record StageDestination(string Key, string Label);

public sealed class StageTransitions(WorkService work, Access access, Product product)
{
    public const string Authorized = "Equipe autorizada";
    public const string Assigned = "Responsável da ordem";
    public const string Administrator = "Administrador da filial";
    public const string Stay = "permanecer";
    public static IReadOnlyList<string> Executors { get; } = [Authorized, Assigned, Administrator];
    public static IReadOnlyList<string> Conditions => FieldConditions.Choices;

    public async Task<StageTransitionsView> ReadAsync(CancellationToken ct)
    {
        access.RequireSettings(product.Slug, companyOnly: true);
        var settings = await work.CurrentSettingsAsync(ct);
        var rules = WorkService.ReadRules(settings);
        return new(settings?.Version ?? 1, rules, WorkflowStages.Layout(product, rules));
    }

    public async Task<string> SaveAsync(string? key, StageTransitionInput input, CancellationToken ct)
    {
        RequireEditor();
        var settings = await work.CurrentSettingsAsync(ct);
        if (input.Version != (settings?.Version ?? 1)) throw new ConcurrentEdit();
        var rules = WorkService.ReadRules(settings);
        var prepared = Prepare(key, input, rules);
        await PublishAsync(rules, settings, input.Version, ct);
        return prepared.Key;
    }

    public async Task SetActiveAsync(string key, bool active, int version, CancellationToken ct)
    {
        RequireEditor();
        var settings = await work.CurrentSettingsAsync(ct);
        if (version != (settings?.Version ?? 1)) throw new ConcurrentEdit();
        var rules = WorkService.ReadRules(settings);
        if (!rules.TryGetValue(key, out var rule) || rule.Custom is not { } extra) throw new MissingRecord();
        if (extra.Active == active) return;
        rules[key] = rule with { Custom = extra with { Active = active } };
        await PublishAsync(rules, settings, version, ct);
    }

    private Task PublishAsync(Dictionary<string, FlowRule> rules, WorkflowSettings? settings, int version, CancellationToken ct) =>
        work.ConfigureAsync(new(rules, settings?.DocumentTitle ?? product.CaseName, settings?.DocumentRevisionId), ct, version);

    private Stage Prepare(string? key, StageTransitionInput input, Dictionary<string, FlowRule> rules)
    {
        var creating = key is null;
        key ??= WorkflowStages.Prefix + Guid.NewGuid().ToString("N");
        var original = rules.GetValueOrDefault(key);
        var current = original ?? new FlowRule(null, [], false);
        var title = CompanyService.Text(input.Title, "Nome exibido", 100);
        if (creating || original?.Custom is not null)
        {
            var previous = original?.Custom;
            if (previous?.Active == false) throw new InvalidData("Restaure a etapa antes de editar.");
            var classification = input.Classification ?? previous?.Classification ?? WorkflowStages.Operations;
            if (previous is not null && previous.Classification != classification)
                throw new InvalidData("A classificação de acesso é definida na criação da etapa.");
            var after = input.After ?? previous?.After ?? "";
            var position = previous?.Position ?? rules.Values.Max(rule => rule.Custom?.Position).GetValueOrDefault() + 1;
            current = current with { Custom = new(after, position, classification, input.FieldWork, input.PhotoRequired, input.SignatureRequired) };
        }
        rules[key] = current with { Title = title };
        WorkflowStages.Validate(product, rules);
        var layout = WorkflowStages.Layout(product, rules);
        var stage = layout.FirstOrDefault(item => item.Key == key) ?? throw new MissingRecord();
        var required = input.Required?.Distinct(StringComparer.Ordinal).ToArray() ?? [];
        if (required.Except(stage.Fields.Where(field => !field.Required).Select(field => field.Key)).Any())
            throw new InvalidData("Selecione apenas os campos opcionais desta etapa.");
        rules[key] = rules[key] with { Required = required, Transition = Policy(stage, input) };
        foreach (var step in layout)
            if (rules.GetValueOrDefault(step.Key)?.Transition is { } policy) Check(layout, step, policy, rules);
        return stage;
    }

    public async Task<string> PreviewAsync(string? key, StageTransitionInput input, string? sample, CancellationToken ct)
    {
        RequireEditor();
        var rules = WorkService.ReadRules(await work.CurrentSettingsAsync(ct));
        var stage = Prepare(key, input, rules);
        var transition = rules[stage.Key].Transition!;
        var layout = WorkflowStages.Layout(product, rules);
        var position = Array.FindIndex(layout, item => item.Key == stage.Key);
        var target = NextIndex(layout, position, transition, FieldConditions.Example(stage, transition.Field, sample));
        if (target == position) return "Permanecer nesta etapa";
        if (target >= layout.Length) return "Concluir a ordem";
        return rules.GetValueOrDefault(layout[target].Key)?.Title is { Length: > 0 } title ? title : layout[target].Title;
    }

    public static IEnumerable<StageDestination> Options(IReadOnlyList<Stage> stages, Stage stage)
    {
        yield return new(Stay, "Permanecer nesta etapa");
        if (stage.AlternateDestination is string key && stages.FirstOrDefault(item => item.Key == key) is { } target) yield return new(key, target.Title);
    }

    internal static void Check(Stage[] stages, Stage stage, StageTransition transition, IReadOnlyDictionary<string, FlowRule> rules)
    {
        if (!Executors.Contains(transition.Executor)) throw new InvalidData("Selecione um responsável pela etapa.");
        if (transition.Destination is null) return;
        if (!Options(stages, stage).Any(item => item.Key == transition.Destination))
            throw new InvalidData("O destino selecionado não é permitido para esta etapa.");
        if (transition.Destination == Stay && transition.Condition == FieldConditions.Always)
            throw new InvalidData("Informe uma condição para manter a ordem nesta etapa.");
        FieldConditions.Validate(stage, transition.Condition, transition.Field, transition.Value);
        if (transition.Destination != Stay)
        {
            var source = Array.FindIndex(stages, item => item.Key == stage.Key);
            var target = Array.FindIndex(stages, item => item.Key == transition.Destination);
            if (target <= source) throw new InvalidData("Selecione um destino posterior à etapa de origem.");
            if (stages.Skip(source + 1).Take(target - source - 1).Any(skipped => WorkflowStages.IsCustom(skipped.Key) || rules.GetValueOrDefault(skipped.Key) is { } rule
                && (rule.Approval || rule.Required.Length > 0 || rule.Reviews?.Any(review => review.Active) == true
                    || rule.Fields?.Any(field => field.Active && field.Required) == true
                    || rule.Transition?.Executor is Assigned or Administrator)))
                throw new InvalidData("O destino pula uma etapa com exigências configuradas. Revise as duas etapas antes de publicar.");
        }
    }

    internal static int NextIndex(Stage[] stages, int step, StageTransition? transition, IReadOnlyDictionary<string, string> values)
    {
        if (transition?.Destination is not string target || !FieldConditions.Matches(stages[step], transition.Condition, transition.Field, transition.Value, values))
            return step + 1;
        if (target == Stay) return step;
        var index = Array.FindIndex(stages, stage => stage.Key == target);
        if (index <= step || stages[step].AlternateDestination != target)
            throw new InvalidData("O destino desta versão do fluxo não está disponível para a etapa.");
        return index;
    }

    private static StageTransition Policy(Stage stage, StageTransitionInput input)
    {
        if (input.Executor is null || !Executors.Contains(input.Executor)) throw new InvalidData("Selecione um responsável pela etapa.");
        if (string.IsNullOrWhiteSpace(input.Destination)) return new(input.Executor, null, FieldConditions.Always, null, null);
        if (input.Destination != Stay && stage.AlternateDestination != input.Destination) throw new InvalidData("O destino selecionado não é permitido para esta etapa.");
        if (input.Destination == Stay && input.Condition == FieldConditions.Always) throw new InvalidData("Informe uma condição para manter a ordem nesta etapa.");
        var (field, value) = FieldConditions.Validate(stage, input.Condition, input.Field, input.Value);
        return new(input.Executor, input.Destination, input.Condition!, field, value);
    }

    public bool MayEdit => access.CanManageSettings(product.Slug, companyOnly: true);

    public void RequireEditor()
    {
        if (!MayEdit) throw new AccessDenied();
    }
}
