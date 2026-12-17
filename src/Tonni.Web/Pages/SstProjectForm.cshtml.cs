using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstProjectFormModel(SstRelationships service, SstAgenda agenda) : SstProjectPageModel(service)
{
    [BindProperty] public SstProjectInput Input { get; set; } = new(null, null, null, null, null, null, null, null, null);
    [BindProperty] public IFormFile? Document { get; set; }
    [BindProperty] public IFormFile? Photo { get; set; }
    [BindProperty] public string? Monthly { get; set; }
    public SstProjectDetail? Detail { get; private set; }
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstProfessionalChoice> People { get; private set; } = [];
    public bool FreezeScope => Detail?.Record.Status == SstRelationships.Current;
    public string FormAddress => Detail is { } project ? Link($"/{project.Record.Id:D}/editar") : Link("/novo");
    public string Back => Detail is { } project ? Link($"/{project.Record.Id:D}") : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem do contrato.");
        await LoadAsync(id, ct);
        Input = Detail?.Record.ToInput() ?? Input with { Employer = Employers.Any(item => item.Id == Employer) ? Employer : null, StartsOn = SstTrainings.Today };
        Input = Input with { Operation = Guid.NewGuid() };
        Monthly = Input.MonthlyFee?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do contrato.");
            if (!Finance && (Input.MonthlyFee.HasValue || !string.IsNullOrWhiteSpace(Monthly))) throw new AccessDenied();
            decimal? monthlyFee = string.IsNullOrWhiteSpace(Monthly) ? null : CatalogModel.ParsePrice(Monthly.Trim())
                ?? throw new Tonni.Application.InvalidData("Informe a mensalidade em reais com até duas casas decimais.");
            await using var stream = Document?.OpenReadStream();
            await using var photoStream = Photo?.OpenReadStream();
            var upload = Document is { } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            var photo = Photo is { } image && photoStream is not null ? new Upload(image.FileName, photoStream, image.Length) : null;
            var saved = await Service.SaveProjectAsync(id, Input with { MonthlyFee = monthlyFee }, upload, ct, photo);
            TempData["RegistroSalvo"] = "Contrato salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Service.RequireAdmin();
        if (id.HasValue)
        {
            Detail = await Service.ProjectAsync(id.Value, ct);
            if (Detail.Record.Status is not (SstRelationships.Proposal or SstRelationships.Current))
                throw new Tonni.Application.InvalidData("O contrato está disponível para consulta.");
            if (Detail.Record.TermsLocked) throw new Tonni.Application.InvalidData("Reabra a negociação para revisar a proposta aceita.");
        }
        Employers = await Service.EmployersAsync(true, ct);
        Sites = await agenda.SitesAsync(true, ct);
        People = await Service.ChoicesAsync(null, Detail?.Record.ProfessionalId, ct);
    }
}
