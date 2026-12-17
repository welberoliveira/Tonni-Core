using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstTechnicalFormModel(SstTechnicalReports service, SstRelationships relationships, SstAgenda agenda,
    SstStructure structure) : RecordForm
{
    [BindProperty] public SstTechnicalInput Input { get; set; } = new();
    [BindProperty] public IFormFile? Cover { get; set; }
    public SstTechnicalDetail? Detail { get; private set; }
    public IReadOnlyList<SstEmployerChoice> Employers { get; private set; } = [];
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Groups { get; private set; } = [];
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public IReadOnlyList<SstProfessionalChoice> People { get; private set; } = [];
    public IReadOnlyList<DocumentOption> Templates { get; private set; } = [];
    private string BasePath => $"{Request.PathBase}/laudos";
    public string Back => Detail is { } detail ? BasePath + $"/{detail.Record.Id:D}" : BasePath;
    public string FormAddress => Detail is null ? BasePath + "/novo" : Back + "/editar";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromQuery] Guid? empregador, [FromQuery] Guid? estabelecimento,
        [FromQuery] Guid? ghe, [FromQuery] string? tipo, [FromQuery] Guid? trabalhador, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o contexto de origem.");
        await LoadAsync(id, ct);
        var operation = Guid.NewGuid();
        if (Detail is { } selected)
        {
            var row = selected.Record;
            Input = new() { Operation = operation, Version = row.Version, Kind = row.Kind, Title = row.Title, Employer = row.ClientUnitId,
                Site = row.EstablishmentId, Worker = row.WorkerId, Group = row.GroupId, Professional = row.ProfessionalId,
                Template = row.TemplateRevisionId, Day = row.ReferenceDay, ExposureFrom = row.ExposureFrom, ExposureTo = row.ExposureTo,
                Ppp = row.PppClassification is null ? null : new(row.PppClassification, row.PppShiftRotation),
                Representative = row.Representative, Method = row.Method, Conclusion = row.Conclusion, Note = row.RevisionNote,
                GroupColor = row.GroupColor, IncludeWorkerCount = row.IncludeWorkerCount, IncludeCompanyLogo = row.IncludeCompanyLogo };
        }
        else
        {
            var group = Groups.SingleOrDefault(item => item.Id == ghe);
            var siteId = estabelecimento ?? group?.Establishment;
            var site = Sites.SingleOrDefault(item => item.Id == siteId && (!empregador.HasValue || empregador == item.EmployerId));
            var employer = site?.EmployerId ?? (Employers.Any(item => item.Id == empregador) ? empregador : null);
            Input = new() { Operation = operation, Employer = employer, Site = site?.Id,
                Kind = SstTechnicalReports.Kinds.FirstOrDefault(kind => string.Equals(kind, tipo, StringComparison.OrdinalIgnoreCase)),
                Group = group?.Establishment == site?.Id ? group?.Id : null,
                Worker = site is not null && Workers.Any(row => row.Id == trabalhador && row.Establishment == site.Id) ? trabalhador : null,
                Day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3)) };
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do laudo.");
            await using var stream = Cover?.OpenReadStream();
            var saved = await service.SaveAsync(id, Input,
                Cover is { } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null, ct);
            TempData["RegistroSalvo"] = "Rascunho salvo.";
            return LocalRedirect(BasePath + $"/{saved:D}");
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        service.Require();
        if (id.HasValue)
        {
            Detail = await service.DetailAsync(id.Value, ct);
            if (!Detail.MayEdit) throw new AccessDenied();
        }
        var saved = Detail?.Record;
        Employers = await relationships.EmployersAsync(saved is null, ct);
        Sites = await agenda.SitesAsync(saved is null, ct);
        Groups = await service.GroupOptionsAsync(saved?.GroupId, ct);
        Workers = await structure.WorkerChoicesAsync(null, ct, activeOnly: saved is null);
        People = (await relationships.ChoicesAsync(null, saved?.ProfessionalId, ct))
            .Where(item => item.Category is "Engenharia" or "Medicina" && item.Credential.Length > 0 || item.Id == saved?.ProfessionalId).ToArray();
        Templates = await service.TemplateOptionsAsync(saved?.TemplateRevisionId, ct);
    }
}
