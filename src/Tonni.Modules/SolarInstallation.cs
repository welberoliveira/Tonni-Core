namespace Tonni.Modules;

public sealed class SolarInstallationTask : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid AssignedId { get; set; }
    public ushort Number { get; set; }
    public int Version { get; set; } = 1;
    public string Title { get; set; } = "";
    public string Team { get; set; } = "";
    public DateTimeOffset Starts { get; set; }
    public DateTimeOffset Ends { get; set; }
    public string Checklist { get; set; } = "";
    public string Report { get; set; } = "";
    public DateTimeOffset? Completed { get; set; }
    public Guid? CompletedBy { get; set; }
    public Guid? CompletionEventId { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public string? Cancellation { get; set; }
    public string CreateHash { get; set; } = "";
}

public sealed class SolarInstallationPhoto : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid TaskId { get; set; }
    public int Position { get; set; }
    public string Name { get; set; } = "";
    public string Media { get; set; } = "";
    public byte[] Content { get; set; } = [];
}
