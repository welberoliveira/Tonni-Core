using System.Text.Json.Serialization;

namespace Tonni.Modules;

public sealed class SstEncounter : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid ProfessionalId { get; set; }
    public Guid RecorderId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Worker { get; set; } = "";
    public string Registration { get; set; } = "";
    public string Employer { get; set; } = "";
    public string Establishment { get; set; } = "";
    public Guid EstablishmentId { get; set; }
    public string Title { get; set; } = "";
    public DateOnly Day { get; set; }
    public string Professional { get; set; } = "";
    public string Credential { get; set; } = "";
    public string Note { get; set; } = "";
    public string Status { get; set; } = "";
    public string Labels { get; set; } = "";
    public string CancellationReason { get; set; } = "";
    public string ExamType { get; set; } = "";
    public DateOnly? ExamDay { get; set; }
    public Guid? ExamEventId { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SstEncounterBill : IBranchRecord
{
    public Guid EncounterId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ReceivableId { get; set; }
    public Guid OperationId { get; set; }
}

public sealed class SstEncounterFile : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EncounterId { get; set; }
    public Guid OperationId { get; set; }
    public string Name { get; set; } = "";
    public string MediaType { get; set; } = "";
    [JsonIgnore] public string ObjectKey { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
