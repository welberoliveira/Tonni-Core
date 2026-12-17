namespace Tonni.Modules;

public sealed class SecurityFleetVehicle : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public Guid OperationId { get; set; }
    public string Plate { get; set; } = "";
    public string Name { get; set; } = "";
    public string Model { get; set; } = "";
    public string Note { get; set; } = "";
    public int InitialOdometer { get; set; }
    public int Odometer { get; set; }
    public DateOnly? LastReadingOn { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SecurityFleetUse : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public Guid OperationId { get; set; }
    public Guid VehicleId { get; set; }
    public Guid DriverId { get; set; }
    public Guid? OrderId { get; set; }
    public DateOnly Day { get; set; }
    public int InitialOdometer { get; set; }
    public int? FinalOdometer { get; set; }
    public DateOnly? EndedOn { get; set; }
    public string Note { get; set; } = "";
    public bool Cancelled { get; set; }
    public string CancellationReason { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class SecurityFleetServiceRecord : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public Guid OperationId { get; set; }
    public Guid VehicleId { get; set; }
    public string Kind { get; set; } = "";
    public string Note { get; set; } = "";
    public DateOnly Day { get; set; }
    public int? Odometer { get; set; }
    public decimal? Liters { get; set; }
    public decimal? Cost { get; set; }
    public DateOnly? CompletedOn { get; set; }
    public int? CompletedOdometer { get; set; }
    public string CompletionNote { get; set; } = "";
    public bool Cancelled { get; set; }
    public string CancellationReason { get; set; } = "";
    public int Version { get; set; } = 1;
}
