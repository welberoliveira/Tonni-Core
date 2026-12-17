namespace Tonni.Modules;

public sealed class ClimatePart : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? ClientUnitId { get; set; }
    public Guid? ModelId { get; set; }
    public Guid? ProductSourceId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Name { get; set; } = "";
    public string Location { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Supplier { get; set; } = "";
    public decimal Balance { get; set; }
    public decimal? UnitCost { get; set; }
    public int Version { get; set; } = 1;
    public bool Active { get; set; } = true;
}

public sealed class ClimateStockMovement : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PartId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? EventId { get; set; }
    public Guid? ReturnOf { get; set; }
    public Guid ActorId { get; set; }
    public string Kind { get; set; } = "";
    public string Note { get; set; } = "";
    public string? LocationSnapshot { get; set; }
    public string? WithdrawalRequestHash { get; set; }
    public string? RegistrationRequestHash { get; set; }
    public decimal Quantity { get; set; }
    public decimal BalanceAfter { get; set; }
    public decimal? UnitCost { get; set; }
    public DateTimeOffset Created { get; set; }
}
