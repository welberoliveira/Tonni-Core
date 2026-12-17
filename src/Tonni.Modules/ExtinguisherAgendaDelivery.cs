using System.Text.Json.Serialization;

namespace Tonni.Modules;

public sealed class ExtinguisherAgendaDelivery : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid AppointmentId { get; set; }
    public Guid JobId { get; set; }
    public Guid ActorId { get; set; }
    public Guid RecipientId { get; set; }
    public int RecipientVersion { get; set; }
    public int AppointmentVersion { get; set; }
    public int OrderVersion { get; set; }
    public int ClientVersion { get; set; }
    public int UnitVersion { get; set; }
    public DateTimeOffset Requested { get; set; }
    public DateTimeOffset? Sent { get; set; }
    [JsonIgnore] public string ProtectedRecipient { get; set; } = "";
    [JsonIgnore] public byte[] Pdf { get; set; } = [];
}
