using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class SstTrainingCatalogPage(SstTrainings service) : RecordForm
{
    protected SstTrainings Training { get; } = service;
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Site { get; set; }
    public string BasePath => $"{Request.PathBase}/treinamentos";
    public bool Administrator => Training.Administrator;
    public string Link(string suffix = "", string? handler = null) => QueryHelpers.AddQueryString($"{BasePath}/catalogo{suffix}",
        new Dictionary<string, string?> { ["pai"] = Site?.ToString("D"), ["arquivados"] = Archived ? "true" : null, ["handler"] = handler });
    protected static bool IsCourse(string resource) => resource.Equals("modelos", StringComparison.OrdinalIgnoreCase);
}

public sealed class SstTrainingCatalogModel(SstTrainings service, SstStructure structure) : SstTrainingCatalogPage(service)
{
    public IReadOnlyList<SstTrainingGroup> Groups { get; private set; } = [];
    public IReadOnlyList<SstTrainingCourse> Courses { get; private set; } = [];
    public IReadOnlyList<SstChoice> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Roles { get; private set; } = [];
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Training.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do catálogo.");
        await LoadAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync(string resource, Guid id, int version, bool active, CancellationToken ct)
    {
        Training.RequireAdmin();
        try
        {
            if (!ModelState.IsValid || resource is not ("grupos" or "modelos")) throw new Tonni.Application.InvalidData("Confira o item do catálogo.");
            await Training.SetCatalogActiveAsync(id, IsCourse(resource), version, active, ct);
            TempData["RegistroSalvo"] = active ? "Item restaurado." : "Item arquivado.";
            return LocalRedirect(Link());
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Sites = await structure.OptionsAsync(SstStructure.Groups, ct);
        Roles = await structure.RoleChoicesAsync(null, ct);
        Groups = await Training.GroupsAsync(Site, Archived, ct);
        Courses = await Training.CoursesAsync(Site, Archived, ct);
    }
}

public sealed class SstTrainingCatalogFormModel(SstTrainings service, SstStructure structure) : SstTrainingCatalogPage(service)
{
    [BindProperty] public SstTrainingGroupInput GroupInput { get; set; } = new(null, null, null);
    [BindProperty] public SstTrainingCourseInput CourseInput { get; set; } = new(null, null, null, null, null, null);
    [BindProperty(SupportsGet = true, Name = "grupo")] public Guid? GroupChoice { get; set; }
    public bool Course { get; private set; }
    public Guid? Entry { get; private set; }
    public Guid? FixedSite { get; private set; }
    public IReadOnlyList<SstTrainingGroup> Groups { get; private set; } = [];
    public IReadOnlyList<SstChoice> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Roles { get; private set; } = [];
    public string FormAddress => QueryHelpers.AddQueryString(Link("/" + (Course ? "modelos" : "grupos") +
        (Entry.HasValue ? $"/{Entry:D}/editar" : "/novo")), new Dictionary<string, string?> { ["grupo"] = GroupChoice?.ToString("D") });
    public string Title => $"{(Entry.HasValue ? "Editar" : "Cadastrar")} {(Course ? "modelo de treinamento" : "grupo de treinamento")}";

    public async Task<IActionResult> OnGetAsync([FromRoute] string resource, [FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(resource, id, ct);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem do cadastro.");
        if (Course)
        {
            if (id is Guid record)
            {
                var row = await Training.CourseAsync(record, ct);
                if (!row.Active) return LocalRedirect(Link());
                CourseInput = new(row.GroupId, row.Acronym, row.Title, row.Curriculum, row.Hours, row.RenewalMonths, row.Version);
            }
            else CourseInput = CourseInput with { Group = GroupChoice };
        }
        else if (id is Guid record)
        {
            var row = await Training.GroupAsync(record, ct);
            if (!row.Active) return LocalRedirect(Link());
            GroupInput = new(row.EstablishmentId, row.RoleId, row.Name, row.Version);
        }
        else GroupInput = GroupInput with { Site = FixedSite };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] string resource, [FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(resource, id, ct);
        try
        {
            if (!ModelState.IsValid || !Course && FixedSite.HasValue && GroupInput.Site != FixedSite)
                throw new Tonni.Application.InvalidData("Confira os dados e a origem do cadastro.");
            if (Course) await Training.SaveCourseAsync(id, CourseInput, ct);
            else await Training.SaveGroupAsync(id, GroupInput, ct);
            TempData["RegistroSalvo"] = Course ? "Modelo salvo." : "Grupo salvo.";
            return LocalRedirect(Link());
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(string resource, Guid? id, CancellationToken ct)
    {
        Training.RequireAdmin();
        Course = IsCourse(resource);
        Entry = id;
        FixedSite = id is Guid record ? Course ? (await Training.CourseAsync(record, ct)).EstablishmentId
            : (await Training.GroupAsync(record, ct)).EstablishmentId : Site;
        Sites = await structure.OptionsAsync(SstStructure.Groups, ct);
        if (Course)
        {
            Groups = await Training.GroupsAsync(FixedSite, false, ct);
            if (GroupChoice.HasValue && !Groups.Any(item => item.Id == GroupChoice)) throw new MissingRecord();
        }
        else Roles = await structure.RoleChoicesAsync(null, ct);
    }
}
