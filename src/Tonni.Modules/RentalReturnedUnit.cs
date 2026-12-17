namespace Tonni.Modules;

public sealed class RentalReturnedUnit : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ReturnEventId { get; set; }
    public Guid? InspectionEventId { get; set; }
    public DateOnly ReturnedOn { get; set; }
    public DateOnly ExpectedOn { get; set; }
    public string Condition { get; set; } = "";
    public bool CleaningRequired { get; set; }
    public string Destination { get; set; } = "";
    public string Notes { get; set; } = "";
}
