namespace Tonni.Modules;

public sealed class SecurityPmocDraft : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PlanId { get; set; }
    public Guid SiteId { get; set; }
    public Guid SystemId { get; set; }
    public string Responsible { get; set; } = "";
    public string Registration { get; set; } = "";
    public string Art { get; set; } = "";
    public string EquipmentJson { get; set; } = "[]";
    public string Notes { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class SecurityPmocEdition : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PlanId { get; set; }
    public int Number { get; set; }
    public int DraftVersion { get; set; }
    public int PlanVersion { get; set; }
    public string Fingerprint { get; set; } = "";
    public Guid AuthorId { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset Issued { get; set; }
    public byte[] Content { get; set; } = [];
}
