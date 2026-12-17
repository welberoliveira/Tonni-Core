namespace Tonni.Modules;

public sealed class ClimateSensor : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RoomId { get; set; }
    public Guid? EquipmentId { get; set; }
    public string Name { get; set; } = "";
    public string Connection { get; set; } = "";
    public string Hardware { get; set; } = "";
    public string Unit { get; set; } = "°C";
    public decimal? Setpoint { get; set; }
    public decimal Minimum { get; set; }
    public decimal Maximum { get; set; }
    public decimal Offset { get; set; }
    public int Precision { get; set; }
    public int SampleMinutes { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    public DateTimeOffset? LastEvaluated { get; set; }
}

public sealed class ClimateReading : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SensorId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset Measured { get; set; }
    public DateTimeOffset Received { get; set; }
    public decimal Raw { get; set; }
    public decimal Temperature { get; set; }
    public bool? EquipmentRunning { get; set; }
    public string Source { get; set; } = "";
    public bool Evaluated { get; set; }
}

public sealed class ClimateAlarmRule : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SensorId { get; set; }
    public string Name { get; set; } = "";
    public decimal Minimum { get; set; }
    public decimal Maximum { get; set; }
    public int DelayMinutes { get; set; }
    public string Scenario { get; set; } = "fora-da-faixa";
    public decimal? Variation { get; set; }
    public Guid? MonitorOwnerId { get; set; }
    public DateTimeOffset? MonitorFrom { get; set; }
    public bool AutomaticOrder { get; set; }
    public Guid? AssigneeId { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    public string? Direction { get; set; }
    public DateTimeOffset? OutsideSince { get; set; }
}

public sealed class ClimateAlarm : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RuleId { get; set; }
    public Guid? ReadingId { get; set; }
    public Guid? OrderId { get; set; }
    public string RuleName { get; set; } = "";
    public int RuleVersion { get; set; }
    public string Direction { get; set; } = "";
    public decimal Minimum { get; set; }
    public decimal Maximum { get; set; }
    public decimal? Temperature { get; set; }
    public string Unit { get; set; } = "";
    public bool Simulated { get; set; }
    public DateTimeOffset OutsideSince { get; set; }
    public DateTimeOffset Triggered { get; set; }
    public DateTimeOffset? Ended { get; set; }
    public string? EndReason { get; set; }
    public DateTimeOffset? Acknowledged { get; set; }
    public Guid? AcknowledgedBy { get; set; }
    public string? Note { get; set; }
    public string? OrderIssue { get; set; }
    public string? AutomaticOrderDecision { get; set; }
    public string Scenario { get; set; } = "fora-da-faixa";
    public string? ScenarioEvidence { get; set; }
    public string? OrderDiagnosis { get; set; }
    public int Version { get; set; } = 1;
}
