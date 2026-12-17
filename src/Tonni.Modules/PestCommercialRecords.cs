using System.Text.Json.Serialization;

namespace Tonni.Modules;

public sealed class PestOpportunity : IPestServicePlaceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? PlaceId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Client { get; set; } = "";
    public string Contact { get; set; } = "";
    public string? Phone { get; set; }
    public string Origin { get; set; } = "";
    public Guid? SellerId { get; set; }
    public string? SellerName { get; set; }
    public string Site { get; set; } = "";
    public string Target { get; set; } = "";
    public string Demand { get; set; } = "";
    public DateOnly? FollowUp { get; set; }
    public string? LossReason { get; set; }
    public DateTimeOffset Created { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class PestConversation : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid OpportunityId { get; set; }
    public Guid OperationId { get; set; }
    public DateTimeOffset Occurred { get; set; }
    public DateTimeOffset Recorded { get; set; }
    public Guid ActorId { get; set; }
    public string ActorName { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Summary { get; set; } = "";
    public DateTimeOffset? Archived { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class PestQuote : IPestServicePlaceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? PlaceId { get; set; }
    public Guid? OpportunityId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? SellerId { get; set; }
    public string? SellerName { get; set; }
    public Guid OperationId { get; set; }
    public Guid? ConversionOperationId { get; set; }
    public ushort Number { get; set; }
    public string Client { get; set; } = "";
    public string Contact { get; set; } = "";
    public string Site { get; set; } = "";
    public string Target { get; set; } = "";
    public string Services { get; set; } = "";
    public string Frequency { get; set; } = "";
    public decimal? Amount { get; set; }
    [JsonIgnore] public decimal? EstimatedCost { get; set; }
    public DateOnly? ValidUntil { get; set; }
    public string Status { get; set; } = "";
    public string? DecisionNote { get; set; }
    public string? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public DateTimeOffset Created { get; set; }
    public int Version { get; set; } = 1;
}
