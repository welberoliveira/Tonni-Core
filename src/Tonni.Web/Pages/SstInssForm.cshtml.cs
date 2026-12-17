using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstInssFormModel(SstInssBenefits service) : SstInssPage(service)
{
    [BindProperty] public SstInssInput Input { get; set; } = new(Guid.Empty, Guid.Empty, Guid.Empty);
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public SstInssBenefitRow? Current { get; private set; }
    public bool Editing { get; private set; }
    public bool ContextChanged { get; private set; }
    public string CancelLink => Current is { } row ? Link($"/{row.Id:D}") : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o trabalhador selecionado.");
        Editing = id.HasValue;
        await LoadAsync(id, ct);
        if (Current is { Archived: true }) return LocalRedirect(CancelLink);
        Input = id is Guid existing ? await Service.EditAsync(existing, ct) : new(Guid.NewGuid(), Scope.Company, Scope.Branch,
            Worker, Kind, SstEsocialProfiles.Today);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Service.Require();
        Editing = id.HasValue;
        ContextChanged = Input.Company != Scope.Company || Input.Branch != Scope.Branch;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do benefício.");
            var saved = await Service.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Benefício salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            if (!ContextChanged) await LoadAsync(id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        if (id is Guid existing) Current = (await Service.ReadAsync(existing, ct)).Current;
        else Workers = (await Service.WorkersAsync(ct)).Where(worker => !Establishment.HasValue || worker.Establishment == Establishment).ToArray();
    }
}
