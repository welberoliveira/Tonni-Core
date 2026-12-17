using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[RequestSizeLimit(OrderAttachments.Limit + 32 * 1024)]
public sealed class WorkshopAttachmentFormModel(OrderAttachments service) : RecordForm
{
    public sealed record Fields(Guid Operation, Guid Order, Guid? Appointment, string? Description, bool Archived, int Version, Guid? DeliveryStop = null);
    public bool IsWater => service.IsWater;

    [BindProperty] public Fields Input { get; set; } = new(Guid.NewGuid(), Guid.Empty, null, null, false, 0);
    [BindProperty] public IFormFile? Upload { get; set; }
    public WorkshopAttachmentRow? Current { get; private set; }
    public WorkshopAttachmentSources? Source { get; private set; }
    public IReadOnlyList<WorkshopAttachmentChoice> Orders { get; private set; } = [];
    public string Back => Request.PathBase + OrderAttachments.Path + (Current is { } row ? $"/{row.Id:D}" : "");
    public string Action => Request.PathBase + OrderAttachments.Path + (Current is { } row ? $"/{row.Id:D}/editar" : "/novo");

    public async Task<IActionResult> OnGetAsync(Guid? id, Guid? ordem, Guid? compromisso, Guid? parada, CancellationToken ct)
    {
        service.Require();
        if (id.HasValue)
        {
            Current = await service.ReadAsync(id.Value, ct);
            if (!Current.MayEdit) throw new AccessDenied();
            Input = new(Guid.Empty, Current.Order, Current.Appointment, Current.Description, Current.Archived, Current.Version);
        }
        else if (ordem is Guid selected)
        {
            Source = await service.SourcesAsync(selected, ct);
            if (parada.HasValue && Source.Deliveries?.Any(row => row.Id == parada.Value) != true) throw new MissingRecord();
            Input = Input with { Order = selected, Appointment = compromisso, DeliveryStop = parada };
        }
        else Orders = await service.FindOrdersAsync(Search, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        service.Require();
        if (id is Guid key)
        {
            Current = await service.ReadAsync(key, ct);
            if (!Current.MayEdit) throw new AccessDenied();
        }
        else if (Input.Order != Guid.Empty) Source = await service.SourcesAsync(Input.Order, ct);
        else Orders = await service.FindOrdersAsync(Search, ct);

        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os campos do anexo.");
            var saved = id ?? Guid.Empty;
            if (Current is not null)
            {
                await service.EditAsync(saved, new(Input.Description, Input.Version, Input.Archived), ct);
                TempData["RegistroSalvo"] = "Anexo atualizado.";
            }
            else
            {
                if (Upload is null) throw new InvalidData("Selecione um arquivo ou foto.");
                await using var stream = Upload.OpenReadStream();
                saved = await service.CreateAsync(new(Input.Operation, Input.Order, Input.Appointment, Input.Description, Input.DeliveryStop),
                    new(Upload.FileName, stream, Upload.Length), ct);
                TempData["RegistroSalvo"] = "Anexo incluído.";
            }
            return LocalRedirect(Request.PathBase + OrderAttachments.Path + $"/{saved:D}");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }
}
