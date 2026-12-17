using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstProfessionalFormModel(SstRelationships service) : SstProfessionalPage(service)
{
    [BindProperty] public SstProfessionalInput Input { get; set; } = new(null, null, null, null, null, null);
    [BindProperty] public bool ReplaceInstructorCoverage { get; set; }
    public SstProfessionalRow? Detail { get; private set; }
    public IReadOnlyList<SstInstructorModel> InstructorModels { get; private set; } = [];
    public string FormAddress => Detail is { } person ? Link($"/{person.Record.Id:D}/editar") : Link("/novo");
    public string Back => Detail is { } person ? Link($"/{person.Record.Id:D}") : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem do cadastro.");
        await LoadAsync(id, ct);
        Input = Detail is { Record: var row } ? new(row.Name, row.Category, row.Credential, row.Scope, row.ExpiresOn, row.ClientUnitId, row.Version,
            InstructorStates: Detail.Instructor?.States, InstructorCourses: Detail.Instructor?.Courses)
            : Input with
            {
                Employer = Employers.Any(item => item.Id == Employer) ? Employer : null,
                Category = InstructorView ? SstRelationships.InstructorCategory : Categories.Contains(Category) ? Category : null,
                Operation = Guid.NewGuid()
            };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do profissional.");
            if (id is null && InstructorView && Input.Category != SstRelationships.InstructorCategory)
                throw new Tonni.Application.InvalidData("Use a categoria Instrutor para cadastrar nesta lista.");
            if (id is null && HealthView && !Categories.Contains(Input.Category))
                throw new Tonni.Application.InvalidData("Selecione uma categoria de saúde.");
            var input = ReplaceInstructorCoverage
                ? Input with { InstructorStates = Input.InstructorStates ?? [], InstructorCourses = Input.InstructorCourses ?? [] }
                : Input;
            var saved = await Service.SavePersonAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Profissional salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (id.HasValue)
        {
            Detail = await Service.PersonAsync(id.Value, ct);
            if (!Detail.Record.Active) throw new Tonni.Application.InvalidData("Restaure o profissional antes de editar.");
        }
        Employers = await Service.EmployersAsync(true, ct);
        if (Detail?.Record.ClientUnitId is Guid selected && !Employers.Any(item => item.Id == selected))
            Employers = [.. Employers, new(selected, Detail.Employer + " (arquivado)")];
        InstructorModels = await Service.InstructorModelsAsync(Detail?.Instructor?.Courses, ct);
    }
}
