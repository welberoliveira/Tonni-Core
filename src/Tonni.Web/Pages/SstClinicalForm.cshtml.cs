using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstClinicalFormModel(SstClinicalAuthorizations service, Access access) : SstClinicalPage(service)
{
    [BindProperty] public SstClinicalInput Input { get; set; } = new(null, null, null, null);
    [BindProperty] public string? Proof { get; set; }
    [BindProperty(SupportsGet = true, Name = "profissional")] public Guid? FromProfessional { get; set; }
    public IReadOnlyList<SstClinicalAccount> Accounts { get; private set; } = [];
    public IReadOnlyList<SstClinicalPerson> Professionals { get; private set; } = [];
    public SstClinicalGrantDetail? Detail { get; private set; }
    public SstClinicalPreview? Preview { get; private set; }
    public string Validator => access.User.Name;
    private string Path => Detail is { } detail ? $"/{detail.Record.Grant.Id:D}/editar" : "/nova";
    public string ReviewAddress => Link(Path, handler: "Previa", professional: FromProfessional);
    public string ConfirmAddress => Link(Path, professional: FromProfessional);
    public string Back => Detail is { } detail ? Link($"/{detail.Record.Grant.Id:D}") : FromProfessional.HasValue ? ProfessionalPage : Link();
    private string ProfessionalPage => $"{Request.PathBase}/profissionais/{FromProfessional:D}";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem da autorização.");
        await LoadAsync(id, ct);
        Input = Detail is { Record.Grant: var row }
            ? new(row.AccountId, row.ProfessionalId, row.Scope, row.ExpiresOn, row.Version, Guid.NewGuid())
            : new(null, FromProfessional, null, null, Operation: Guid.NewGuid());
        return Page();
    }

    public async Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || FromProfessional.HasValue && Input.Professional != FromProfessional)
                throw new Tonni.Application.InvalidData("Confira os dados e o profissional de origem.");
            Preview = await Service.PreviewAsync(id, Input, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da revisão.");
            var saved = await Service.ApproveAsync(id, new(Proof), ct, FromProfessional);
            TempData["RegistroSalvo"] = "Autorização clínica salva.";
            return LocalRedirect(FromProfessional.HasValue ? ProfessionalPage : Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (id.HasValue)
        {
            if (FromProfessional.HasValue) throw new MissingRecord();
            Detail = await Service.ReadAsync(id.Value, ct);
            if (Detail.Record.Grant.AccountId == access.User.Id) throw new AccessDenied();
            Accounts = [new(Detail.Record.Grant.AccountId, Detail.Record.Account)];
        }
        else Accounts = await Service.AccountsAsync(ct);
        Professionals = await Service.ProfessionalsAsync(Detail?.Record.Grant.ProfessionalId, ct);
        if (FromProfessional is Guid selected && !Professionals.Any(person => person.Id == selected)) throw new MissingRecord();
    }
}
