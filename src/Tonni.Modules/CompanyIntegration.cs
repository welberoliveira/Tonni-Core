namespace Tonni.Modules;

public sealed class CompanyIntegration : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid CreateOperation { get; set; }
    public string Connector { get; set; } = "";
    public string Environment { get; set; } = "";
    public string Reference { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    public DateTimeOffset Updated { get; set; }
}

public sealed class IntegrationCheck : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid IntegrationId { get; set; }
    public Guid ActorId { get; set; }
    public Guid OperationId { get; set; }
    public Guid? PreviousId { get; set; }
    public string Actor { get; set; } = "";
    public string Environment { get; set; } = "";
    public int Version { get; set; }
    public string Result { get; set; } = "";
    public DateTimeOffset Requested { get; set; }
    public DateTimeOffset? Finished { get; set; }
    public DateTimeOffset? NextAttempt { get; set; }
}

public sealed class IntegrationAttempt : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid IntegrationId { get; set; }
    public Guid CheckId { get; set; }
    public int Number { get; set; }
    public DateTimeOffset Time { get; set; }
    public string Result { get; set; } = "";
    public string Message { get; set; } = "";
}
