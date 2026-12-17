namespace Tonni.Modules;

public sealed class ClimateSitradConnection : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? ClientUnitId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public string Server { get; set; } = "";
    public string Username { get; set; } = "";
    public string ProtectedPassword { get; set; } = "";
    public string? CertificateSha256 { get; set; }
    public bool Active { get; set; } = true;
    public string? CollectorKeyHash { get; set; }
    public Guid? CollectorOwnerId { get; set; }
    public DateTimeOffset? LastContactAt { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateSitradPoint : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SensorId { get; set; }
    public Guid ConnectionId { get; set; }
    public int Instrument { get; set; }
    public string Channel { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed record SitradCollectorPoint(Guid Sensor, int Instrument, string Channel, string Unit, int SampleMinutes);
public sealed record SitradCollectorConfiguration(string Server, string Username, string Password, string? CertificateSha256, IReadOnlyList<SitradCollectorPoint> Points)
{
    public override string ToString() => $"Configuração Sitrad com {Points.Count} ponto(s).";
}
