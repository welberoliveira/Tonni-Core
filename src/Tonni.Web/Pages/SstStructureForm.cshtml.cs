using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ValidateRecordFormContext]
public sealed class SstStructureFormModel(SstStructure service, CatalogService catalog, Access access) : SstStructurePage(service)
{
    [BindProperty] public SstStructureInput Input { get; set; } = new();
    public SstStructureRow? Detail { get; private set; }
    public CatalogRow? Legacy { get; private set; }
    public IReadOnlyList<SstChoice> Parents { get; private set; } = [];
    public IReadOnlyList<SstChoice> RoleChoices { get; private set; } = [];
    public IReadOnlyList<SstChoice> WorkerChoices { get; private set; } = [];
    public IReadOnlyList<SstChoice> ThirdPartyChoices { get; private set; } = [];
    public IReadOnlyList<SstChoice> ExternalEnvironmentChoices { get; private set; } = [];
    public bool MayOpenClients => access.Unit.Can(Tonni.Modules.Permission.Clients);
    public bool MayConfigureLookupCpf => access.Unit.Administrator;
    public bool Linking => Request.Path.Value?.TrimEnd('/').EndsWith("/vincular", StringComparison.OrdinalIgnoreCase) == true;
    public string FormAddress => Detail is { } row ? Link($"/{row.Id:D}/editar") : Legacy is { } old ? Link($"/{old.Id:D}/vincular") : Link("/novo");
    public string Back => Detail is { } row ? Link($"/{row.Id:D}") :
        Legacy is { } old ? $"{Request.PathBase}/cadastros?id={old.Id:D}" :
        HasDirectory && ReturnToDirectory || Resource == SstStructure.Workers && WorkerRole.HasValue || Resource == SstStructure.ThirdParties
            ? Link(returnToDirectory: false) :
        Parent is Guid parent ? Resource == SstStructure.Establishments ? $"{Request.PathBase}/clientes?id={parent:D}" :
        $"{Request.PathBase}/empregadores/{parent:D}" : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct)
    {
        SetResource(recurso);
        if (id is null && WorkerRole is Guid role && Resource == SstStructure.Workers)
        {
            var option = await Structure.WorkerRoleOptionAsync(role, Parent, ct);
            Parent ??= option.Establishment;
        }
        await LoadSourceAsync(id, ct);
        if (Detail?.Active == false || Legacy?.Active == false) return LocalRedirect(Back);
        Input = Detail?.Form ?? (Legacy is { } old ? new() { Parent = Parent, Code = old.Code, Name = old.Name, Version = old.Version }
            : new() { Parent = Parent, Role = Resource == SstStructure.Workers ? WorkerRole : null,
                Supervisor = Resource == SstStructure.Workers ? Supervisors : null,
                ThirdPartyId = Resource == SstStructure.Workers ? ThirdParty : null,
                Employment = Resource == SstStructure.Workers && ThirdParty.HasValue ? SstStructure.ThirdPartyEmployment : null });
        await LoadOptionsAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct)
    {
        SetResource(recurso);
        await LoadSourceAsync(id, ct);
        await LoadOptionsAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do cadastro.");
            var record = await Structure.SaveAsync(recurso, id, Input, ct, Linking);
            TempData["RegistroSalvo"] = Linking ? "Trabalhador vinculado." : "Cadastro salvo.";
            return LocalRedirect(Link($"/{record:D}", returnToDirectory: false));
        }
        catch (Tonni.Application.InvalidData error) { ClearLookupCpf(); return FormError(error.Message); }
        catch (ConcurrentEdit error) { ClearLookupCpf(); return FormError(error.Message, 409); }
    }

    private void ClearLookupCpf()
    {
        Input = Input with { LookupCpf = null };
        ModelState.Remove("Input.LookupCpf");
    }

    private async Task LoadSourceAsync(Guid? id, CancellationToken ct)
    {
        if (!id.HasValue) return;
        if (Linking)
        {
            if (Resource != SstStructure.Workers || await Structure.ProfileAsync(id.Value, ct)) throw new MissingRecord();
            Legacy = await catalog.GetAsync(id.Value, ct);
        }
        else Detail = await Structure.GetAsync(Resource, id.Value, ct);
    }

    private async Task LoadOptionsAsync(CancellationToken ct)
    {
        Parents = await Structure.OptionsAsync(Resource, ct);
        if (Resource is SstStructure.Workers or SstStructure.Groups) RoleChoices = await Structure.RoleChoicesAsync(
            Resource == SstStructure.Groups ? Detail?.Id : null, ct);
        if (Resource == SstStructure.Workers) ThirdPartyChoices = await Structure.ThirdPartyOptionsAsync(null, false, ct);
        if (Resource == SstStructure.Groups)
        {
            WorkerChoices = await Structure.WorkerChoicesAsync(Detail?.Id, ct);
            ExternalEnvironmentChoices = await Structure.ExternalEnvironmentChoicesAsync(null, ct);
        }
    }
}
