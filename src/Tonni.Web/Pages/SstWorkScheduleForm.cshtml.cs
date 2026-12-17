using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstWorkScheduleFormModel(SstWorkSchedules service, Access access) : SstWorkSchedulePage(access)
{
    [BindProperty] public SstWorkScheduleInput Input { get; set; } = new(Guid.Empty);
    public SstWorkScheduleRow? Current { get; private set; }
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public Guid? EditId { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromQuery] Guid? trabalhador, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a jornada e o trabalhador selecionados.");
        var saved = await LoadAsync(id, ct);
        Input = saved ?? new(Guid.NewGuid(), Worker: trabalhador);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da jornada.");
            await service.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Jornada salva.";
            return LocalRedirect(Link());
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            await LoadAsync(id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task<SstWorkScheduleInput?> LoadAsync(Guid? id, CancellationToken ct)
    {
        EditId = id;
        if (id is Guid existing)
        {
            var detail = await service.ReadAsync(existing, ct);
            Current = detail.Row;
            return detail.Input;
        }
        Workers = (await service.WorkersAsync(ct)).Where(worker => !Site.HasValue || worker.Establishment == Site).ToArray();
        return null;
    }
}
