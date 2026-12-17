using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarHandoverFormModel(SolarEngineering service, Access access) : RecordForm
{
    [BindProperty] public SolarHandoverInput Input { get; set; } = new(Guid.NewGuid(), Guid.Empty, null, null, null, false, null);
    [BindProperty] public IFormFile? Attachment { get; set; }
    public SolarHandoverView? Existing { get; private set; }
    public IReadOnlyList<SolarEngineeringOption> Choices { get; private set; } = [];
    public string Root => Request.PathBase + SolarEngineering.DeliveryPath;
    public string Back => Existing is { } row ? $"{Root}/{row.Record.Id:D}" : Root;
    public string FormAddress => Existing is { } row ? $"{Root}/{row.Record.Id:D}/editar" : Root + "/novo";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? projeto, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Existing is { } row)
        {
            if (!row.CanEdit) return LocalRedirect(Back);
            var value = row.Record;
            Input = new(Guid.NewGuid(), row.Project, value.Day, value.Responsible, value.Recipient, value.Documented, value.Notes, value.Version);
        }
        else
        {
            if (projeto is Guid project && Choices.All(option => option.Id != project))
            {
                var active = await service.ListHandoversAsync(project, null, false, 1, ct);
                if (active.Rows.SingleOrDefault() is { } current) return LocalRedirect($"{Root}/{current.Record.Id:D}");
                var archived = await service.ListHandoversAsync(project, null, true, 1, ct);
                if (archived.Rows.SingleOrDefault() is { } previous) return LocalRedirect($"{Root}/{previous.Record.Id:D}");
                return FormError("Registre a homologação na operação antes de preparar a entrega.");
            }
            Input = Input with { Project = projeto.GetValueOrDefault(), Day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow), Responsible = access.User.Name };
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da entrega.");
            var file = await SolarUnitFormModel.ReadAttachmentAsync(Attachment, ct);
            var saved = await service.SaveHandoverAsync(id, Input, file, ct);
            TempData["RegistroSalvo"] = "Ficha de entrega salva.";
            return LocalRedirect($"{Root}/{saved:D}");
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        if (id is Guid selected) Existing = await service.ReadHandoverAsync(selected, ct);
        else Choices = await service.HandoverProjectsAsync(ct);
    }
}
