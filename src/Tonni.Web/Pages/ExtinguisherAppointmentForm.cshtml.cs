using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherAppointmentFormModel(ExtinguisherSchedule schedule, CompanyService clients, TeamAdministration team, WorkService work) : RecordForm
{
    [BindProperty] public ExtinguisherAppointmentInput Input { get; set; } = new(Guid.NewGuid(), "Coleta", Guid.Empty, null, null,
        null, null, null, ExtinguisherAgendaModelDate.Today, null, null, null);
    public ExtinguisherAppointmentRow? Detail { get; private set; }
    public ExtinguisherScheduleSource? Source { get; private set; }
    public WorkView? LinkedOrder { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public IReadOnlyList<TeamMember> Technicians { get; private set; } = [];
    public bool FixedContext => Detail is not null || Source is not null || LinkedOrder is not null;
    public string? ClientName => Detail?.Client ?? Source?.Client ?? LinkedOrder?.Client;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? ordem, Guid? origem, Guid? equipamento, Guid? inspecao,
        string? tipo, CancellationToken ct)
    {
        schedule.Require(manager: true);
        if (!ModelState.IsValid) return FormError("Confira os dados de origem do agendamento.");
        if (id is Guid saved)
        {
            Detail = await schedule.GetAsync(saved, ct);
            if (!Detail.CanEdit) return RedirectToPage("/ExtinguisherAgenda", new { id });
            var row = Detail.Appointment;
            Input = new(row.Id, row.Kind, row.ClientUnitId, row.OrderId, row.SourceOrderId, row.AssetId, row.InspectionEventId, row.TechnicianId,
                row.Day, row.StartMinute is int time ? new TimeOnly(time / 60, time % 60) : null, row.Duration, row.Note, row.Version);
        }
        else if (origem.HasValue || equipamento.HasValue || inspecao.HasValue)
        {
            if (origem is not Guid sourceOrder || equipamento is not Guid asset || inspecao is not Guid entry) throw new MissingRecord();
            Source = await schedule.SourceAsync(sourceOrder, asset, entry, ct);
            Input = Input with { Kind = "Recarga", ClientUnitId = Source.ClientUnitId, SourceOrderId = Source.OrderId, AssetId = Source.AssetId,
                InspectionEventId = Source.EventId, OrderId = Source.ActiveOrderId, TechnicianId = Source.TechnicianId,
                Day = Source.NextReview is DateOnly day && day > Input.Day ? day : Input.Day };
        }
        else if (ordem is Guid orderId)
        {
            LinkedOrder = await work.GetAsync(orderId, false, ct);
            if (LinkedOrder.Order.Archived || LinkedOrder.Order.Closed.HasValue) throw new Tonni.Application.InvalidData("Selecione uma ordem aberta.");
            Input = Input with { Kind = ExtinguisherSchedule.Kinds.Contains(tipo ?? "") ? tipo! : Input.Kind,
                ClientUnitId = LinkedOrder.Order.ClientUnitId, OrderId = orderId, TechnicianId = LinkedOrder.Order.AssignedId };
        }
        await LoadOptionsAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        schedule.Require(manager: true);
        if (id.HasValue) Detail = await schedule.GetAsync(id.Value, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a data, o horário, o cliente e o tipo do compromisso.");
            return Saved("/ExtinguisherAgenda", await schedule.SaveAsync(id, Input, ct), "Compromisso salvo.");
        }
        catch (Tonni.Application.InvalidData error) { await ReloadAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await ReloadAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task ReloadAsync(CancellationToken ct)
    {
        if (Detail is null && Input.SourceOrderId is Guid order && Input.AssetId is Guid asset && Input.InspectionEventId is Guid entry)
            Source = await schedule.SourceAsync(order, asset, entry, ct);
        else if (Detail is null && Input.OrderId is Guid id) LinkedOrder = await work.GetAsync(id, false, ct);
        await LoadOptionsAsync(ct);
    }

    private async Task LoadOptionsAsync(CancellationToken ct)
    {
        if (!FixedContext) Clients = await clients.OperationClientsAsync(ct);
        Technicians = await team.AssigneesAsync(ct);
    }
}
