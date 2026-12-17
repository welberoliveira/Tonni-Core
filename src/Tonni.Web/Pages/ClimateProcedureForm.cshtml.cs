using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateProcedureSectionFields
{
    public string? Title { get; set; }
    public string? Steps { get; set; }
}

public sealed class ClimateProcedureFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public int Version { get; set; }
    public string? Name { get; set; }
    public string? Service { get; set; }
    public string? Kind { get; set; }
    public string? Source { get; set; }
    public string? Instructions { get; set; }
    public bool RequirePhoto { get; set; }
    public List<ClimateProcedureSectionFields> Sections { get; set; } = [];
}

public sealed class ClimateProcedureFormModel(ClimateProcedures service) : RecordForm
{
    [BindProperty] public ClimateProcedureFields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public string Back => Id.HasValue ? $"{Request.PathBase}/procedimentos/{Id:D}" : $"{Request.PathBase}/procedimentos";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require(true);
        Id = id;
        if (id is Guid key)
        {
            var row = await service.GetAsync(key, null, ct);
            if (!row.Template.Active) return LocalRedirect(Back);
            var spec = ClimateProcedureSpec.Read(row.Revision);
            Input = new() { Version = row.Template.Version, Name = spec.Name, Service = spec.Service, Kind = spec.Kind,
                Source = spec.Source, Instructions = spec.Instructions, RequirePhoto = spec.RequirePhoto,
                Sections = spec.Sections.Select(section => new ClimateProcedureSectionFields { Title = section.Title, Steps = string.Join('\n', section.Steps) }).ToList() };
        }
        else Input.Sections.Add(new());
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do procedimento.");
            var sections = Input.Sections.Select(section => new ClimateProcedureSection(section.Title ?? "", (section.Steps ?? "").Split('\n'))).ToArray();
            var saved = await service.SaveAsync(id, new(Input.Operation, Input.Version, Input.Name ?? "", Input.Service ?? "", Input.Kind ?? "",
                Input.Source, Input.Instructions, sections, Input.RequirePhoto), ct);
            return Saved("/ClimateProcedures", saved, "Procedimento salvo.");
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
