using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityChecklistFormModel(SecurityChecklists checklists, SecurityOperations security) : SecurityRecordForm
{
    [BindProperty] public SecurityChecklistEditorInput Input { get; set; } = new();
    public SecurityChecklistRow? Detail { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { } row)
        {
            if (!row.Template.Active) return RedirectToPage("/SecurityChecklists", new { id });
            var spec = row.Spec;
            Input = new()
            {
                Name = row.Template.Name, SystemKind = row.Template.SystemKind, Version = row.Template.Version,
                Description = spec.Description, RequirePhoto = spec.RequirePhoto, RequireSignature = spec.RequireSignature,
                Items = spec.Items.Select(item => new SecurityChecklistEditorItem
                {
                    Question = item.Question, Kind = item.Kind, Required = item.Required, Options = string.Join('\n', item.Options ?? [])
                }).ToList()
            };
        }
        else Input.Items.Add(new() { Required = true });
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        var items = Input.Items.Count == 0 ? null : Input.Items.Select(item => new SecurityChecklistItem(item.Question ?? "", item.Kind,
            item.Required, item.Options?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))).ToArray();
        var data = new SecurityChecklistInput(Input.Name, Input.SystemKind, Input.Questions, Input.RequirePhoto, Input.RequireSignature,
            Input.Version, Input.Description, items);
        if (Input.Items.Count == 0) Input.Items.Add(new() { Required = true });
        return await PersistAsync(() => checklists.SaveAsync(id, data, ct), "/SecurityChecklists", "Modelo de checklist salvo.");
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        security.Require(admin: true);
        if (id.HasValue) Detail = await checklists.GetAsync(id.Value, null, ct);
    }
}

public sealed class SecurityChecklistEditorInput
{
    public string Name { get; set; } = "";
    public string SystemKind { get; set; } = "";
    public string? Description { get; set; }
    public bool RequirePhoto { get; set; }
    public bool RequireSignature { get; set; }
    public int Version { get; set; }
    public string? Questions { get; set; }
    public List<SecurityChecklistEditorItem> Items { get; set; } = [];
}

public sealed class SecurityChecklistEditorItem
{
    public string? Question { get; set; }
    public string Kind { get; set; } = "answer";
    public bool Required { get; set; }
    public string? Options { get; set; }
}

public sealed record SecurityChecklistEditorRow(SecurityChecklistEditorItem Item, int? Index)
{
    public string? Name(string field) => Index is int index ? $"Input.Items[{index}].{field}" : null;
}
