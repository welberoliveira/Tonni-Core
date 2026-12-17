using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstWorkPermitFormModel(SstWorkPermits service) : RecordForm
{
    [BindProperty] public SstPermitInput Input { get; set; } = new();
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? ReturnTo { get; set; }
    public Guid? Id { get; private set; }
    public bool Editing => Id.HasValue;
    public string Root => Request.PathBase + SstWorkPermits.Path;
    private string? SafeBack => LocalReturn(ReturnTo, SstWorkPermits.Path, SstWorkPermits.CatalogPath, "/empregadores", "/inventario-riscos");
    public string Back => SafeBack ?? (Id is Guid id ? $"{Root}/{id:D}" : Root);
    public string FormAddress => (Id is Guid id ? $"{Root}/{id:D}/editar" : Root + "/novo")
        + (SafeBack is string address ? QueryString.Create("voltar", address) : QueryString.Empty);
    public SstPermitOptions Options { get; private set; } = new([], [], [], []);
    public bool Administrator => service.Administrator;
    public Guid UserId => service.UserId;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromQuery] Guid? atividade, [FromQuery] Guid? estabelecimento,
        [FromQuery] Guid? risco, CancellationToken ct)
    {
        service.Require();
        Id = id;
        if (id is Guid current)
        {
            var detail = await service.DetailAsync(current, ct);
            if (!service.MayEdit(detail.Permit)) return LocalRedirect(Back);
            Input = detail.Form with { Operation = Guid.NewGuid() };
        }
        else
        {
            Input = new() { Operation = Guid.NewGuid(), Activity = atividade, Establishment = estabelecimento, Risk = risco, Responsible = UserId,
                Reviewer = Administrator ? UserId : null };
        }
        Options = await service.OptionsAsync(Input.Activity, Input.Risk, ct);
        if (!Editing && atividade.HasValue)
            Input = Input with { Controls = Options.Activities.FirstOrDefault(row => row.Id == atividade && row.Active)?.Controls };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da permissão.");
            var saved = await service.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Permissão de trabalho salva.";
            var detailPath = $"{Root}/{saved:D}";
            if (Editing && SafeBack is string editBack && editBack.Split('?', 2)[0] == detailPath)
                return LocalRedirect(editBack);
            return LocalRedirect(detailPath + (SafeBack is string source ? QueryString.Create("origem", source) : QueryString.Empty));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            Options = await service.OptionsAsync(Input.Activity, Input.Risk, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
}
