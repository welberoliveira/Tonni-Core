using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalReminderFormModel(RentalReminders service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public int Version { get; set; }
        public string? Subject { get; set; }
        public string? Note { get; set; }
        public DateOnly? Day { get; set; }
        public TimeOnly? Time { get; set; }
        public string? Channel { get; set; } = RentalReminders.Panel;
        public Guid? ClientId { get; set; }
        public Guid? OrderId { get; set; }
        public Guid? ContactId { get; set; }
        public string? Document { get; set; }
        public string? FileKind { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    [BindProperty] public IFormFile? Attachment { get; set; }
    public RentalReminderDetails? Existing { get; private set; }
    public RentalReminderPreview? Preview { get; private set; }
    public RentalReminderOptions Options { get; private set; } = new(null, [], []);
    public ClientOption[] Clients { get; private set; } = [];
    public RentalOrderChoice[] Orders { get; private set; } = [];
    public IReadOnlyList<string> Channels => service.AvailableChannels;
    public Guid? Receivable { get; private set; }
    public string Back { get; private set; } = "";
    public string Base => $"{Request.PathBase}/lembretes";
    public string AddressFor(string? handler = null) => QueryHelpers.AddQueryString(
        Existing is { } row ? $"{Base}/{row.Row.Id:D}/editar" : $"{Base}/novo",
        new Dictionary<string, string?> { ["voltar"] = Back, ["cobranca"] = Receivable?.ToString("D"), ["handler"] = handler });

    private async Task LoadAsync(Guid? id, Guid? receivable, string? voltar, CancellationToken ct)
    {
        service.Require(manage: true);
        if (id.HasValue) Existing = await service.GetAsync(id.Value, ct);
        Receivable = Existing is { } record ? record.Row.ReceivableId : receivable;
        Back = LocalReturn(voltar, "/lembretes", "/clientes", "/operacao/contratos", "/contas-a-receber")
            ?? (id.HasValue ? $"{Base}/{id:D}" : Base);
        Clients = await service.ClientsAsync(ct);
    }

    private async Task LoadSourcesAsync(CancellationToken ct)
    {
        Orders = await service.OrdersAsync(Input.ClientId, Input.OrderId, ct);
        Options = await service.OptionsAsync(Input.ClientId, Input.OrderId, Receivable, ct);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? cliente, Guid? ordem, Guid? cobranca, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, cobranca, voltar, ct);
        if (Existing is { } row)
        {
            if (row.Row.Automatic || row.Delivered.HasValue || row.Completed.HasValue || row.Cancelled.HasValue) return LocalRedirect(Back);
            Input = new() { Version = row.Row.Version, ClientId = row.Row.ClientId, OrderId = row.Row.OrderId, Subject = row.Row.Subject,
                Note = row.Note, Day = ClimateAgenda.LocalDay(row.Row.Due), Time = ClimateAgenda.LocalTime(row.Row.Due), Channel = row.Row.Channel,
                ContactId = row.Contact, Document = row.Attachment is Guid file ? $"arquivo:{file:D}" : row.Issued is Guid issued ? $"emissao:{issued:D}" : null };
        }
        else Input = new() { ClientId = cliente, OrderId = ordem, Day = WorkshopPayables.Today.AddDays(1), Time = new(9, 0) };
        await LoadSourcesAsync(ct);
        if (Receivable.HasValue && id is null)
        {
            Input.ClientId = Options.Client;
            Input.OrderId = Options.Order;
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? cobranca, string? voltar, CancellationToken ct) =>
        ApplyAsync(id, cobranca, voltar, null, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? cobranca, string? voltar, CancellationToken ct) =>
        ApplyAsync(id, cobranca, voltar, "prever", ct);
    public Task<IActionResult> OnPostVinculosAsync([FromRoute] Guid? id, Guid? cobranca, string? voltar, CancellationToken ct) =>
        ApplyAsync(id, cobranca, voltar, "vinculos", ct);

    private async Task<IActionResult> ApplyAsync(Guid? id, Guid? receivable, string? voltar, string? mode, CancellationToken ct)
    {
        await LoadAsync(id, receivable, voltar, ct);
        if (Existing?.Row.Automatic == true) return LocalRedirect(Back);
        try
        {
            await LoadSourcesAsync(ct);
            if (mode == "vinculos") return Page();
            if (!ModelState.IsValid || Input.Day is null || Input.Time is null) throw new InvalidData("Confira a data e o horário do lembrete.");
            Guid? attachmentId = null;
            Guid? issuedId = null;
            if (!string.IsNullOrEmpty(Input.Document))
            {
                var parts = Input.Document.Split(':', 2);
                if (parts.Length != 2 || !Guid.TryParse(parts[1], out var item) || parts[0] is not ("arquivo" or "emissao"))
                    throw new InvalidData("Confira o documento vinculado.");
                if (parts[0] == "arquivo") attachmentId = item;
                else issuedId = item;
            }
            var data = new RentalReminderInput(Input.Operation, Input.Version, Input.Subject, Input.Note, Input.Day.Value,
                Input.Time.Value, Input.Channel, Input.ClientId, Input.OrderId, Receivable, Input.ContactId, attachmentId, issuedId, Input.FileKind);
            if (mode == "prever") { Preview = await service.PreviewAsync(id, data, Attachment is not null, ct); return Page(); }
            await using var stream = Attachment?.OpenReadStream();
            var file = Attachment is null ? null : new Upload(Attachment.FileName, stream!, Attachment.Length);
            var saved = await service.SaveAsync(id, data, file, ct);
            TempData["RegistroSalvo"] = "Lembrete salvo.";
            return LocalRedirect(id.HasValue ? Back : QueryHelpers.AddQueryString($"{Base}/{saved:D}", "voltar", Back));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
