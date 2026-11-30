using MediatR;
using Microsoft.EntityFrameworkCore;
using PassDo.Application.Common.Exceptions;
using PassDo.Application.Common.Helpers;
using PassDo.Application.Common.Interfaces;
using PassDo.Application.Common.Options;
using PassDo.Domain.Constants;
using PassDo.Domain.Entities;

namespace PassDo.Application.Attachments;

public record UploadAttachmentCommand(Guid OrderId, string Kind, Stream Content, string ContentType) : IRequest<AttachmentDto>;
public record GetAttachmentQuery(Guid Id) : IRequest<AttachmentContent>;
public record AttachmentDto(Guid Id, string Kind, string Url);
public record AttachmentContent(byte[] Content, string ContentType);

public class AttachmentHandler :
    IRequestHandler<UploadAttachmentCommand, AttachmentDto>,
    IRequestHandler<GetAttachmentQuery, AttachmentContent>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;
    private readonly OrderPolicyOptions _policy;

    public AttachmentHandler(IApplicationDbContext context, ICurrentUserService currentUser, OrderPolicyOptions policy)
    {
        _context = context;
        _currentUser = currentUser;
        _policy = policy;
    }

    public async Task<AttachmentDto> Handle(UploadAttachmentCommand request, CancellationToken ct)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedException();
        var order = await _context.Orders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.OrderId, ct)
            ?? throw new NotFoundException("Order", request.OrderId);

        var allowed = request.Kind switch
        {
            AttachmentKinds.PaymentProof => order.BuyerId == userId,
            AttachmentKinds.RefundProof => order.SellerId == userId,
            AttachmentKinds.Evidence => order.BuyerId == userId || order.SellerId == userId,
            _ => throw new ValidationException("Loại tệp không hợp lệ.")
        };
        if (!allowed && !IsAdmin())
        {
            throw new ForbiddenException("Bạn không có quyền tải tệp này cho đơn hàng.");
        }

        using var buffer = new MemoryStream();
        await request.Content.CopyToAsync(buffer, ct);
        if (buffer.Length > _policy.ProofMaxSizeMB * 1024L * 1024L)
        {
            throw new ValidationException($"Tệp vượt quá {_policy.ProofMaxSizeMB} MB.");
        }

        if (!await ImageSignature.MatchesAsync(buffer, request.ContentType, ct))
        {
            throw new ValidationException("Tệp không phải ảnh hợp lệ (JPG, PNG, WEBP, GIF).");
        }

        var attachment = new Attachment
        {
            OrderId = order.Id,
            UploaderId = userId,
            Kind = request.Kind,
            ContentType = request.ContentType.ToLowerInvariant(),
            Content = buffer.ToArray()
        };
        _context.Attachments.Add(attachment);
        await _context.SaveChangesAsync(ct);

        return new AttachmentDto(attachment.Id, attachment.Kind, AttachmentKinds.Url(attachment.Id));
    }

    public async Task<AttachmentContent> Handle(GetAttachmentQuery request, CancellationToken ct)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedException();
        var found = await _context.Attachments.AsNoTracking()
            .Where(x => x.Id == request.Id)
            .Select(x => new { x.Content, x.ContentType, x.Order.BuyerId, x.Order.SellerId })
            .FirstOrDefaultAsync(ct);

        // Outsiders get the same 404 as a missing file so existence is not revealed.
        if (found is null || (found.BuyerId != userId && found.SellerId != userId && !IsAdmin()))
        {
            throw new NotFoundException("Không tìm thấy tệp.");
        }

        return new AttachmentContent(found.Content, found.ContentType);
    }

    private bool IsAdmin() => string.Equals(_currentUser.Role, Roles.Admin, StringComparison.OrdinalIgnoreCase);
}
