namespace Tonni.Modules;

public sealed class ClimateOrderOpening : IBranchRecord
{
    public Guid OrderId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OperationId { get; set; }
    public Guid OpenedBy { get; set; }
    public string Submission { get; set; } = "";
    public Guid PlaceId { get; set; }
    public string Place { get; set; } = "";
    public Guid? RoomId { get; set; }
    public string? Room { get; set; }
    public string Category { get; set; } = "";
    public string Priority { get; set; } = "";
    public string Problem { get; set; } = "";
    public string Notes { get; set; } = "";
    public string? CommercialDetails { get; set; }
    public string? ServiceAddress { get; set; }
}
