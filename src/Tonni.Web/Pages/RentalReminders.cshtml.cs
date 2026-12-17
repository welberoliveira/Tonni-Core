using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalRemindersModel(RentalReminders service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? Client { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    [BindProperty(SupportsGet = true, Name = "guia")] public string? Tab { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "canal")] public string? Channel { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    public bool DocumentsTab => Tab == "documentos";
    public bool ChannelsTab => Tab == "canais";
    public bool Manage => service.MayManage;
    public RentalReminderDetails? Detail { get; private set; }
    public RentalDocumentDetail? FileDetail { get; private set; }
    public RentalReminderPage Reminders { get; private set; } = new([], false);
    public RentalReminderCounts? Counts { get; private set; }
    public IReadOnlyList<RentalReminderChannelStatus> ChannelStatuses { get; private set; } = [];
    public RentalDocumentPage Documents { get; private set; } = new([], false);
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Base => $"{Request.PathBase}/lembretes";
    public string Back { get; private set; } = "";
    public bool HasReminderFilters => Client.HasValue || Order.HasValue || !string.IsNullOrWhiteSpace(Search) || !string.IsNullOrEmpty(Status)
        || !string.IsNullOrEmpty(Channel) || From.HasValue || To.HasValue || CurrentPage > 1;
    public string List(bool documents, int? page = null) => ListAddress(documents, Status, page);
    public string Metric(string? status) => ListAddress(false, status, 1);
    public string ChannelConfiguration => QueryHelpers.AddQueryString(Base, "guia", "canais");
    private string ListAddress(bool documents, string? status, int? page) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    {
        ["cliente"] = Client?.ToString("D"), ["ordem"] = Order?.ToString("D"), ["guia"] = documents ? "documentos" : null,
        ["q"] = Search, ["situacao"] = documents ? null : status, ["arquivados"] = documents && Archived ? "true" : null,
        ["canal"] = documents ? null : Channel, ["inicio"] = documents ? null : WorkshopReceivablePage.Iso(From),
        ["fim"] = documents ? null : WorkshopReceivablePage.Iso(To),
        ["p"] = page is > 1 ? page.Value.ToString() : null
    });

    public string Open(string suffix) => QueryHelpers.AddQueryString(Base + suffix, "voltar",
        Detail is null && FileDetail is null ? List(DocumentsTab, CurrentPage) : Back);
    public string New(bool document) => QueryHelpers.AddQueryString(Base + (document ? "/documentos/novo" : "/novo"),
        new Dictionary<string, string?> { ["cliente"] = Client?.ToString("D"), ["ordem"] = Order?.ToString("D"), ["voltar"] = List(document, CurrentPage) });
    public string Edit(string suffix) => QueryHelpers.AddQueryString(Base + suffix + "/editar", "voltar", Open(suffix));

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromRoute] Guid? documento, string? voltar, CancellationToken ct)
    {
        service.Require();
        try
        {
            if (!ModelState.IsValid || Tab is not (null or "documentos" or "canais")) throw new InvalidData("Confira os filtros de consulta.");
            if (id.HasValue || documento.HasValue) await LoadAsync(id, documento, voltar, ct);
            else if (ChannelsTab) ChannelStatuses = service.ChannelStatus();
            else if (DocumentsTab) Documents = await service.LibraryAsync(Search, Client, Order, Archived, CurrentPage, ct);
            else
            {
                var directory = await service.DirectoryAsync(new(Search, Status, Client, Order, CurrentPage, Channel, From, To), ct);
                Reminders = new(directory.Rows, directory.More);
                Counts = directory.Counts;
            }
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, Guid? document, string? voltar, CancellationToken ct)
    {
        if (id.HasValue) Detail = await service.GetAsync(id.Value, ct);
        if (document.HasValue) FileDetail = await service.AttachmentAsync(document.Value, ct);
        Tab = document.HasValue ? "documentos" : null;
        Back = LocalReturn(voltar, "/lembretes", "/clientes", "/operacao/contratos", "/contas-a-receber") ?? List(DocumentsTab);
    }

    public Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool complete, string? voltar, CancellationToken ct) =>
        ChangeAsync(id, null, voltar, () => service.ChangeAsync(id, version, complete, ct),
            complete ? "Lembrete concluído." : "Lembrete cancelado.", ct);

    public Task<IActionResult> OnPostArquivoSituacaoAsync([FromRoute] Guid documento, int version, bool active, string? voltar, CancellationToken ct) =>
        ChangeAsync(null, documento, voltar, () => service.ArchiveAttachmentAsync(documento, version, active, ct),
            active ? "Documento restaurado." : "Documento arquivado.", ct);

    private async Task<IActionResult> ChangeAsync(Guid? id, Guid? document, string? voltar, Func<Task> change, string notice, CancellationToken ct)
    {
        await LoadAsync(id, document, voltar, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do registro.");
            await change();
            TempData["RegistroSalvo"] = notice;
            return LocalRedirect(QueryHelpers.AddQueryString(id.HasValue ? $"{Base}/{id:D}" : $"{Base}/documentos/{document:D}", "voltar", Back));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
