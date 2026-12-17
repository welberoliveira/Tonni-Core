using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ClimateQuotesModel(ClimateCommercial service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? ClientId { get; set; }
    [BindProperty(SupportsGet = true, Name = "oportunidade")] public Guid? OpportunityId { get; set; }
    public ClimateCommercialPage<ClimateQuote> Quotes { get; private set; } = new([], false);
    public ClimateQuoteView? Detail { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Technicians { get; private set; } = [];
    public bool MayManage => service.MayManageQuotes;
    public bool MayOpenOrder => service.MayOpenOrder;
    public bool MayOpenContract => service.MayOpenContract;
    public bool CanConvert => MayManage && Detail is { } quote
        && (quote.Record.Destination == ClimateCommercial.ContractDestination ? service.MayCreateQuoteContract : service.MayCreateQuoteOrder);
    public bool CanAccept => MayManage && Detail is { } quote
        && (!quote.Record.AutoOrder || (quote.Record.TechnicianId.HasValue ? service.MayAssignQuoteOrder : service.MayCreateQuoteOrder));
    public bool MayAssign => service.MayAssignQuoteOrder;
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 3000);
    public Guid Operation { get; } = Guid.NewGuid();
    public DateOnly Today => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
    public string ListLink(int? page = null) => QueryHelpers.AddQueryString($"{Request.PathBase}/orcamentos", new Dictionary<string, string?>
    { ["q"] = Search, ["situacao"] = Status, ["p"] = page?.ToString(), ["cliente"] = ClientId?.ToString("D"), ["oportunidade"] = OpportunityId?.ToString("D") });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid key)
        {
            Detail = await service.QuoteAsync(key, ct);
            if (MayAssign && Detail.Record.Status == ClimateCommercial.Approved && Detail.Record.Destination == ClimateCommercial.WorkOrderDestination)
                Technicians = await service.TechniciansAsync(ct);
        }
        else
        {
            Quotes = await service.QuotesAsync(new(Search, Status, ClientId, CurrentPage), OpportunityId, ct);
            Clients = await service.ClientsAsync(ct);
        }
    }

    public async Task<IActionResult> OnGetPdfAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var result = await service.QuotePdfAsync(id, ct);
        return File(result.Content, "application/pdf", result.Name);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, string status, string? note, CancellationToken ct)
    {
        service.RequireQuotes(manage: true);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da decisão.");
            var result = await service.DecideAsync(id, new(version, status, note), ct);
            return Saved("/ClimateQuotes", id, result.OrderId.HasValue ? "Aceite registrado e ordem gerada." : "Situação atualizada.");
        }
        catch (Tonni.Application.InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostConverterAsync([FromRoute] Guid id, Guid operation, int version, DateOnly startsOrDue,
        DateOnly? endsOn, int months, Guid? technician, CancellationToken ct)
    {
        service.RequireQuotes(manage: true);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira as datas e o responsável da conversão.");
            var converted = await service.ConvertAsync(id, new(operation, version, startsOrDue, endsOn, months, technician), ct);
            return Saved("/ClimateQuotes", id, converted.OrderId.HasValue ? "Ordem gerada." : "Contrato gerado.");
        }
        catch (Tonni.Application.InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }
}
