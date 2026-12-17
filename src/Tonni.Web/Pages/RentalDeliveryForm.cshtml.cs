using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalDeliveryFormModel(RentalDeliveries service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Order { get; set; }
        public string? Address { get; set; }
        public DateOnly? Day { get; set; }
        public TimeOnly? Time { get; set; }
        public Guid Responsible { get; set; }
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public RentalDeliveryView? Existing { get; private set; }
    public IReadOnlyList<RentalDeliveryOption> Contracts { get; private set; } = [];
    public IReadOnlyList<TeamMember> People { get; private set; } = [];
    public string Base => $"{Request.PathBase}/entregas";
    public string Back { get; private set; } = "";
    public string FormAddress => QueryHelpers.AddQueryString(Existing is { } item ? $"{Base}/{item.Id:D}/editar" : $"{Base}/novo", "voltar", Back);

    private async Task LoadAsync(Guid? id, string? voltar, CancellationToken ct)
    {
        service.Require(manage: true);
        Existing = id.HasValue ? await service.ReadAsync(id.Value, ct) : null;
        Contracts = await service.ContractOptionsAsync(Existing?.Order, ct);
        People = await service.PeopleAsync(ct);
        Back = LocalReturn(voltar, "/entregas", "/operacao/contratos", "/operacao/saidas", "/reservas")
            ?? (id.HasValue ? $"{Base}/{id:D}" : Base);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? contrato, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        if (Existing is { } row)
        {
            if (row.Event.HasValue) return LocalRedirect(Back);
            Input = new() { Order = row.Order, Address = row.Address, Responsible = row.ResponsibleId, Version = row.Version,
                Day = ClimateAgenda.LocalDay(row.ScheduledAt), Time = ClimateAgenda.LocalTime(row.ScheduledAt) };
        }
        else
        {
            if (contrato is Guid order && await service.FindForOrderAsync(order, ct) is Guid existing)
                return LocalRedirect(QueryHelpers.AddQueryString($"{Base}/{existing:D}", "voltar", Back));
            var choice = contrato.HasValue ? Contracts.SingleOrDefault(item => item.Order == contrato) ?? throw new MissingRecord() : null;
            var today = RentalAvailability.Today;
            var suggestion = choice is null ? null : await service.OpeningSuggestionAsync(choice.Order, ct);
            Input = new() { Order = choice?.Order ?? Guid.Empty, Address = suggestion?.Address,
                Day = suggestion?.Day ?? (choice is { } contract && contract.Starts > today ? contract.Starts : today),
                Time = suggestion?.Time ?? new TimeOnly(9, 0),
                Responsible = suggestion is { } plan && People.Any(person => person.Account == plan.Responsible)
                    ? plan.Responsible : choice?.Assigned ?? Guid.Empty };
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do agendamento.");
            var key = await service.SaveAsync(id, new(Input.Operation, Input.Order, Input.Address, Input.Day, Input.Time, Input.Responsible, Input.Version), ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Entrega reagendada." : "Entrega agendada.";
            return LocalRedirect(id.HasValue ? Back : QueryHelpers.AddQueryString($"{Base}/{key:D}", "voltar", Back));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
