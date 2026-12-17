namespace Tonni.Modules;

public sealed class SolarConnection : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ProjectId { get; set; }
    public ushort Number { get; set; }
    public int Version { get; set; } = 1;
    public string Distributor { get; set; } = "";
    public string Protocol { get; set; } = "";
    public DateOnly? Day { get; set; }
    public string Notes { get; set; } = "";
    public string Status { get; set; } = "";
    public string? FileName { get; set; }
    public string? FileMedia { get; set; }
    public byte[]? FileContent { get; set; }
    public Guid? RegisteredEventId { get; set; }
    public string CreateHash { get; set; } = "";
}

public sealed class SolarConnectionEntry : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ConnectionId { get; set; }
    public int Version { get; set; }
    public int Attempt { get; set; }
    public string Action { get; set; } = "";
    public string Protocol { get; set; } = "";
    public DateOnly Day { get; set; }
    public string Notes { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Recorded { get; set; }
    public string? FileName { get; set; }
    public string? FileMedia { get; set; }
    public byte[]? FileContent { get; set; }
    public string Documents { get; set; } = "[]";
    public string RequestHash { get; set; } = "";
}
