namespace Tonni.Modules;

public sealed class ExtinguisherReceipt : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public string Origin { get; set; } = "";
    public string Site { get; set; } = "";
    public string Receiver { get; set; } = "";
    public DateOnly ReceivedOn { get; set; }
    public string? Notes { get; set; }
    public DateOnly? BatchedOn { get; set; }
    public string? BatchKeeper { get; set; }
    public DateOnly? ReleasedOn { get; set; }
}

public sealed class ExtinguisherReceiptItem : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid AssetId { get; set; }
    public string Serial { get; set; } = "";
    public string Description { get; set; } = "";
}

public sealed class ExtinguisherInspection : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid AssetId { get; set; }
    public Guid EventId { get; set; }
    public bool SealIntact { get; set; }
    public string Appearance { get; set; } = "";
    public string Gauge { get; set; } = "";
    public decimal? Pressure { get; set; }
    public string Result { get; set; } = "";
    public DateOnly? NextReview { get; set; }
    public string? Note { get; set; }
    public string? PhotoName { get; set; }
}

public sealed class ExtinguisherAppointment : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? SourceOrderId { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? InspectionEventId { get; set; }
    public Guid? TechnicianId { get; set; }
    public string Kind { get; set; } = "";
    public DateOnly Day { get; set; }
    public int? StartMinute { get; set; }
    public int? Duration { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ExtinguisherVisitGroup : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Title { get; set; } = "";
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public Guid TechnicianId { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ExtinguisherVisitState : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AppointmentId { get; set; }
    public Guid? GroupId { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public int ConfirmationVersion { get; set; }
}

public sealed class ExtinguisherRechargePlan : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid AssetId { get; set; }
    public Guid SourceOrderId { get; set; }
    public Guid InspectionEventId { get; set; }
    public Guid? TechnicianId { get; set; }
    public int Months { get; set; }
    public int AnchorDay { get; set; }
    public DateOnly NextDay { get; set; }
    public decimal? Price { get; set; }
    public string? Note { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class ExtinguisherRechargeOccurrence : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PlanId { get; set; }
    public Guid AppointmentId { get; set; }
    public DateOnly PlannedDay { get; set; }
    public decimal? Price { get; set; }
}

public sealed class WorkshopMaterial : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Batch { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Location { get; set; } = "";
    public string? Supplier { get; set; }
    public string? Brand { get; set; }
    public string? ProductType { get; set; }
    public decimal Balance { get; set; }
    public decimal? StockValue { get; set; }
    public decimal? SalePrice { get; set; }
    public decimal? PurchasePrice { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class WorkshopServiceItem : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid AssetId { get; set; }
    public Guid EventId { get; set; }
    public string Kind { get; set; } = "";
    public string? Work { get; set; }
    public string? Agent { get; set; }
    public decimal? Mass { get; set; }
    public DateOnly PerformedOn { get; set; }
    public string? Notes { get; set; }
}

public sealed class WorkshopMaterialMovement : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid MaterialId { get; set; }
    public Guid ActorId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? EventId { get; set; }
    public Guid? InventoryId { get; set; }
    public Guid? PurchaseReceiptId { get; set; }
    public string Kind { get; set; } = "";
    public string Reason { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal BalanceAfter { get; set; }
    public decimal? UnitCost { get; set; }
    public decimal? CostAmount { get; set; }
    public int MaterialVersion { get; set; }
    public DateTimeOffset Created { get; set; }
}

public sealed class WorkshopCount : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ActorId { get; set; }
    public ushort SequenceNumber { get; set; }
    public DateTimeOffset Created { get; set; }
    public string Reason { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public string? CategoryFilter { get; set; }
    public string? BrandFilter { get; set; }
}

public sealed class WorkshopCountItem : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid InventoryId { get; set; }
    public Guid MaterialId { get; set; }
    public string MaterialName { get; set; } = "";
    public string? Brand { get; set; }
    public decimal Expected { get; set; }
    public decimal Counted { get; set; }
    public int ExpectedVersion { get; set; }
}

public sealed class WorkshopSeal : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid AssetId { get; set; }
    public Guid EventId { get; set; }
    public Guid MaterialId { get; set; }
    public string Number { get; set; } = "";
    public string? AppliedNumber { get; set; }
    public DateOnly RegisteredOn { get; set; }
}
