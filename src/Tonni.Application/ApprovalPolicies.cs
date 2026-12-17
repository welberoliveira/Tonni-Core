using Tonni.Modules;

namespace Tonni.Application;

public sealed record ApprovalRule(Guid Id, string Name, string Stage, string Approver, string Condition, string? Field, string? Value,
    DateOnly? Starts, bool Active = true);
public sealed record ApprovalInput(string? Name, string? Stage, string? Approver, string? Condition, string? Field, string? Value, DateOnly? Starts, int Version = 1);
public sealed record ApprovalRulesView(int Version, IReadOnlyList<ApprovalRule> Rules);

public sealed class ApprovalPolicies(WorkService work, Access access, Product product)
{
    public const string BranchAdministrator = "Administrador da filial";
    public const string HeadquartersAdministrator = "Administrador com acesso à matriz";
    public const string Always = FieldConditions.Always;
    public const string Filled = FieldConditions.Filled;
    public const string EqualsValue = FieldConditions.EqualsValue;
    public static IReadOnlyList<string> Approvers { get; } = [BranchAdministrator, HeadquartersAdministrator];
    public static IReadOnlyList<string> Conditions => FieldConditions.Choices;

    public async Task<ApprovalRulesView> ReadAsync(CancellationToken ct)
    {
        access.RequireSettings(product.Slug, companyOnly: true);
        var settings = await work.CurrentSettingsAsync(ct);
        return new(settings?.Version ?? 1, WorkService.ReadRules(settings).Values.SelectMany(rule => rule.Reviews ?? [])
            .OrderBy(rule => rule.Name).ThenBy(rule => rule.Id).ToArray());
    }

    public async Task<Guid> SaveAsync(Guid? id, ApprovalInput input, CancellationToken ct)
    {
        RequireEditor();
        var settings = await work.CurrentSettingsAsync(ct);
        if (input.Version != (settings?.Version ?? 1)) throw new ConcurrentEdit();
        var rules = WorkService.ReadRules(settings);
        var all = rules.Values.SelectMany(rule => rule.Reviews ?? []).ToList();
        var prior = id.HasValue ? all.SingleOrDefault(rule => rule.Id == id) ?? throw new MissingRecord() : null;
        if (prior?.Active == false) throw new InvalidData("Restaure a regra antes de editar.");
        var stage = WorkflowStages.Layout(product, rules).FirstOrDefault(item => item.Key == input.Stage)
            ?? throw new InvalidData("Selecione uma etapa do segmento.");
        var saved = Validate(input, stage, prior?.Id ?? Guid.NewGuid());
        if (all.Any(rule => rule.Id != saved.Id && rule.Name.Equals(saved.Name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidData("Já existe uma regra com este nome.");
        if (prior is not null) all.Remove(prior);
        all.Add(saved);
        await PublishAsync(settings, rules, all, input.Version, ct);
        return saved.Id;
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        RequireEditor();
        var settings = await work.CurrentSettingsAsync(ct);
        if (version != (settings?.Version ?? 1)) throw new ConcurrentEdit();
        var rules = WorkService.ReadRules(settings);
        var all = rules.Values.SelectMany(rule => rule.Reviews ?? []).ToList();
        var index = all.FindIndex(rule => rule.Id == id);
        if (index < 0) throw new MissingRecord();
        if (all[index].Active == active) return;
        all[index] = all[index] with { Active = active };
        await PublishAsync(settings, rules, all, version, ct);
    }

    public async Task<bool> PreviewAsync(ApprovalInput input, DateOnly day, string? sample, CancellationToken ct)
    {
        RequireEditor();
        var stage = (await work.CurrentStagesAsync(ct)).FirstOrDefault(item => item.Key == input.Stage)
            ?? throw new InvalidData("Selecione uma etapa do segmento.");
        var rule = Validate(input, stage, Guid.Empty);
        return AppliesOn(rule, stage, day, FieldConditions.Example(stage, rule.Field, sample));
    }

    public static bool Applies(ApprovalRule rule, Stage stage, DateTimeOffset created, IReadOnlyDictionary<string, string> values) =>
        AppliesOn(rule, stage, DateOnly.FromDateTime(created.ToOffset(TimeSpan.FromHours(-3)).DateTime), values);

    private static bool AppliesOn(ApprovalRule rule, Stage stage, DateOnly day, IReadOnlyDictionary<string, string> values)
    {
        if (!rule.Active || rule.Starts is DateOnly start && day < start) return false;
        return FieldConditions.Matches(stage, rule.Condition, rule.Field, rule.Value, values);
    }

    private static ApprovalRule Validate(ApprovalInput input, Stage stage, Guid id)
    {
        var name = CompanyService.Text(input.Name, "Nome da regra", 120);
        if (input.Approver is null || !Approvers.Contains(input.Approver)) throw new InvalidData("Selecione um aprovador.");
        var (field, value) = FieldConditions.Validate(stage, input.Condition, input.Field, input.Value);
        return new(id, name, stage.Key, input.Approver, input.Condition!, field, value, input.Starts);
    }

    private Task PublishAsync(WorkflowSettings? settings, Dictionary<string, FlowRule> rules, List<ApprovalRule> all, int version, CancellationToken ct)
    {
        foreach (var stage in WorkflowStages.Layout(product, rules, includeArchived: true))
        {
            var assigned = all.Where(rule => rule.Stage == stage.Key).ToArray();
            var existing = rules.GetValueOrDefault(stage.Key);
            if (existing is not null || assigned.Length > 0)
                rules[stage.Key] = (existing ?? new FlowRule(null, [], false)) with { Reviews = assigned };
        }
        return work.ConfigureAsync(new ConfigInput(rules, settings?.DocumentTitle ?? product.CaseName, settings?.DocumentRevisionId), ct, version);
    }

    public bool MayEdit => access.CanManageSettings(product.Slug, companyOnly: true);

    public void RequireEditor()
    {
        if (!MayEdit) throw new AccessDenied();
    }
}
