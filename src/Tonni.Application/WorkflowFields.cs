using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkflowField(Guid Id, string Name, string Kind, string[] Options, bool Required, string Condition,
    string? Field, string? Value, bool Active = true)
{
    public string Key => "personalizado_" + Id.ToString("N");
}

public sealed record WorkflowFieldInput(string? Name, string? Stage, string? Kind, string? Choices, bool Required,
    string? Condition, string? Field, string? Value, int Version = 1);
public sealed record WorkflowFieldRow(string Stage, WorkflowField Definition, string? StageTitle = null, string? ConditionField = null);
public sealed record WorkflowFieldsView(int Version, int Selected, int[] Versions, WorkflowFieldRow[] Fields, WorkflowFieldRow[]? Comparison);

public sealed class WorkflowFields(WorkService work, Access access, Product product)
{
    public static IReadOnlyDictionary<string, string> Kinds { get; } = new Dictionary<string, string>
    {
        ["text"] = "Texto", ["decimal"] = "Número", ["select"] = "Seleção", ["date"] = "Data", ["file"] = "Arquivo"
    };
    public static IReadOnlyList<string> Conditions => FieldConditions.Choices;

    public async Task<WorkflowFieldsView> ReadAsync(int? selected, int? comparison, CancellationToken ct)
    {
        access.RequireSettings(product.Slug, companyOnly: true);
        var versions = await work.WorkflowVersionsAsync(ct);
        var current = versions.FirstOrDefault()?.Version ?? 1;
        WorkflowFieldRow[] At(int version) => version == 1 ? [] : Rows(versions.SingleOrDefault(item => item.Version == version) ?? throw new MissingRecord());
        return new(current, selected ?? current, [.. versions.Select(item => item.Version), 1], At(selected ?? current),
            comparison is int other ? At(other) : null);
    }

    public async Task<WorkflowFieldRow> PreviewAsync(WorkflowFieldInput input, CancellationToken ct)
    {
        RequireEditor();
        return Prepare(input, Guid.Empty, await work.CurrentStagesAsync(ct));
    }

    public async Task<Guid> SaveAsync(Guid? id, WorkflowFieldInput input, CancellationToken ct)
    {
        RequireEditor();
        var settings = await CurrentAsync(input.Version, ct);
        var rows = Rows(settings).ToList();
        var original = id is Guid key ? rows.SingleOrDefault(item => item.Definition.Id == key) ?? throw new MissingRecord() : null;
        if (original?.Definition.Active == false) throw new InvalidData("Restaure o campo antes de editar.");
        var entry = Prepare(input, id ?? Guid.NewGuid(), WorkflowStages.Layout(product, WorkService.ReadRules(settings)));
        if (original is not null) rows.Remove(original);
        rows.Add(entry);
        await PublishAsync(settings, rows, input.Version, ct);
        return entry.Definition.Id;
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        RequireEditor();
        var settings = await CurrentAsync(version, ct);
        var rows = Rows(settings);
        var index = Array.FindIndex(rows, item => item.Definition.Id == id);
        if (index < 0) throw new MissingRecord();
        var original = rows[index];
        if (original.Definition.Active == active) return;
        rows[index] = original with { Definition = original.Definition with { Active = active } };
        await PublishAsync(settings, rows, version, ct);
    }

    private Task PublishAsync(WorkflowSettings? settings, IReadOnlyCollection<WorkflowFieldRow> rows, int version, CancellationToken ct)
    {
        var rules = WorkService.ReadRules(settings);
        foreach (var stage in WorkflowStages.Layout(product, rules, includeArchived: true))
        {
            var fields = rows.Where(item => item.Stage == stage.Key).Select(item => item.Definition).ToArray();
            if (rules.TryGetValue(stage.Key, out var previous) || fields.Length > 0)
                rules[stage.Key] = (previous ?? new FlowRule(null, [], false)) with { Fields = fields };
        }
        return work.ConfigureAsync(new(rules, settings?.DocumentTitle ?? product.CaseName, settings?.DocumentRevisionId), ct, version);
    }

    private static WorkflowFieldRow Prepare(WorkflowFieldInput input, Guid id, Stage[] stages)
    {
        var stage = stages.FirstOrDefault(item => item.Key == input.Stage) ?? throw new InvalidData("Selecione um formulário do segmento.");
        if (input.Kind is null || !Kinds.ContainsKey(input.Kind)) throw new InvalidData("Selecione um tipo de campo.");
        var choices = input.Kind == "select" ? (input.Choices ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
        var condition = input.Required ? input.Condition ?? FieldConditions.Always : FieldConditions.Always;
        var (field, value) = FieldConditions.Validate(stage, condition, input.Field, input.Value);
        var definition = new WorkflowField(id, CompanyService.Text(input.Name, "Nome do campo", 100), input.Kind, choices, input.Required, condition, field, value);
        Check(stage, [definition]);
        return new(stage.Key, definition, stage.Title, stage.Fields.FirstOrDefault(item => item.Key == field)?.Label);
    }

    internal static void Check(Stage stage, WorkflowField[] fields)
    {
        if (fields.Length > 40 || fields.Count(item => item.Active) > 15) throw new InvalidData("O formulário permite até 15 campos personalizados ativos e 40 no total.");
        var names = stage.Fields.Select(item => item.Label).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            if (!Kinds.ContainsKey(field.Kind) || field.Name != CompanyService.Text(field.Name, "Nome do campo", 100)
                || (field.Active && !names.Add(field.Name))) throw new InvalidData("Use um nome de campo diferente dos demais no formulário.");
            if (field.Options is null || (field.Kind == "select" ? field.Options.Length is < 2 or > 30 : field.Options.Length != 0)
                || field.Options.Distinct(StringComparer.OrdinalIgnoreCase).Count() != field.Options.Length
                || field.Options.Any(option => option != CompanyService.Text(option, "Opção de seleção", 80)))
                throw new InvalidData("Informe entre 2 e 30 opções diferentes, uma por linha, para campos de seleção.");
            var (key, value) = FieldConditions.Validate(stage, field.Condition, field.Field, field.Value);
            if (key != field.Field || value != field.Value || !field.Required && key is not null)
                throw new InvalidData("Confira a condição de obrigatoriedade.");
        }
    }

    public static Field Descriptor(Stage stage, WorkflowField field)
    {
        var source = stage.Fields.FirstOrDefault(item => item.Key == field.Field);
        var requirement = field.Required && source is not null ? new FieldRequirement(field.Condition, source.Key, source.Label, field.Value) : null;
        return new(field.Key, field.Name, field.Kind, field.Required && requirement is null, field.Options, requirement);
    }

    public static bool RequiresManualEntry(Stage stage, IReadOnlyDictionary<string, string?> prefilled)
    {
        foreach (var field in stage.Fields.Where(item => item.Key.StartsWith("personalizado_", StringComparison.Ordinal)))
        {
            if (!string.IsNullOrWhiteSpace(prefilled.GetValueOrDefault(field.Key))) continue;
            if (field.Required) return true;
            if (field.Requirement is { } requirement && FieldConditions.Matches(stage, requirement.Condition, requirement.Field,
                requirement.Value, FieldConditions.Example(stage, requirement.Field, prefilled.GetValueOrDefault(requirement.Field)))) return true;
        }
        return false;
    }

    private WorkflowFieldRow[] Rows(WorkflowSettings? settings)
    {
        var rules = WorkService.ReadRules(settings);
        return WorkflowStages.Layout(product, rules, includeArchived: true)
            .SelectMany(stage => (rules.GetValueOrDefault(stage.Key)?.Fields ?? []).Select(field => new WorkflowFieldRow(stage.Key, field,
                stage.Title, stage.Fields.FirstOrDefault(item => item.Key == field.Field)?.Label)))
            .OrderBy(item => item.Stage, StringComparer.Ordinal).ThenBy(item => item.Definition.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private async Task<WorkflowSettings?> CurrentAsync(int version, CancellationToken ct)
    {
        var settings = await work.CurrentSettingsAsync(ct);
        if ((settings?.Version ?? 1) != version) throw new ConcurrentEdit();
        return settings;
    }

    public bool MayEdit => access.CanManageSettings(product.Slug, companyOnly: true);

    public void RequireEditor()
    {
        if (!MayEdit) throw new AccessDenied();
    }
}
