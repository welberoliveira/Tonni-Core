namespace Tonni.Modules;

public interface ISstActiveRecord : IBranchRecord
{
    Guid Id { get; }
    bool Active { get; set; }
    int Version { get; set; }
}

public sealed class SstEstablishment : ISstActiveRecord
{
    public const int InspectionReportEmailsLimit = 2000;
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public string Name { get; set; } = "";
    public string TaxId { get; set; } = "";
    public string Address { get; set; } = "";
    public string? StateCode { get; set; }
    public string Responsible { get; set; } = "";
    public string? InspectionReportEmails { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstThirdParty : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Name { get; set; } = "";
    public string TaxId { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstRole : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public string Sector { get; set; } = "";
    public string Name { get; set; } = "";
    public string Cbo { get; set; } = "";
    public string Description { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstWorker : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid RoleId { get; set; }
    public DateOnly? AdmittedOn { get; set; }
    public string Employment { get; set; } = "";
    public Guid? ThirdPartyId { get; set; }
    public Guid? ThirdPartyAuthorId { get; set; }
    public bool Supervisor { get; set; }
    public string? BiometricStatus { get; set; }
    public string? CpfHash { get; set; }
    public string? ProtectedBirthDate { get; set; }
}

public sealed class SstWorkerCpfKey : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string ProtectedKey { get; set; } = "";
}

public sealed class SstGroup : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid? ExternalEnvironmentId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Name { get; set; } = "";
    public string Environment { get; set; } = "";
    public string? AdditionalEnvironments { get; set; }
    public string Notes { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstExternalEnvironment : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Address { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstGroupRole : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid GroupId { get; set; }
    public Guid RoleId { get; set; }
}

public sealed class SstGroupWorker : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid GroupId { get; set; }
    public Guid WorkerId { get; set; }
}

public sealed class SstOrderExposure : IBranchRecord
{
    public Guid OrderId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid GroupId { get; set; }
    public string Snapshot { get; set; } = "";
}

public sealed class SstWorkerImport : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid ActorId { get; set; }
    public ushort Number { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public int Inserted { get; set; }
    public int Linked { get; set; }
    public int Unchanged { get; set; }
    public string Result { get; set; } = "";
}

public sealed class SstGroupImport : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ActorId { get; set; }
    public ushort Number { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public string Result { get; set; } = "";
}

public sealed class SstWorkerTransfer : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SourceEstablishmentId { get; set; }
    public Guid DestinationEstablishmentId { get; set; }
    public Guid ActorId { get; set; }
    public ushort Number { get; set; }
    public string Source { get; set; } = "";
    public string Destination { get; set; } = "";
    public string Author { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SstWorkerTransferItem : IBranchRecord
{
    public Guid SourceWorkerId { get; set; }
    public Guid DestinationWorkerId { get; set; }
    public Guid TransferId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SourceEstablishmentId { get; set; }
    public Guid DestinationEstablishmentId { get; set; }
    public string Name { get; set; } = "";
    public string SourceRegistration { get; set; } = "";
    public string DestinationRegistration { get; set; } = "";
    public string DestinationRole { get; set; } = "";
    public string Employment { get; set; } = "";
    public string? ThirdPartyName { get; set; }
    public DateOnly? Admission { get; set; }
}
