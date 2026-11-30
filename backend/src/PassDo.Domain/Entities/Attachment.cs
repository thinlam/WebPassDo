using PassDo.Domain.Common;

namespace PassDo.Domain.Entities;

/// <summary>A private file belonging to an order. Stored in the database so it is never publicly served (BR-SEC-12).</summary>
public class Attachment : BaseEntity
{
    public Guid OrderId { get; set; }
    public Guid UploaderId { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public byte[] Content { get; set; } = Array.Empty<byte>();

    public Order Order { get; set; } = null!;
}

public static class AttachmentKinds
{
    public const string PaymentProof = "PaymentProof";
    public const string RefundProof = "RefundProof";
    public const string Evidence = "Evidence";

    public static string Url(Guid id) => $"/api/attachments/{id}";
}
