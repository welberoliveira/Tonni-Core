using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalClientDocumentFormModel(RentalReminders service) : RecordForm
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public Guid? ClientId { get; set; }
    [BindProperty] public Guid? OrderId { get; set; }
    [BindProperty] public string? Title { get; set; }
    [BindProperty] public string? Kind { get; set; }
    [BindProperty] public IFormFile? Attachment { get; set; }
    public ClientOption[] Clients { get; private set; } = [];
    public RentalOrderChoice[] Orders { get; private set; } = [];
    public RentalDocumentDetail? Existing { get; private set; }
    public string Back { get; private set; } = "";
    public string Base => $"{Request.PathBase}/lembretes";
    public string FormAddress => QueryHelpers.AddQueryString(Existing is { } file ? $"{Base}/documentos/{file.Row.Id:D}/editar"
        : $"{Base}/documentos/novo", "voltar", Back);

    private async Task LoadAsync(Guid? id, string? voltar, CancellationToken ct)
    {
        service.Require(manage: true);
        if (id.HasValue) Existing = await service.AttachmentAsync(id.Value, ct);
        Back = LocalReturn(voltar, "/lembretes", "/clientes", "/operacao/contratos") ?? (id.HasValue ? $"{Base}/documentos/{id:D}" : Base + "?guia=documentos");
        Clients = await service.ClientsAsync(ct);
        Orders = await service.OrdersAsync(null, Existing?.Row.OrderId ?? OrderId, ct);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? cliente, Guid? ordem, string? voltar, CancellationToken ct)
    {
        ClientId = cliente;
        OrderId = ordem;
        await LoadAsync(id, voltar, ct);
        if (Existing is { } file)
        {
            if (file.Row.Archived) return LocalRedirect(Back);
            Title = file.Row.Title;
            Kind = file.Row.Kind;
            ClientId = file.Row.ClientId;
            OrderId = file.Row.OrderId;
            Version = file.Version;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do documento.");
            await using var stream = Attachment?.OpenReadStream();
            var file = Attachment is null ? null : new Upload(Attachment.FileName, stream!, Attachment.Length);
            var saved = await service.SaveAttachmentAsync(id, new(Operation, Version, ClientId, OrderId, Title, Kind), file, ct);
            TempData["RegistroSalvo"] = "Documento salvo.";
            return LocalRedirect(id.HasValue ? Back : QueryHelpers.AddQueryString($"{Base}/documentos/{saved:D}", "voltar", Back));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
