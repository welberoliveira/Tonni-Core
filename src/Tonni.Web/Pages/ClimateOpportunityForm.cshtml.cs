using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateOpportunityFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid? SourceOrderId { get; set; }
    public int Version { get; set; }
    public string? Title { get; set; }
    public string? Demand { get; set; }
    public string? Origin { get; set; }
    public string? Contact { get; set; }
    public string Urgency { get; set; } = "Normal";
    public DateOnly? FollowUp { get; set; }
    public string? Estimate { get; set; }
}

public sealed class ClimateOpportunityFormModel(ClimateCommercial service) : RecordForm
{
    [BindProperty] public ClimateOpportunityFields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public bool Finance => service.Finance;
    public string? SourceTitle { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public string Back => $"{Request.PathBase}/oportunidades" + (Id.HasValue ? $"/{Id:D}" : "");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? cliente, Guid? ordem, CancellationToken ct)
    {
        Id = id;
        Clients = await service.ClientsAsync(ct);
        if (id is Guid key)
        {
            var row = await service.OpportunityAsync(key, ct);
            if (row.Status is ClimateCommercial.Won or ClimateCommercial.Lost) return LocalRedirect(Back);
            Input = new() { ClientId = row.ClientId, SourceOrderId = row.SourceOrderId, Title = row.Title, Demand = row.Demand, Origin = row.Origin,
                Contact = row.Contact, Urgency = row.Urgency, FollowUp = row.FollowUp, Estimate = row.Estimate?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR")), Version = row.Version };
        }
        else
        {
            if (cliente.HasValue) Input.ClientId = cliente.Value;
            if (ordem is Guid source)
            {
                var context = await service.OpportunitySourceAsync(source, ct);
                Input.SourceOrderId = source;
                Input.ClientId = context.ClientId;
                Input.Origin = "Ordem de manutenção";
                SourceTitle = context.Title;
            }
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da oportunidade.");
            var estimate = string.IsNullOrWhiteSpace(Input.Estimate) ? (decimal?)null : CommercialNumber.Parse(Input.Estimate, "Valor estimado");
            var key = await service.SaveOpportunityAsync(id, new(Input.Operation, Input.ClientId, Input.Title, Input.Demand, Input.Origin, Input.Contact,
                Input.Urgency, Input.FollowUp, estimate, Input.Version, Input.SourceOrderId), ct);
            return Saved("/ClimateOpportunities", key, "Oportunidade salva.");
        }
        catch (Tonni.Application.InvalidData error) { Clients = await service.ClientsAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Clients = await service.ClientsAsync(ct); return FormError(error.Message, 409); }
    }
}

internal static class CommercialNumber
{
    internal static decimal Parse(string? text, string label)
    {
        if (text is { Length: <= 16 } && decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var number)) return number;
        throw new Tonni.Application.InvalidData($"Informe um número válido em {label.ToLowerInvariant()}.");
    }
}
