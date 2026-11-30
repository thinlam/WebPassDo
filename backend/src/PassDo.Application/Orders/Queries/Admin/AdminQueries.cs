using MediatR;
using Microsoft.EntityFrameworkCore;
using PassDo.Application.Common.Exceptions;
using PassDo.Application.Common.Interfaces;
using PassDo.Application.Common.Options;
using PassDo.Domain.Constants;
using PassDo.Domain.Entities;
using PassDo.Domain.Enums;

namespace PassDo.Application.Orders.Queries.Admin;

public record AdminDisputeDto(Guid Id, Guid OrderId, string OrderCode, string OrderStatus, string OpenedByType,
    string ReasonCode, string ReasonNote, string Status, string? Resolution, DateTime CreatedAt, DateTime ResolveDueAt, bool Overdue);

/// <summary>Orders stuck waiting on a party past the agreed time (known gaps L7 and L8).</summary>
public record AdminEscalationDto(Guid OrderId, string OrderCode, string Type, DateTime Since);

public record AdminAuditDto(DateTime At, Guid ActorUserId, string Action, Guid OrderId, string OldStatus, string NewStatus, string Reason);

public record GetAdminDisputesQuery(string? Status) : IRequest<IReadOnlyList<AdminDisputeDto>>;
public record GetAdminEscalationsQuery : IRequest<IReadOnlyList<AdminEscalationDto>>;
public record GetAuditLogsQuery(Guid? OrderId) : IRequest<IReadOnlyList<AdminAuditDto>>;

public class AdminQueryHandler :
    IRequestHandler<GetAdminDisputesQuery, IReadOnlyList<AdminDisputeDto>>,
    IRequestHandler<GetAdminEscalationsQuery, IReadOnlyList<AdminEscalationDto>>,
    IRequestHandler<GetAuditLogsQuery, IReadOnlyList<AdminAuditDto>>
{
    private const int Limit = 200;

    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _clock;
    private readonly OrderPolicyOptions _policy;

    public AdminQueryHandler(IApplicationDbContext context, ICurrentUserService currentUser, IDateTimeProvider clock, OrderPolicyOptions policy)
    {
        _context = context;
        _currentUser = currentUser;
        _clock = clock;
        _policy = policy;
    }

    public async Task<IReadOnlyList<AdminDisputeDto>> Handle(GetAdminDisputesQuery request, CancellationToken ct)
    {
        EnsureAdmin();
        var status = string.IsNullOrWhiteSpace(request.Status) ? DisputeStatuses.Open : request.Status;
        var now = _clock.UtcNow;
        var rows = await _context.Disputes.AsNoTracking()
            .Where(x => x.Status == status)
            .OrderBy(x => x.ResolveDueAt)
            .Take(Limit)
            .Select(x => new { Dispute = x, x.Order.OrderCode, OrderStatus = x.Order.Status })
            .ToListAsync(ct);

        return rows.Select(r => new AdminDisputeDto(
            r.Dispute.Id, r.Dispute.OrderId, r.OrderCode, r.OrderStatus.ToString(), r.Dispute.OpenedByType,
            r.Dispute.ReasonCode, r.Dispute.ReasonNote, r.Dispute.Status, r.Dispute.Resolution, r.Dispute.CreatedAt,
            r.Dispute.ResolveDueAt, r.Dispute.Status == DisputeStatuses.Open && r.Dispute.ResolveDueAt < now)).ToList();
    }

    public async Task<IReadOnlyList<AdminEscalationDto>> Handle(GetAdminEscalationsQuery request, CancellationToken ct)
    {
        EnsureAdmin();
        var proofCut = _clock.UtcNow.AddHours(-_policy.SellerPaymentConfirmSlaHours);
        var refundCut = _clock.UtcNow.AddDays(-_policy.RefundProofDueDays);

        var proofs = await _context.Orders.AsNoTracking()
            .Where(x => x.Status == OrderStatus.AwaitingPayment && x.PaymentStatus == PaymentStatus.AwaitingConfirmation
                        && x.UpdatedAt <= proofCut)
            .Take(Limit)
            .Select(x => new { x.Id, x.OrderCode, x.UpdatedAt, x.CreatedAt })
            .ToListAsync(ct);

        var refunds = await _context.Orders.AsNoTracking()
            .Where(x => x.PaymentStatus == PaymentStatus.RefundPending && x.Payment!.RefundProofSentAt == null
                        && x.UpdatedAt <= refundCut)
            .Take(Limit)
            .Select(x => new { x.Id, x.OrderCode, x.UpdatedAt, x.CreatedAt })
            .ToListAsync(ct);

        return proofs.Select(x => new AdminEscalationDto(x.Id, x.OrderCode, "PaymentProofPending", x.UpdatedAt ?? x.CreatedAt))
            .Concat(refunds.Select(x => new AdminEscalationDto(x.Id, x.OrderCode, "RefundOverdue", x.UpdatedAt ?? x.CreatedAt)))
            .OrderBy(x => x.Since)
            .ToList();
    }

    public async Task<IReadOnlyList<AdminAuditDto>> Handle(GetAuditLogsQuery request, CancellationToken ct)
    {
        EnsureAdmin();
        return await _context.AuditLogs.AsNoTracking()
            .Where(x => request.OrderId == null || x.OrderId == request.OrderId)
            .OrderByDescending(x => x.CreatedAt)
            .Take(Limit)
            .Select(x => new AdminAuditDto(x.CreatedAt, x.ActorUserId, x.Action, x.OrderId, x.OldStatus, x.NewStatus, x.Reason))
            .ToListAsync(ct);
    }

    private void EnsureAdmin()
    {
        if (!string.Equals(_currentUser.Role, Roles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            throw new ForbiddenException("Chỉ quản trị viên được truy cập.");
        }
    }
}
