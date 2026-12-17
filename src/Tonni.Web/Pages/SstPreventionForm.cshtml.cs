using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPreventionFormModel(SstPrevention service, SstErgonomics ergonomics) : SstPreventionPage(service)
{
    [BindProperty] public SstPreventionInput Input { get; set; } = new();
    [BindProperty] public IFormFile? Evidence { get; set; }
    [BindProperty] public IFormFile? Cover { get; set; }
    public SstPreventionRow? Detail { get; private set; }
    public IReadOnlyList<SstChoice> Sources { get; private set; } = [];
    public IReadOnlyList<SstChoice> Matrices { get; private set; } = [];
    public IReadOnlyList<SstChoice> Assignees { get; private set; } = [];
    public IReadOnlyList<DocumentOption> Templates { get; private set; } = [];
    public IReadOnlyList<SstProgramProfessional> Professionals { get; private set; } = [];
    public SstProgramScopeChoices ProgramScopes { get; private set; } = new([], [], []);
    public bool FixedProgramScope => Detail is not null || Source.HasValue || Group.HasValue || ExternalEnvironment.HasValue;
    public bool FixedProgramSite => FixedProgramScope || Site.HasValue;
    private string OriginResource { get; set; } = SstPrevention.Risks;
    public string FormAddress => Detail is { } row ? Link($"/{row.Id:D}/editar") : Link("/novo");
    public string Back
    {
        get
        {
            if (Detail is { } row) return Link($"/{row.Id:D}");
            if (Source is Guid origin) return $"{Request.PathBase}/{(IsAction ? OriginResource : SstStructure.Groups)}/{origin:D}";
            if (Resource != SstPrevention.Programs) return Link();
            if (ExternalEnvironment is Guid external) return $"{Request.PathBase}/ambientes-externos/{external:D}";
            if (Group is Guid group) return $"{Request.PathBase}/ghe/{group:D}";
            return Site is Guid site ? $"{Request.PathBase}/empregadores/{site:D}" : Link();
        }
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] string recurso, [FromRoute] Guid? id, [FromQuery] Guid? avaliacao, CancellationToken ct)
    {
        await LoadAsync(recurso, id, ct);
        if (Detail?.Active == false) return LocalRedirect(Back);
        if (recurso != SstPrevention.Programs && Source.HasValue && Detail is null && !Sources.Any(row => row.Id == Source)) throw new MissingRecord();
        Input = (Detail?.Form ?? new() { Source = Source ?? (IsAction ? null : Group), Assignee = Assignees.Count == 1 ? Assignees[0].Id : null,
            IncludeActions = true, Category = IsAction ? "Normal" : null, State = IsAction ? "Aberto" : null }) with { Operation = Guid.NewGuid() };
        if (recurso == SstPrevention.Programs)
        {
            if (Detail is null)
            {
                var choice = ProgramLink();
                Input = Input with { Site = choice.Site, Source = choice.Group, ExternalEnvironment = choice.External };
            }
            var options = Input.Program ?? new();
            Input = Input with { Program = options with { EnvironmentColor = options.EnvironmentColor ?? SstPrevention.DefaultProgramEnvironmentColor,
                ActionColor = options.ActionColor ?? SstPrevention.DefaultProgramActionColor } };
        }
        if (id is null && IsAction && avaliacao is Guid assessment && Source is Guid risk)
        {
            var suggestion = await ergonomics.ActionSuggestionAsync(assessment, risk, ct);
            Input = Input with { Name = suggestion.Hazard, Control = suggestion.Measure };
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(recurso, id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do formulário.");
            if (id is null && recurso == SstPrevention.Programs && FixedProgramSite)
            {
                var choice = ProgramLink();
                if (Input.Site.HasValue && choice.Site != Input.Site
                    || FixedProgramScope && (choice.Group != Input.Source || choice.External != Input.ExternalEnvironment))
                    throw new Tonni.Application.InvalidData("O recorte de origem não pode ser trocado neste acesso.");
                Input = Input with { Site = choice.Site };
            }
            else if (id is null && Source.HasValue && Source != Input.Source)
                throw new Tonni.Application.InvalidData("O registro de origem não pode ser trocado neste acesso.");
            await using var artwork = Cover?.OpenReadStream();
            var saved = await Prevention.SaveAsync(recurso, id, Input,
                Cover is { } image && artwork is not null ? new Upload(image.FileName, artwork, image.Length) : null, ct);
            if (IsAction && Evidence is { FileName.Length: > 0 } upload)
            {
                await using var content = upload.OpenReadStream();
                await Prevention.AddEvidenceAsync(saved, Input.Operation, new Upload(upload.FileName, content, upload.Length), ct);
            }
            TempData["RegistroSalvo"] = "Registro salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(string resource, Guid? id, CancellationToken ct)
    {
        SetResource(resource);
        if (!MayMaintain) throw new AccessDenied();
        if (id is Guid current) Detail = await Prevention.ReadAsync(resource, current, ct);
        if (resource != SstPrevention.Programs) Sources = await Prevention.SourcesAsync(resource, Detail?.Form.Source, ct);
        if (IsRisk) Matrices = await Prevention.RiskMatrixChoicesAsync(Detail?.Form.MatrixRevision, ct);
        if (IsAction)
        {
            Assignees = await Prevention.AssigneesAsync(ct);
            if (Detail is null && Source is Guid origin) OriginResource = await Prevention.SourceResourceAsync(origin, ct);
        }
        if (resource == SstPrevention.Programs)
        {
            var settings = Detail?.Form.Program;
            ProgramScopes = await Prevention.ProgramScopeChoicesAsync(Detail?.EstablishmentId, Detail?.GroupId, Detail?.Form.ExternalEnvironment, ct);
            Templates = await Prevention.ProgramTemplatesAsync(settings?.Template, ct);
            Professionals = await Prevention.ProgramProfessionalsAsync(settings?.Professional, ct);
        }
    }

    private (Guid? Site, Guid? Group, Guid? External) ProgramLink()
    {
        var group = Source ?? Group;
        if (group.HasValue && ExternalEnvironment.HasValue) throw new MissingRecord();
        var chosen = group.HasValue ? ProgramScopes.Groups.FirstOrDefault(row => row.Id == group)
            : ExternalEnvironment.HasValue ? ProgramScopes.ExternalEnvironments.FirstOrDefault(row => row.Id == ExternalEnvironment) : null;
        if ((group.HasValue || ExternalEnvironment.HasValue) && (chosen is null || Site.HasValue && chosen.Establishment != Site))
            throw new MissingRecord();
        var site = Site ?? chosen?.Establishment;
        if (site.HasValue && !ProgramScopes.Sites.Any(row => row.Id == site)) throw new MissingRecord();
        return (site, group, ExternalEnvironment);
    }
}
