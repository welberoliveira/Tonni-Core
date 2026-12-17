using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateClientRegistrationFields
{
    public Guid Operation { get; set; }
    public string? PostalCode { get; set; }
    public string? Street { get; set; }
    public string? Number { get; set; }
    public string? Complement { get; set; }
    public string? District { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? SiteName { get; set; }
    public string? SiteNote { get; set; }
    public List<ClimateInitialEquipmentFields> Equipment { get; set; } = [];

    internal ClimateInitialClientInput Read(ClientInput client) => new(Operation, client,
        new(PostalCode, Street, Number, Complement, District, City, State), SiteName, SiteNote, Equipment.Select(row => row.Read()).ToArray());
}

public sealed class ClimateInitialEquipmentFields
{
    public Guid? ModelId { get; set; }
    public string? Manufacturer { get; set; }
    public string? Type { get; set; }
    public string? Model { get; set; }
    public string? Room { get; set; }
    public int? Capacity { get; set; }
    public string? Minimum { get; set; }
    public string? Maximum { get; set; }
    public int Quantity { get; set; } = 1;
    public string? Serial { get; set; }

    internal ClimateInitialEquipment Read() => new(ModelId, Manufacturer, Type, Model, Room, Capacity,
        ClimateMonitoringFields.Decimal(Minimum, "temperatura mínima"),
        ClimateMonitoringFields.Decimal(Maximum, "temperatura máxima"), Quantity, Serial);
}
