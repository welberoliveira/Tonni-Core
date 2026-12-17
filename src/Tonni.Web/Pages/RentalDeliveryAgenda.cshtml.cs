using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class RentalDeliveryAgendaModel(RentalDeliveries service, WorkService work) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "contrato")] public Guid? Order { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? Until { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public RentalDeliveryPage Agenda { get; private set; } = new([], 1, false);
    public RentalDeliveryView? Detail { get; private set; }
    public WorkView? Work { get; private set; }
    public WorkEvent? Confirmation { get; private set; }
    public bool CanManage => service.CanManage;
    public bool CanEdit => CanManage && Detail is { Event: null } && Work is { Order.Archived: false, Order.Closed: null }
        && Work.History.All(item => item.Stage != RentalDeliveries.StageKey || item.Held);
    public bool CanConfirm => Detail?.Status == RentalDeliveries.Planned && Work is { CanAdvance: true, Next.Key: RentalDeliveries.StageKey };
    public string Base => $"{Request.PathBase}/entregas";
    public string Back { get; private set; } = "";
    public string List(int page) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    {
        ["contrato"] = Order?.ToString("D"), ["inicio"] = From?.ToString("yyyy-MM-dd"), ["fim"] = Until?.ToString("yyyy-MM-dd"),
        ["q"] = Search, ["situacao"] = Status, ["p"] = page > 1 ? page.ToString() : null
    });
    public string Open(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", Detail is null ? List(Agenda.Page) : Back);
    public string NewLink => QueryHelpers.AddQueryString($"{Base}/novo", new Dictionary<string, string?>
    { ["contrato"] = Order?.ToString("D"), ["voltar"] = List(Agenda.Page) });
    public string Edit(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}/editar", "voltar", Open(id));

    private async Task LoadAsync(Guid id, string? voltar, CancellationToken ct)
    {
        Detail = await service.ReadAsync(id, ct);
        Work = await work.GetAsync(Detail.Order, false, ct);
        Confirmation = Work.History.SingleOrDefault(item => item.Id == Detail.Event);
        Back = LocalReturn(voltar, "/entregas", "/operacao/saidas", "/operacao/contratos", "/reservas") ?? Base;
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da agenda.");
            if (id.HasValue) await LoadAsync(id.Value, voltar, ct);
            else Agenda = await service.ListAsync(new(From, Until, Order, Search, Status, PageNumber ?? 1), ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, string? voltar, int version, string? motivo, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a versão do agendamento.");
            await service.CancelAsync(id, version, motivo, ct);
            TempData["RegistroSalvo"] = "Entrega cancelada. A reserva continua ativa.";
            return LocalRedirect(Open(id));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
