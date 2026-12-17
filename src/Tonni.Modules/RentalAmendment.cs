namespace Tonni.Modules;

public sealed class RentalAmendment : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid BookingId { get; set; }
    public ushort Number { get; set; }
    public string Kind { get; set; } = "";
    public DateOnly PreviousEnd { get; set; }
    public DateOnly? NewEnd { get; set; }
    public string Reason { get; set; } = "";
    public decimal Extra { get; set; }
    public int Units { get; set; }
    public int Version { get; set; } = 1;
    public bool Archived { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Applied { get; set; }
    public Guid? AppliedBy { get; set; }
    public string? Author { get; set; }
    public string CreateHash { get; set; } = "";
}
