using PassDo.Domain.Common;

namespace PassDo.Domain.Entities;

/// <summary>A buyer's request to send the item back (docs/business/06). One per order.</summary>
public class ReturnRequest : BaseEntity
{
    public Guid OrderId { get; set; }
    public string ReasonCode { get; set; } = string.Empty;
    public string ReasonNote { get; set; } = string.Empty;
    public string Status { get; set; } = ReturnStatuses.Requested;
    public DateTime? SellerDueAt { get; set; }
    public DateTime? ShipDueAt { get; set; }
    public DateTime? ShippedAt { get; set; }
    public string? Carrier { get; set; }
    public string? TrackingCode { get; set; }

    public Order Order { get; set; } = null!;
}

/// <summary>A conflict decided by an admin. At most one open per order.</summary>
public class Dispute : BaseEntity
{
    public Guid OrderId { get; set; }
    public string OpenedByType { get; set; } = string.Empty;
    public string ReasonCode { get; set; } = string.Empty;
    public string ReasonNote { get; set; } = string.Empty;
    public string Status { get; set; } = DisputeStatuses.Open;
    public string? Resolution { get; set; }
    public string? ResolutionNote { get; set; }
    public Guid? ResolvedByAdminId { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public DateTime ResolveDueAt { get; set; }

    public Order Order { get; set; } = null!;
}

/// <summary>Append-only proof attached to a return or dispute (BR-DSP-06).</summary>
public class OrderEvidence : BaseEntity
{
    public Guid OrderId { get; set; }
    public Guid UserId { get; set; }
    public string Role { get; set; } = string.Empty;
    public Guid? AttachmentId { get; set; }
    public string? Text { get; set; }

    public Order Order { get; set; } = null!;
}

/// <summary>Append-only trail of administrator actions (BR-SEC-04).</summary>
public class AuditLog : BaseEntity
{
    public Guid ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public Guid OrderId { get; set; }
    public string OldStatus { get; set; } = string.Empty;
    public string NewStatus { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}

public static class ReturnStatuses
{
    public const string Requested = "Requested";
    public const string Accepted = "Accepted";
    public const string Rejected = "Rejected";
    public const string Withdrawn = "Withdrawn";
    public const string Shipped = "Shipped";
    public const string Received = "Received";
    public const string Expired = "Expired";
}

public static class DisputeStatuses
{
    public const string Open = "Open";
    public const string Resolved = "Resolved";
}

public static class DisputeResolutions
{
    public const string SellerWins = "SellerWins";
    public const string ReturnAndRefund = "ReturnAndRefund";
    public const string RefundOnly = "RefundOnly";

    public static readonly string[] All = [SellerWins, ReturnAndRefund, RefundOnly];
}

public static class ReturnReasons
{
    public const string NotReceived = "NotReceived";

    /// <summary>Reasons that allow sending the item back; "changed my mind" is not one of them (OQ-02).</summary>
    public static readonly string[] Return = ["NotAsDescribed", "Damaged", "Counterfeit", "WrongItem", "Other"];

    public static readonly string[] Dispute = [NotReceived, "NotAsDescribed", "Damaged", "Counterfeit", "WrongItem", "Other"];
}
