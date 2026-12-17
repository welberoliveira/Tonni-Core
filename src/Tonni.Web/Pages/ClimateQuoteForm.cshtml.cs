using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateQuoteItemFields
{
    public string Kind { get; set; } = "Serviço";
    public string? Description { get; set; }
    public string? Quantity { get; set; } = "1";
    public string? UnitPrice { get; set; }
    public Guid? StockPartId { get; set; }
    public Guid? ServiceId { get; set; }
}

public sealed class ClimateQuoteFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid? OpportunityId { get; set; }
    public Guid? PlaceId { get; set; }
    public Guid? EquipmentId { get; set; }
    public Guid? TechnicianId { get; set; }
    public int Version { get; set; }
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? Discount { get; set; }
    public string? Surcharge { get; set; }
    public string? Payment { get; set; }
    public string? Terms { get; set; }
    public string? PaymentTerms { get; set; }
    public string? CustomerNotes { get; set; }
    public string? InternalNotes { get; set; }
    public string? Warranty { get; set; }
    public string Destination { get; set; } = ClimateCommercial.WorkOrderDestination;
    public DateOnly? ValidUntil { get; set; }
    public int? ValidityDays { get; set; }
    public DateOnly? ExecutionDay { get; set; }
    public TimeOnly? ExecutionTime { get; set; }
    public bool AutoOrder { get; set; }
    public List<ClimateQuoteItemFields> Items { get; set; } = [new()];
}

public sealed class ClimateQuoteFormModel(ClimateCommercial service) : RecordForm
{
    [BindProperty] public ClimateQuoteFields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public ClimateOpportunityView? Opportunity { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public IReadOnlyList<ClimatePlanAsset> Assets { get; private set; } = [];
    public IReadOnlyList<ClimateOrderPlace> Places { get; private set; } = [];
    public bool MayLookupStock => service.MayLookupStock;
    public IReadOnlyList<ClimateQuotePart> Parts { get; private set; } = [];
    public IReadOnlyList<ClimateServiceCatalogEntry> Services { get; private set; } = [];
    public string Today => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public IReadOnlyList<ClimateChoice> Technicians { get; private set; } = [];
    public string Back => DirectoryAddress(Request, "/orcamentos", Id, Search, PageNumber, false);
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? oportunidade, Guid? cliente, CancellationToken ct)
    {
        service.RequireQuotes(manage: true);
        Id = id;
        if (id is Guid key)
        {
            var detail = await service.QuoteAsync(key, ct);
            var quote = detail.Record;
            if (quote.Status != ClimateCommercial.Draft) return LocalRedirect(Back);
            Input = new() { ClientId = quote.ClientUnitId, OpportunityId = quote.OpportunityId, PlaceId = quote.PlaceId, EquipmentId = quote.EquipmentId,
                TechnicianId = quote.TechnicianId, Title = quote.Title, Description = quote.Description, Version = quote.Version,
                Discount = quote.Discount.ToString("0.00", Portuguese), Surcharge = quote.Surcharge.ToString("0.00", Portuguese),
                Payment = quote.Payment, Terms = quote.Terms, Warranty = quote.Warranty, InternalNotes = quote.InternalNotes,
                PaymentTerms = quote.PaymentTerms, CustomerNotes = quote.CustomerNotes,
                Destination = quote.Destination, ValidUntil = quote.ValidUntil, ExecutionDay = quote.ExecutionDay,
                ExecutionTime = quote.ExecutionTime, AutoOrder = quote.AutoOrder,
                Items = detail.Items.Select(item => new ClimateQuoteItemFields { Kind = item.Kind, Description = item.Description,
                    Quantity = item.Quantity.ToString("0.###", Portuguese), UnitPrice = item.UnitPrice.ToString("0.00", Portuguese),
                    StockPartId = item.StockPartId, ServiceId = item.ServiceId }).ToList() };
        }
        else
        {
            Input.ClientId = cliente.GetValueOrDefault();
            Input.ValidUntil = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(15);
            if (oportunidade is Guid source)
            {
                var row = await service.OpportunityAsync(source, ct);
                if (row.Status is ClimateCommercial.Lost or ClimateCommercial.Won) return LocalRedirect($"{Request.PathBase}/oportunidades/{source:D}");
                Input.ClientId = row.ClientId;
                Input.OpportunityId = source;
                Input.Title = row.Title;
                Input.Description = row.Demand.Length <= 1600 ? row.Demand : row.Demand[..1600];
            }
        }
        await OptionsAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.RequireQuotes(manage: true);
        Id = id;
        try
        {
            if (Input.ValidityDays is < 0 or > 3650) throw new Tonni.Application.InvalidData("Informe de 0 a 3650 dias de validade.");
            var validUntil = Input.ValidityDays is int days ? ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(days) : Input.ValidUntil;
            if (!ModelState.IsValid || !validUntil.HasValue) throw new Tonni.Application.InvalidData("Confira os dados e a validade do orçamento.");
            var items = Input.Items.Select(item => new ClimateQuoteItem(item.Kind, item.Description ?? "",
                CommercialNumber.Parse(item.Quantity, "Quantidade"), CommercialNumber.Parse(item.UnitPrice, "Preço unitário"), item.StockPartId, ServiceId: item.ServiceId)).ToArray();
            var key = await service.SaveQuoteAsync(id, new(Input.Operation, Input.ClientId, Input.OpportunityId, Input.EquipmentId, Input.Title, Input.Description,
                items, OptionalNumber(Input.Discount, "Desconto"), OptionalNumber(Input.Surcharge, "Acréscimo"), validUntil.Value, Input.Payment,
                Input.Terms, Input.InternalNotes, Input.Warranty, Input.Destination, Input.ExecutionDay, Input.TechnicianId, Input.AutoOrder, Input.Version,
                Input.PlaceId, Input.ExecutionTime, Input.PaymentTerms, Input.CustomerNotes), ct);
            return Saved("/ClimateQuotes", key, "Orçamento salvo.");
        }
        catch (Tonni.Application.InvalidData error) { await OptionsAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OptionsAsync(ct); return FormError(error.Message, 409); }
    }

    private static decimal OptionalNumber(string? text, string label) => string.IsNullOrWhiteSpace(text) ? 0m : CommercialNumber.Parse(text, label);

    private async Task OptionsAsync(CancellationToken ct)
    {
        Clients = await service.ClientsAsync(ct);
        Assets = await service.AssetsAsync(ct);
        Places = await service.QuotePlacesAsync(ct);
        Parts = await service.QuotePartsAsync(ct);
        Services = await service.QuoteServiceOptionsAsync(ct);
        Technicians = await service.TechniciansAsync(ct);
        if (Input.OpportunityId is Guid id) Opportunity = await service.OpportunityAsync(id, ct);
        if (Input.Items.Count == 0) Input.Items.Add(new());
    }
}
