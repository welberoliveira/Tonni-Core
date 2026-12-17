using System.Text.Json.Serialization;

namespace Tonni.Modules;

public sealed class WorkshopAttachment : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid? AppointmentId { get; set; }
    public Guid? DeliveryStopId { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset Created { get; set; }
    public ushort Number { get; set; }
    public string FileName { get; set; } = "";
    public string MediaType { get; set; } = "";
    public int Length { get; set; }
    public string Description { get; set; } = "";
    [JsonIgnore] public string ObjectKey { get; set; } = "";
    [JsonIgnore] public string Digest { get; set; } = "";
    public bool Archived { get; set; }
    public int Version { get; set; } = 1;
}
