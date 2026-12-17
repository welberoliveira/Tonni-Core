using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record CustomStage(string After, int Position, string Classification, bool FieldWork, bool PhotoRequired,
    bool SignatureRequired, bool Active = true);
public sealed record WorkflowStep(string Key, string Title, bool Accessible);

public static class WorkflowStages
{
    public const string Operations = "Operacional";
    public const string Financial = "Financeira";
    public const string Clinical = "Clínica";
    public const string Prefix = "extra-";
    public static IReadOnlyList<Field> DefaultFields { get; } = [new("resultado", "Resultado"), new("observacoes", "Observações", "textarea", false)];

    public static IReadOnlyList<string> Classifications(Product product) => product.Slug == "sst" ? [Operations, Financial, Clinical] : [Operations, Financial];

    public static Stage[] Layout(Product product, IReadOnlyDictionary<string, FlowRule> rules, bool includeArchived = false)
    {
        var additions = rules.Where(pair => pair.Value.Custom is { } extra && (includeArchived || extra.Active))
            .ToLookup(pair => pair.Value.Custom!.After, StringComparer.Ordinal);
        return product.Stages.SelectMany(stage => new[] { stage }.Concat(additions[stage.Key].OrderBy(pair => pair.Value.Custom!.Position)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => Descriptor(pair.Key, pair.Value)))).ToArray();
    }

    public static bool IsCustom(string key) => key.StartsWith(Prefix, StringComparison.Ordinal);

    internal static void Validate(Product product, IReadOnlyDictionary<string, FlowRule> rules)
    {
        var custom = rules.Where(pair => pair.Value.Custom is not null).ToArray();
        var names = product.Stages.Select(stage => rules.GetValueOrDefault(stage.Key)?.Title is { Length: > 0 } title ? title : stage.Title)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var positions = new HashSet<int>();
        foreach (var (key, rule) in custom)
        {
            var selected = rule.Custom!;
            if (!IsCustom(key) || !Guid.TryParseExact(key[Prefix.Length..], "N", out var id) || id == Guid.Empty
                || product.StageOf(selected.After) is null || selected.Position < 1 || !positions.Add(selected.Position))
                throw new InvalidData("Selecione uma etapa do segmento como ponto de inserção.");
            if (!Classifications(product).Contains(selected.Classification)
                || (selected.FieldWork && selected.Classification != Operations)
                || (!selected.FieldWork && (selected.PhotoRequired || selected.SignatureRequired)))
                throw new InvalidData("Somente etapas operacionais de campo podem usar a fila offline, fotos e assinatura.");
            var title = CompanyService.Text(rule.Title, "Nome exibido", 100);
            if (selected.Active && !names.Add(title)) throw new InvalidData("Já existe uma etapa com este nome no fluxo.");
        }
    }

    private static Stage Descriptor(string key, FlowRule rule)
    {
        var extra = rule.Custom!;
        return new(key, rule.Title!, [.. DefaultFields],
            extra.FieldWork, extra.Classification == Clinical, extra.PhotoRequired, extra.SignatureRequired, Financial: extra.Classification == Financial);
    }
}

public sealed partial class WorkService
{
    private IReadOnlyDictionary<int, Stage[]>? cachedLayouts;

    public async Task<Stage[]> CurrentStagesAsync(CancellationToken ct, bool includeArchived = false)
    {
        var rules = ReadRules(await CurrentSettingsAsync(ct));
        return WorkflowStages.Layout(product, rules, includeArchived).Select(stage => rules.GetValueOrDefault(stage.Key)?.Title is { Length: > 0 } title
            ? stage with { Title = title } : stage).ToArray();
    }

    private async Task<IReadOnlyDictionary<int, Stage[]>> LayoutsAsync(CancellationToken ct)
    {
        if (cachedLayouts is not null) return cachedLayouts;
        var versions = await db.Workflows.AsNoTracking().Where(item => item.CompanyId == access.CompanyId).ToListAsync(ct);
        var layouts = versions.ToDictionary(item => item.Version, item => WorkflowStages.Layout(product, ReadRules(item)));
        layouts.TryAdd(1, product.Stages);
        return cachedLayouts = layouts;
    }

    private static Expression<Func<WorkOrder, bool>> AtStages(IReadOnlyDictionary<int, Stage[]> layouts, Func<Stage, bool> predicate)
    {
        var matching = layouts.SelectMany(entry => entry.Value.Select((stage, step) => (stage, step, version: entry.Key)))
            .Where(item => predicate(item.stage)).GroupBy(item => item.step);
        Expression<Func<WorkOrder, bool>> filter = _ => false;
        foreach (var positions in matching)
        {
            var position = positions.Key;
            var versions = positions.Select(item => item.version).ToArray();
            Expression<Func<WorkOrder, bool>> clause = order => order.Step == position && versions.Contains(order.WorkflowVersion);
            filter = Expression.Lambda<Func<WorkOrder, bool>>(Expression.OrElse(filter.Body, Expression.Invoke(clause, filter.Parameters[0])), filter.Parameters);
        }
        return filter;
    }

    public async Task<Stage> FindStageAsync(string key, CancellationToken ct)
    {
        var stage = product.StageOf(key) ?? (await LayoutsAsync(ct)).OrderByDescending(pair => pair.Key)
            .SelectMany(pair => pair.Value).FirstOrDefault(item => item.Key == key) ?? throw new MissingRecord();
        RequireStage(stage);
        return stage;
    }
}
