using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstCriticalActivityFormModel(SstWorkPermits service) : RecordForm
{
    [BindProperty] public SstCriticalActivityInput Input { get; set; } = new();
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? ReturnTo { get; set; }
    public Guid? Id { get; private set; }
    public bool Editing => Id.HasValue;
    public string Root => Request.PathBase + SstWorkPermits.CatalogPath;
    private string? SafeBack => LocalReturn(ReturnTo, SstWorkPermits.CatalogPath);
    public string Back => SafeBack ?? (Id is Guid id ? $"{Root}/{id:D}" : Root);
    public string FormAddress => (Id is Guid id ? $"{Root}/{id:D}/editar" : Root + "/novo")
        + (SafeBack is string address ? QueryString.Create("voltar", address) : QueryString.Empty);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require();
        if (!service.Administrator) return Forbid();
        Id = id;
        if (id is Guid key)
        {
            var activity = await service.ActivityAsync(key, ct);
            if (!activity.Active) return LocalRedirect(Back);
            Input = new(Guid.NewGuid(), activity.Version, activity.Title, activity.Kind, activity.Controls, activity.Procedure);
        }
        else Input = new() { Operation = Guid.NewGuid() };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da atividade.");
            var saved = await service.SaveActivityAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Atividade crítica salva.";
            var detailPath = $"{Root}/{saved:D}";
            if (SafeBack is not string source) return LocalRedirect(detailPath);
            var parts = source.Split('?', 2);
            return LocalRedirect(parts[0] == detailPath ? source : detailPath + (parts.Length == 2 ? "?" + parts[1] : ""));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
}
