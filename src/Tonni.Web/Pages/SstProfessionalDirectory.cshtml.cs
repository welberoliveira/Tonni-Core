using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstProfessionalDirectoryModel(SstRelationships service) : SstProfessionalPage(service)
{
    public SstProfessionalRow? Detail { get; private set; }
    public IReadOnlyList<SstProfessionalRow> Rows { get; private set; } = [];
    public string Heading => InstructorView ? "Instrutores" : HealthView ? "Profissionais de saúde" : "Profissionais e terceiros";
    public IReadOnlyList<SstInstructorModel> InstructorModels { get; private set; } = [];
    public string PlanTraining(Guid instructor) => QueryHelpers.AddQueryString($"{Request.PathBase}/treinamentos/nova",
        new Dictionary<string, string?> { ["instrutor"] = instructor.ToString("D"), ["voltar"] = Link($"/{instructor:D}") });
    public bool MayStartAuthorization => Service.MayManageClinical && Detail is { Record: var row }
        && row.Active && row.Category == SstClinicalGrant.ClinicalCategory && row.ClientUnitId == null && row.Credential.Length > 0
        && (row.ExpiresOn == null || row.ExpiresOn >= SstTrainings.Today);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos profissionais.");
        if (id.HasValue) await LoadPersonAsync(id.Value, ct);
        else await LoadListAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação do profissional.");
            await Service.SetPersonActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Profissional restaurado." : "Profissional arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await LoadPersonAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadPersonAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostLoteAsync(string[] selecionados, CancellationToken ct)
    {
        Service.RequireAdmin();
        try
        {
            if (!ModelState.IsValid || selecionados.Length is < 1 or > SstRelationships.PageSize)
                throw new Tonni.Application.InvalidData("Selecione os profissionais desta página.");
            var count = await Service.SetPeopleActiveAsync(selecionados.Select(ParseSelection).ToArray(), Archived, ct);
            TempData["RegistroSalvo"] = count switch
            {
                0 => "A seleção já estava na situação solicitada.",
                1 => Archived ? "1 profissional restaurado." : "1 profissional arquivado.",
                _ => Archived ? $"{count} profissionais restaurados." : $"{count} profissionais arquivados."
            };
            return LocalRedirect(Link());
        }
        catch (Tonni.Application.InvalidData error) { await LoadListAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadListAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task LoadListAsync(CancellationToken ct)
    {
        Employers = await Service.EmployersAsync(false, ct);
        var rows = await Service.PeopleAsync(Search, Category, Employer, Credential, Expired, Archived, Index, ct, ViewName);
        Rows = rows.Take(SstRelationships.PageSize).ToArray();
        HasNext = rows.Count > SstRelationships.PageSize;
    }

    private static SstProfessionalSelection ParseSelection(string value)
    {
        var pieces = value.Split(':', 2);
        if (pieces.Length != 2 || !Guid.TryParseExact(pieces[0], "D", out var id)
            || !int.TryParse(pieces[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 1)
            throw new Tonni.Application.InvalidData("Há um profissional inválido na seleção.");
        return new(id, version);
    }

    private async Task LoadPersonAsync(Guid id, CancellationToken ct)
    {
        Detail = await Service.PersonAsync(id, ct);
        if (Detail.Instructor?.Courses is { Length: > 0 } courses)
            InstructorModels = (await Service.InstructorModelsAsync(courses, ct)).Where(row => courses.Contains(row.Id)).ToArray();
    }

    public static string Status(SstProfessionalRow row) => !row.Record.Active ? "Arquivado"
        : row.Record.ExpiresOn < SstTrainings.Today ? "Credencial vencida" : "Ativo";
}
