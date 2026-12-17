using System.Text.Json.Serialization;

namespace Tonni.Modules;

public sealed class SstCertificate : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid RecorderId { get; set; }
    public Guid? EncounterId { get; set; }
    public Guid? AccidentId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Worker { get; set; } = "";
    public string Registration { get; set; } = "";
    public string Employer { get; set; } = "";
    public string Establishment { get; set; } = "";
    public string Sector { get; set; } = "";
    [JsonIgnore] public string? OccupationalSnapshot { get; set; }
    public string Kind { get; set; } = "";
    public string Issuer { get; set; } = "";
    public DateOnly? IssuedOn { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public bool CountsAsAbsence { get; set; }
    public string Classification { get; set; } = "";
    public string ClassificationGroup { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTimeOffset? ConfirmedAt { get; set; }
    public string CancellationReason { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class SstCertificateFile : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid CertificateId { get; set; }
    public Guid OperationId { get; set; }
    public string Name { get; set; } = "";
    public string MediaType { get; set; } = "";
    [JsonIgnore] public string ObjectKey { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
