namespace Tonni.Modules;

public sealed class ClimatePlace : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string? PostalCode { get; set; }
    public string? Street { get; set; }
    public string? Number { get; set; }
    public string? Complement { get; set; }
    public string? District { get; set; }
    public string? Phone { get; set; }
    public string? PreventiveMode { get; set; }
    public string? Observation { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string Contact { get; set; } = "";
    public string AccessNotes { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class ClimateRoom : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? PlaceId { get; set; }
    public string Name { get; set; } = "";
    public string Usage { get; set; } = "";
    public string? RoomType { get; set; }
    public int? FixedOccupants { get; set; }
    public int? FloatingOccupants { get; set; }
    public string? OutsideAir { get; set; }
    public decimal? TargetTemperature { get; set; }
    public decimal? MinimumTemperature { get; set; }
    public decimal? MaximumTemperature { get; set; }
    public decimal? TargetHumidity { get; set; }
    public decimal? Area { get; set; }
    public int? Occupants { get; set; }
    public string PmocNotes { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class ClimateReference : IBranchRecord
{
    public const string Manufacturer = "Fabricante";
    public const string EquipmentType = "Tipo";
    public static IReadOnlyList<string> DefaultTypes { get; } = ["Split", "Cassete", "Câmara fria", "Central", "Outro"];

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Category { get; set; } = "";
    public string Name { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;

    public bool IncludesInPmoc { get; set; } = true;
    public bool AutomaticallySuggestPlan { get; set; } = true;
    public Guid? SuggestedMaintenancePlanId { get; set; }

    public static IEnumerable<ClimateReference> TypesFor(Branch branch) => DefaultTypes.Select(name => new ClimateReference
    {
        CompanyId = branch.CompanyId, BranchId = branch.Id, Category = EquipmentType, Name = name
    });
}

public sealed class ClimateModelFavorite : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AccountId { get; set; }
    public Guid ModelId { get; set; }
}

public sealed class ClimateModel : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string? ModelCode { get; set; }
    public string Manufacturer { get; set; } = "";
    public Guid? ManufacturerId { get; set; }
    public string Kind { get; set; } = "";
    public Guid? EquipmentTypeId { get; set; }
    public int? Capacity { get; set; }
    public string Refrigerant { get; set; } = "";
    public string TechnicalNotes { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class ClimateEquipment : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RoomId { get; set; }
    public Guid ModelId { get; set; }
    public string Serial { get; set; } = "";
    public int? Capacity { get; set; }
    public decimal? MinimumTemperature { get; set; }
    public decimal? MaximumTemperature { get; set; }
    public string Refrigerant { get; set; } = "";
    public DateOnly? InstalledOn { get; set; }
    public ushort? TagNumber { get; set; }
    public DateOnly? WarrantyUntil { get; set; }
    public decimal? ReplacementEstimate { get; set; }
    public string? OperatingMode { get; set; }
    public string? Criticality { get; set; }
    public decimal? RatedCapacity { get; set; }
    public string? RatedUnit { get; set; }
    public string? AirFilter { get; set; }
    public string? Voltage { get; set; }
    public decimal? Current { get; set; }
    public string? Position { get; set; }
    public string? AdditionalFieldsJson { get; set; }
}

public sealed class ClimateOrderEquipment : IBranchRecord
{
    public Guid OrderId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EquipmentId { get; set; }
    public string Snapshot { get; set; } = "{}";
}

public sealed class ClimateContract : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public string Name { get; set; } = "";
    public string Scope { get; set; } = "";
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public int Months { get; set; }
    public decimal? MonthlyValue { get; set; }
    public int? BillingDay { get; set; }
    public Guid? BillingOwnerId { get; set; }
    public Guid? BillingJobId { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class ClimateContractRenewal : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ContractId { get; set; }
    public Guid AuthorId { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public decimal? MonthlyValue { get; set; }
    public string Reason { get; set; } = "";
    public string Author { get; set; } = "";
    public string Confirmation { get; set; } = "";
    public byte[] Pdf { get; set; } = [];
    public DateTimeOffset Confirmed { get; set; }
    public int Revision { get; set; }
}

public sealed class ClimateBill : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? ClientUnitId { get; set; }
    public Guid? ContractId { get; set; }
    public Guid? ContractRenewalId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? EventId { get; set; }
    public Guid? RecurrenceId { get; set; }
    public Guid? CommissionCostId { get; set; }
    public DateOnly? Competence { get; set; }
    public string Kind { get; set; } = "";
    public string ClientName { get; set; } = "";
    public string Description { get; set; } = "";
    public string? Note { get; set; }
    public Guid? InstallmentRootId { get; set; }
    public byte? InstallmentNumber { get; set; }
    public byte? InstallmentCount { get; set; }
    public string? SubmissionHash { get; set; }
    public string Category { get; set; } = "";
    public Guid? FinancialCategoryId { get; set; }
    public Guid? SupplierId { get; set; }
    public string SupplierName { get; set; } = "";
    public Guid? CostCenterId { get; set; }
    public string CostCenterName { get; set; } = "";
    public DateOnly IssuedOn { get; set; }
    public DateOnly DueOn { get; set; }
    public decimal Amount { get; set; }
    public decimal Settled { get; set; }
    public bool Automatic { get; set; }
    public bool HasMovement { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public string? CancelReason { get; set; }
    public ushort SequenceNumber { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateBillRecurrence : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? ClientUnitId { get; set; }
    public string Kind { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "";
    public Guid? FinancialCategoryId { get; set; }
    public Guid? SupplierId { get; set; }
    public string SupplierName { get; set; } = "";
    public Guid? CostCenterId { get; set; }
    public string CostCenterName { get; set; } = "";
    public decimal Amount { get; set; }
    public string Frequency { get; set; } = "";
    public int DueDay { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public Guid? OwnerId { get; set; }
    public Guid? JobId { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class ClimateSettlement : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid BillId { get; set; }
    public Guid? ReversesId { get; set; }
    public Guid? CashAccountId { get; set; }
    public DateOnly PaidOn { get; set; }
    public DateTimeOffset Created { get; set; }
    public decimal Amount { get; set; }
    public string Method { get; set; } = "";
    public string Note { get; set; } = "";
    public string Actor { get; set; } = "";
    public ushort SequenceNumber { get; set; }
}

public sealed class ClimateContractAsset : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ContractId { get; set; }
    public Guid EquipmentId { get; set; }
}

public sealed class ClimateRoutine : IBranchRecord
{
    public Guid? ProcedureId { get; set; }
    public Guid? PlanApplicationId { get; set; }
    public int? CalendarDays { get; set; }
    public int? UsageIntervalHours { get; set; }
    public decimal? MeterTarget { get; set; }
    public bool MeterDue { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EquipmentId { get; set; }
    public Guid? ContractId { get; set; }
    public Guid TechnicianId { get; set; }
    public string Name { get; set; } = "";
    public string Procedure { get; set; } = "";
    public DateOnly NextDay { get; set; }
    public int AnchorDay { get; set; }
    public int Months { get; set; }
    public bool Active { get; set; } = true;
    public Guid? AutomationOwnerId { get; set; }
    public Guid? AutomationJobId { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateRoutineRun : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RoutineId { get; set; }
    public Guid OrderId { get; set; }
    public DateOnly PlannedDay { get; set; }
    public int IntervalDays { get; set; }
    public int? UsageIntervalHours { get; set; }
    public string Name { get; set; } = "";
    public string Procedure { get; set; } = "";
    public string? Contract { get; set; }
    public bool Automatic { get; set; }
}

public sealed class ClimateVisit : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid TechnicianId { get; set; }
    public Guid? RoomId { get; set; }
    public string? Place { get; set; }
    public string? Room { get; set; }
    public string Kind { get; set; } = "";
    public DateTimeOffset Starts { get; set; }
    public DateTimeOffset Ends { get; set; }
    public string Note { get; set; } = "";
    public DateTimeOffset? Cancelled { get; set; }
    public int Version { get; set; } = 1;
}
