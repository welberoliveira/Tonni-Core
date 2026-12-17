namespace Tonni.Modules;

public sealed class SstPpeLot : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public bool IsPpe { get; set; } = true;
    public string Approval { get; set; } = "";
    public string Batch { get; set; } = "";
    public DateOnly? Expiry { get; set; }
    public int Balance { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstPpeDelivery : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public Guid OperationId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid LotId { get; set; }
    public Guid? ProjectId { get; set; }
    public string? ProjectLabel { get; set; }
    public Guid? ExchangeOfId { get; set; }
    public Guid? KitIssueId { get; set; }
    public Guid AuthorId { get; set; }
    public string Author { get; set; } = "";
    public string Worker { get; set; } = "";
    public string Registration { get; set; } = "";
    public string Establishment { get; set; } = "";
    public Guid? ThirdPartyId { get; set; }
    public string? ThirdPartyName { get; set; }
    public string Equipment { get; set; } = "";
    public bool IsPpe { get; set; } = true;
    public string Approval { get; set; } = "";
    public string Batch { get; set; } = "";
    public int Quantity { get; set; }
    public DateOnly DeliveredOn { get; set; }
    public DateOnly? ReplacementOn { get; set; }
    public string Status { get; set; } = "Aguardando confirmação";
    public string ReceivedBy { get; set; } = "";
    public string ConfirmedBy { get; set; } = "";
    public DateTimeOffset? ConfirmedAt { get; set; }
    public string ClosedBy { get; set; } = "";
    public DateTimeOffset? ClosedAt { get; set; }
    public string CloseNote { get; set; } = "";
    public bool ReturnedToStock { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SstPpeMovement : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid LotId { get; set; }
    public Guid? DeliveryId { get; set; }
    public Guid OperationId { get; set; }
    public string Kind { get; set; } = "";
    public int Quantity { get; set; }
    public int BalanceAfter { get; set; }
    public string Note { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SstPpeKit : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstPpeKitItem : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid KitId { get; set; }
    public Guid LotId { get; set; }
    public int Quantity { get; set; }
}

public sealed class SstPpeKitIssue : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public Guid KitId { get; set; }
    public Guid? ProjectId { get; set; }
    public string KitName { get; set; } = "";
    public int KitVersion { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid AuthorId { get; set; }
    public DateOnly DeliveredOn { get; set; }
    public DateTimeOffset ConfirmedAt { get; set; }
    public string Receiver { get; set; } = "";
}
