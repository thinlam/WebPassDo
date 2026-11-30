using PassDo.Domain.Entities;
using PassDo.Infrastructure.Persistence;

namespace PassDo.UnitTests.Orders;

internal static class TestAttachments
{
    public static async Task<Guid> AddAsync(PassDoDbContext db, Guid orderId, Guid uploaderId, string kind = AttachmentKinds.PaymentProof)
    {
        var attachment = new Attachment { OrderId = orderId, UploaderId = uploaderId, Kind = kind, ContentType = "image/png", Content = [1] };
        db.Attachments.Add(attachment);
        await db.SaveChangesAsync();
        return attachment.Id;
    }
}
