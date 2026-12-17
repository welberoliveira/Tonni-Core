namespace Tonni.Modules;

public sealed class PestEquipment : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ResponsibleId { get; set; }
    public ushort Number { get; set; }
    public string Identification { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Notes { get; set; } = "";
    public DateOnly? NextReview { get; set; }
    public bool Ready { get; set; } = true;
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class PestEquipmentReview : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EquipmentId { get; set; }
    public Guid ActorId { get; set; }
    public string Actor { get; set; } = "";
    public DateOnly ReviewedOn { get; set; }
    public DateOnly? NextReview { get; set; }
    public bool Ready { get; set; }
    public string Notes { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class PestEquipmentUse : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EquipmentId { get; set; }
    public Guid OrderId { get; set; }
    public Guid AccountId { get; set; }
    public Guid IssuerId { get; set; }
    public Guid? ReturnOperationId { get; set; }
    public Guid? ReturnedById { get; set; }
    public string Equipment { get; set; } = "";
    public string Kind { get; set; } = "";
    public ushort EquipmentNumber { get; set; }
    public ushort OrderNumber { get; set; }
    public string Technician { get; set; } = "";
    public string Issuer { get; set; } = "";
    public string? ReturnedBy { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset? ReturnedAt { get; set; }
    public bool ReturnBlocked { get; set; }
    public string ReturnNotes { get; set; } = "";
}
