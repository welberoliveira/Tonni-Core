namespace Tonni.Modules;

public sealed class WorkApproval : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid OperationId { get; set; }
    public Guid RequesterId { get; set; }
    public string Requester { get; set; } = "";
    public int RequestVersion { get; set; }
    public int StageIndex { get; set; }
    public string Stage { get; set; } = "";
    public string Title { get; set; } = "";
    public string Rules { get; set; } = "[]";
    public bool Headquarters { get; set; }
    public DateTimeOffset Requested { get; set; }
    public string Values { get; set; } = "{}";
    public string? Evidence { get; set; }
    public bool? Approved { get; set; }
    public int? DecisionVersion { get; set; }
    public int? ResultStep { get; set; }
    public bool Completed { get; set; }
    public Guid? ReviewerId { get; set; }
    public string? Reviewer { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset? Decided { get; set; }
}
