using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstTrainingFormModel(SstTrainings service, SstStructure structure, SstAgenda agenda, SstRelationships relationships) : SstTrainingPage(service)
{
    [BindProperty] public SstTrainingInput Input { get; set; } = new(null, null, null, null, null, null, null, null, null, null, [], null);
    [BindProperty] public IFormFile? Proof { get; set; }
    [BindProperty(SupportsGet = true, Name = "modelo")] public Guid? PreselectedCourse { get; set; }
    [BindProperty(SupportsGet = true, Name = "instrutor")] public Guid? PreselectedInstructor { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? ReturnToProfessional { get; set; }
    [BindProperty(SupportsGet = true, Name = "realizado")] public bool Historical { get; set; }
    public SstTrainingDetail? Detail { get; private set; }
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public IReadOnlyList<SstInstructorChoice> Instructors { get; private set; } = [];
    public IReadOnlyList<SstTrainingCourse> Courses { get; private set; } = [];
    public SstTrainingMode Mode { get; private set; }
    public Guid? FixedSite => Detail?.Record.EstablishmentId ?? Site;
    public bool RequestForm => Mode == SstTrainingMode.Request || Mode == SstTrainingMode.Edit && Detail?.Record.Status == SstTrainings.Requested;
    public string Title => Mode switch
    {
        SstTrainingMode.Request => "Solicitar treinamento",
        SstTrainingMode.Schedule => "Programar turma solicitada",
        SstTrainingMode.Edit => RequestForm ? "Editar solicitação" : "Editar treinamento",
        _ when Historical => "Registrar treinamento já feito",
        _ => "Programar treinamento"
    };
    public string FormAddress => QueryHelpers.AddQueryString(Link(Mode switch
    {
        SstTrainingMode.Edit => $"/{Detail!.Record.Id:D}/editar",
        SstTrainingMode.Schedule => $"/{Detail!.Record.Id:D}/programar",
        SstTrainingMode.Request => "/solicitar",
        _ => "/nova"
    }), new Dictionary<string, string?> { ["modelo"] = PreselectedCourse?.ToString("D"), ["realizado"] = Historical ? "true" : null,
        ["voltar"] = LocalReturn(ReturnToProfessional, "/profissionais") });
    public string Back => Detail is { } row ? Link($"/{row.Record.Id:D}") : LocalReturn(ReturnToProfessional, "/profissionais")
        ?? Link(Requests || RequestForm ? "/solicitacoes" : "");

    public async Task<IActionResult> OnGetAsync([FromRoute] string? modo, [FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(modo, id, false, ct);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem do treinamento.");
        if (PreselectedInstructor is Guid instructor && (Mode != SstTrainingMode.New || !Instructors.Any(row => row.Id == instructor)))
            throw new MissingRecord();
        Input = Detail is { } row ? row.ToInput() with { Operation = Guid.NewGuid(), Instructor = row.InstructorId.HasValue ? null : row.Record.Instructor }
            : new(FixedSite, PreselectedCourse, null, null, null, null, RequestForm ? null : SstTrainings.Today, null, null, null,
                Worker.HasValue ? [Worker.Value] : [], null, Operation: Guid.NewGuid(), InstructorId: PreselectedInstructor);
        if (Mode == SstTrainingMode.Schedule && !Input.Day.HasValue) Input = Input with { Day = SstTrainings.Today };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] string? modo, [FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(modo, id, true, ct);
        try
        {
            if (!ModelState.IsValid || FixedSite.HasValue && Input.Site != FixedSite)
                throw new Tonni.Application.InvalidData("Confira os dados e o estabelecimento do treinamento.");
            if (Historical && (Mode != SstTrainingMode.New || Input.Day > SstTrainings.Today))
                throw new Tonni.Application.InvalidData("Informe uma turma já realizada até hoje.");
            await using var stream = Proof?.OpenReadStream();
            var upload = Proof is { } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            var saved = await Training.SaveAsync(id, Mode, Input, upload, ct);
            TempData["RegistroSalvo"] = RequestForm ? "Solicitação salva." : "Turma programada.";
            return LocalRedirect(Link($"/{saved:D}") + (Historical ? "#presenca" : ""));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(string? name, Guid? id, bool posting, CancellationToken ct)
    {
        Training.Require();
        Mode = name?.ToLowerInvariant() switch
        {
            "nova" when !id.HasValue => SstTrainingMode.New,
            "solicitar" when !id.HasValue => SstTrainingMode.Request,
            "editar" when id.HasValue => SstTrainingMode.Edit,
            "programar" when id.HasValue => SstTrainingMode.Schedule,
            _ => throw new MissingRecord()
        };
        if (Mode == SstTrainingMode.Schedule) Training.RequireAdmin();
        if (id is Guid training)
        {
            Detail = await Training.ReadAsync(training, ct);
            if (!Training.CanManage(Detail.Record)) throw new AccessDenied();
            if (!posting && (!Training.MayEdit(Detail.Record) || Mode == SstTrainingMode.Schedule && Detail.Record.Status != SstTrainings.Requested))
                throw new Tonni.Application.InvalidData("Selecione um treinamento disponível para esta ação.");
        }
        if (Detail is null && PreselectedCourse is Guid model)
        {
            var selected = await Training.CourseAsync(model, ct);
            if (!selected.Active || Site.HasValue && selected.EstablishmentId != Site) throw new MissingRecord();
            Site = selected.EstablishmentId;
        }
        Sites = await agenda.SitesAsync(true, ct);
        if (FixedSite is Guid selectedSite && !Sites.Any(item => item.Id == selectedSite)) throw new MissingRecord();
        var courses = await Training.CoursesAsync(FixedSite, false, ct);
        if (Detail?.Record.CourseId is Guid savedCourse && !courses.Any(c => c.Id == savedCourse))
            courses = [.. courses, await Training.CourseAsync(savedCourse, ct)];
        Courses = courses;
        if (!RequestForm)
        {
            Instructors = await relationships.InstructorChoicesAsync(Detail?.InstructorId, ct);
            var workers = await structure.WorkerChoicesAsync(null, ct);
            if (Detail is { } row)
                workers = [.. workers, .. row.Participants.Where(person => !workers.Any(item => item.Id == person.WorkerId))
                    .Select(person => new SstChoice(person.WorkerId, $"{person.Registration} · {person.Worker}", person.EstablishmentId))];
            if (Detail is null && Worker is Guid person)
            {
                var source = workers.SingleOrDefault(item => item.Id == person) ?? throw new MissingRecord();
                if (!Site.HasValue) Site = source.Establishment;
            }
            Workers = workers;
        }
    }
}
