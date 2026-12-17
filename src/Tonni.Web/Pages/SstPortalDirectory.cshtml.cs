using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstPortalPage(SstPortal service) : RecordForm
{
    protected SstPortal Portal => service;
    public string BasePath => Request.PathBase + SstPortal.Path;
    public string StudentPath => Request.PathBase + SstPortal.StudentPath;
    public static string Date(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, SaoPaulo).ToString("dd/MM/yyyy HH:mm");
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
}

public sealed class SstPortalDirectoryModel(SstPortal service, SstTrainings trainings, ProductSession session) : SstPortalPage(service)
{
    public string ViewKind { get; private set; } = "";
    public string? Situation { get; private set; }
    public Guid? Course { get; private set; }
    public SstPortalTotals? Totals { get; private set; }
    public SstPortalCourseRow[] Courses { get; private set; } = [];
    public SstPortalEnrollmentRow[] Enrollments { get; private set; } = [];
    public SstPortalEnrollmentRow? Enrollment { get; private set; }
    public SstPortalOption[] Published { get; private set; } = [];
    public string? NewCode { get; private set; }
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool HasNext => (ViewKind == "matriculas" ? Enrollments.Length : Courses.Length) > SstPortal.PageSize;
    public bool CanReport => trainings.CanReport;
    public string PublicStudentAddress => session.PublicOrigin + StudentPath;
    public string DetailLink(Guid id) => BasePath + $"/matriculas/{id:D}";
    public string PageLink(int page)
    {
        var address = ViewKind == "matriculas" ? BasePath + "/matriculas" : BasePath;
        return QueryHelpers.AddQueryString(address, new Dictionary<string, string?>
        {
            ["p"] = page.ToString(), ["q"] = Search, ["arquivados"] = Archived ? "true" : null, ["situacao"] = Situation, ["curso"] = Course?.ToString("D")
        });
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromRoute] string? visao, string? situacao, Guid? curso, CancellationToken ct)
    {
        Portal.Require();
        ViewKind = id.HasValue ? "matriculas" : visao ?? "";
        Situation = situacao;
        Course = curso;
        if (id.HasValue) Enrollment = await Portal.EnrollmentAsync(id.Value, ct);
        else
        {
            Totals = await Portal.TotalsAsync(ct);
            if (ViewKind == "") Courses = await Portal.CoursesAsync(Search, Archived, CurrentPage, ct);
            if (ViewKind == "matriculas")
            {
                Published = await Portal.PublishedAsync(ct);
                Enrollments = await Portal.EnrollmentsAsync(Search, Situation, Course, CurrentPage, ct);
            }
        }
        return Page();
    }

    public Task<IActionResult> OnPostRenovarAsync([FromRoute] Guid id, int versao, int dias, CancellationToken ct) =>
        ChangeAsync(id, async () => NewCode = (await Portal.ReissueAsync(id, versao, dias, ct)).Code, ct);

    public Task<IActionResult> OnPostPraticaAsync([FromRoute] Guid id, int versao, string? observacao, CancellationToken ct) =>
        ChangeAsync(id, () => Portal.PracticeAsync(id, versao, observacao, ct), ct);

    public Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int versao, CancellationToken ct) =>
        ChangeAsync(id, () => Portal.CancelAsync(id, versao, ct), ct);

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> change, CancellationToken ct)
    {
        ViewKind = "matriculas";
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os campos da matrícula.");
            await change();
            if (NewCode is null)
            {
                TempData["RegistroSalvo"] = "Matrícula atualizada.";
                return Redirect(DetailLink(id));
            }
            Enrollment = await Portal.EnrollmentAsync(id, ct);
            return Page();
        }
        catch (InvalidData error)
        {
            Enrollment = await Portal.EnrollmentAsync(id, ct);
            return FormError(error.Message);
        }
    }

    public async Task<IActionResult> OnGetCertificadoAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var row = await Portal.EnrollmentAsync(id, ct);
        if (row.Training is not Guid training) return NotFound();
        var file = await trainings.CertificateAsync(training, row.WorkerId, ct);
        return File(file.Content, file.MediaType, file.Name);
    }
}
