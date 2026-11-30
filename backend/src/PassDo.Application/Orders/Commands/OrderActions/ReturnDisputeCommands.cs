using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PassDo.Application.Common.Exceptions;
using PassDo.Application.Orders.DTOs;
using PassDo.Domain.Constants;
using PassDo.Domain.Entities;
using PassDo.Domain.Enums;

namespace PassDo.Application.Orders.Commands.OrderActions;

public record RefundAccountInput(string BankName, string AccountNumber, string AccountHolderName);
public record RequestReturnCommand(Guid OrderId, string ReasonCode, string ReasonNote, IReadOnlyList<Guid> EvidenceIds, RefundAccountInput RefundAccount) : IRequest<OrderDetailDto>;
public record OpenDisputeCommand(Guid OrderId, string ReasonCode, string ReasonNote, IReadOnlyList<Guid> EvidenceIds, RefundAccountInput RefundAccount) : IRequest<OrderDetailDto>;
public record WithdrawReturnCommand(Guid OrderId) : IRequest<OrderDetailDto>;
public record AcceptReturnCommand(Guid OrderId) : IRequest<OrderDetailDto>;
public record RejectReturnCommand(Guid OrderId, string Reason) : IRequest<OrderDetailDto>;
public record ShipReturnCommand(Guid OrderId, string Carrier, string TrackingCode) : IRequest<OrderDetailDto>;
public record ConfirmReturnReceivedCommand(Guid OrderId) : IRequest<OrderDetailDto>;
public record ReportReturnIssueCommand(Guid OrderId, string Reason, IReadOnlyList<Guid> EvidenceIds) : IRequest<OrderDetailDto>;
public record AddEvidenceCommand(Guid OrderId, Guid? AttachmentId, string? Text) : IRequest<OrderDetailDto>;
public record ResolveDisputeCommand(Guid DisputeId, string Resolution, string ResolutionNote) : IRequest<OrderDetailDto>;

internal static class ReturnRules
{
    public static void Case<T>(AbstractValidator<T> v, Func<T, string> code, Func<T, string> note, Func<T, IReadOnlyList<Guid>> evidence,
        Func<T, RefundAccountInput> account, string[] reasons)
    {
        v.RuleFor(x => code(x)).Must(c => reasons.Contains(c)).WithMessage("Lý do không hợp lệ.");
        v.RuleFor(x => note(x)).NotEmpty().WithMessage("Vui lòng mô tả vấn đề.").MaximumLength(1000);
        v.RuleFor(x => evidence(x)).NotEmpty().WithMessage("Vui lòng gửi ít nhất một ảnh bằng chứng.");
        v.RuleFor(x => account(x)).Must(a => a is not null
                && !string.IsNullOrWhiteSpace(a.BankName) && a.BankName.Length <= 150
                && !string.IsNullOrWhiteSpace(a.AccountNumber) && a.AccountNumber.Length <= 50
                && !string.IsNullOrWhiteSpace(a.AccountHolderName) && a.AccountHolderName.Length <= 200)
            .WithMessage("Vui lòng nhập tài khoản nhận hoàn tiền.");
    }
}

public class RequestReturnCommandValidator : AbstractValidator<RequestReturnCommand>
{
    public RequestReturnCommandValidator()
        => ReturnRules.Case(this, x => x.ReasonCode, x => x.ReasonNote, x => x.EvidenceIds, x => x.RefundAccount, ReturnReasons.Return);
}

public class OpenDisputeCommandValidator : AbstractValidator<OpenDisputeCommand>
{
    public OpenDisputeCommandValidator()
        => ReturnRules.Case(this, x => x.ReasonCode, x => x.ReasonNote, x => x.EvidenceIds, x => x.RefundAccount, ReturnReasons.Dispute);
}

public class RejectReturnCommandValidator : AbstractValidator<RejectReturnCommand>
{
    public RejectReturnCommandValidator() => RuleFor(x => x.Reason).NotEmpty().WithMessage("Vui lòng nhập lý do từ chối.").MaximumLength(1000);
}

public class ShipReturnCommandValidator : AbstractValidator<ShipReturnCommand>
{
    public ShipReturnCommandValidator()
    {
        RuleFor(x => x.Carrier).NotEmpty().WithMessage("Vui lòng nhập đơn vị vận chuyển.").MaximumLength(150);
        RuleFor(x => x.TrackingCode).NotEmpty().WithMessage("Vui lòng nhập mã vận đơn trả hàng.").MaximumLength(100);
    }
}

public class ReportReturnIssueCommandValidator : AbstractValidator<ReportReturnIssueCommand>
{
    public ReportReturnIssueCommandValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Vui lòng mô tả vấn đề.").MaximumLength(1000);
        RuleFor(x => x.EvidenceIds).NotEmpty().WithMessage("Vui lòng gửi ít nhất một ảnh bằng chứng.");
    }
}

public class AddEvidenceCommandValidator : AbstractValidator<AddEvidenceCommand>
{
    public AddEvidenceCommandValidator()
    {
        RuleFor(x => x.Text).MaximumLength(2000);
        RuleFor(x => x).Must(x => x.AttachmentId is not null || !string.IsNullOrWhiteSpace(x.Text))
            .WithMessage("Vui lòng gửi ảnh hoặc nội dung.");
    }
}

public class ResolveDisputeCommandValidator : AbstractValidator<ResolveDisputeCommand>
{
    public ResolveDisputeCommandValidator()
    {
        RuleFor(x => x.Resolution).Must(r => DisputeResolutions.All.Contains(r)).WithMessage("Kết quả phán quyết không hợp lệ.");
        RuleFor(x => x.ResolutionNote).NotEmpty().WithMessage("Vui lòng nhập lý do phán quyết.").MaximumLength(1000);
    }
}

public partial class OrderActionHandler :
    IRequestHandler<RequestReturnCommand, OrderDetailDto>,
    IRequestHandler<OpenDisputeCommand, OrderDetailDto>,
    IRequestHandler<WithdrawReturnCommand, OrderDetailDto>,
    IRequestHandler<AcceptReturnCommand, OrderDetailDto>,
    IRequestHandler<RejectReturnCommand, OrderDetailDto>,
    IRequestHandler<ShipReturnCommand, OrderDetailDto>,
    IRequestHandler<ConfirmReturnReceivedCommand, OrderDetailDto>,
    IRequestHandler<ReportReturnIssueCommand, OrderDetailDto>,
    IRequestHandler<AddEvidenceCommand, OrderDetailDto>,
    IRequestHandler<ResolveDisputeCommand, OrderDetailDto>
{
    public Task<OrderDetailDto> Handle(RequestReturnCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureBuyer(order);
            if (await _context.ReturnRequests.AnyAsync(x => x.OrderId == order.Id, ct))
            {
                throw new ConflictException("Đơn hàng này đã có yêu cầu trả hàng.");
            }

            OrderStateMachine.Resolve(order.Status, OrderAction.RequestReturn);
            EnsureInReturnWindow(order);
            await AddEvidenceFiles(order, request.EvidenceIds, ct);
            SaveRefundAccount(order, request.RefundAccount);
            _context.ReturnRequests.Add(new ReturnRequest
            {
                OrderId = order.Id,
                ReasonCode = request.ReasonCode,
                ReasonNote = request.ReasonNote.Trim(),
                SellerDueAt = _clock.UtcNow.AddHours(_policy.SellerReturnResponseHours)
            });
            ChangeStatus(order, OrderAction.RequestReturn, $"Người mua yêu cầu trả hàng: {request.ReasonNote.Trim()}");
        }, ct, afterSave: order => NotifySeller(order, NotificationTypes.ReturnRequested, "Người mua yêu cầu trả hàng",
            $"Đơn {order.OrderCode} - \"{ProductName(order)}\": vui lòng chấp nhận hoặc từ chối trong {_policy.SellerReturnResponseHours} giờ.", ct));

    public Task<OrderDetailDto> Handle(OpenDisputeCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureBuyer(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.OpenDispute);
            EnsureInReturnWindow(order);
            await AddEvidenceFiles(order, request.EvidenceIds, ct);
            SaveRefundAccount(order, request.RefundAccount);
            OpenCase(order, "Buyer", request.ReasonCode, request.ReasonNote);
            ChangeStatus(order, OrderAction.OpenDispute, $"Người mua mở khiếu nại: {request.ReasonNote.Trim()}");
        }, ct, afterSave: order => NotifyDisputeOpened(order, order.SellerId, ct));

    public Task<OrderDetailDto> Handle(WithdrawReturnCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureBuyer(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.WithdrawReturn);
            var ret = await RequireReturn(order, ct);
            ret.Status = ReturnStatuses.Withdrawn;
            ret.SellerDueAt = null;
            ChangeStatus(order, OrderAction.WithdrawReturn, "Người mua rút yêu cầu trả hàng.");
            order.AutoCompleteAt = _clock.UtcNow.AddHours(_policy.ReturnWithdrawGraceHours);
        }, ct, afterSave: order => NotifySeller(order, NotificationTypes.ReturnWithdrawn, "Yêu cầu trả hàng đã được rút",
            $"Người mua đã rút yêu cầu trả hàng của đơn {order.OrderCode}.", ct));

    public Task<OrderDetailDto> Handle(AcceptReturnCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureSellerOrAdmin(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.AcceptReturn);
            var ret = await RequireReturn(order, ct);
            ret.Status = ReturnStatuses.Accepted;
            ret.SellerDueAt = null;
            ret.ShipDueAt = _clock.UtcNow.AddDays(_policy.ReturnShipDeadlineDays);
            ChangeStatus(order, OrderAction.AcceptReturn, "Người bán chấp nhận trả hàng.");
        }, ct, afterSave: order => NotifyBuyer(order, NotificationTypes.ReturnAccepted, "Người bán chấp nhận trả hàng",
            $"Đơn {order.OrderCode}: hãy gửi hàng trả trong {_policy.ReturnShipDeadlineDays} ngày và nhập mã vận đơn.", ct));

    public Task<OrderDetailDto> Handle(RejectReturnCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureSellerOrAdmin(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.RejectReturn);
            var ret = await RequireReturn(order, ct);
            ret.Status = ReturnStatuses.Rejected;
            ret.SellerDueAt = null;
            OpenCase(order, "Seller", ret.ReasonCode, $"Người bán từ chối trả hàng: {request.Reason.Trim()}");
            ChangeStatus(order, OrderAction.RejectReturn, $"Người bán từ chối trả hàng: {request.Reason.Trim()}");
        }, ct, afterSave: order => NotifyDisputeOpened(order, order.BuyerId, ct));

    public Task<OrderDetailDto> Handle(ShipReturnCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureBuyer(order);
            if (order.Status != OrderStatus.Returning)
            {
                throw new ConflictException("Đơn hàng không ở trạng thái đang trả hàng.");
            }

            var ret = await RequireReturn(order, ct);
            ret.Status = ReturnStatuses.Shipped;
            ret.Carrier = request.Carrier.Trim();
            ret.TrackingCode = request.TrackingCode.Trim();
            ret.ShippedAt = _clock.UtcNow;
            order.UpdatedAt = _clock.UtcNow;
            AppendHistory(order, order.Status, order.Status, $"Người mua đã gửi trả: {ret.Carrier} {ret.TrackingCode}", "ReturnShipment");
        }, ct, afterSave: order => NotifySeller(order, NotificationTypes.ReturnAccepted, "Hàng trả đang được gửi về",
            $"Người mua đã gửi trả hàng của đơn {order.OrderCode}. Hãy xác nhận khi nhận được.", ct));

    public Task<OrderDetailDto> Handle(ConfirmReturnReceivedCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureSellerOrAdmin(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.ConfirmReturnReceived);
            var ret = await RequireReturn(order, ct);
            if (ret.ShippedAt is null)
            {
                throw new ConflictException("Người mua chưa nhập mã vận đơn trả hàng.");
            }

            ret.Status = ReturnStatuses.Received;
            OrderEffects.MarkRefundPending(order);
            ChangeStatus(order, OrderAction.ConfirmReturnReceived, "Người bán đã nhận hàng trả.");
        }, ct, afterSave: order => NotifyBuyer(order, NotificationTypes.ReturnReceived, "Người bán đã nhận hàng trả",
            $"Đơn {order.OrderCode}: người bán đã nhận lại hàng và sẽ hoàn tiền cho bạn.", ct));

    public Task<OrderDetailDto> Handle(ReportReturnIssueCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureSellerOrAdmin(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.ReportReturnIssue);
            var ret = await RequireReturn(order, ct);
            await AddEvidenceFiles(order, request.EvidenceIds, ct);
            OpenCase(order, "Seller", ret.ReasonCode, request.Reason);
            ChangeStatus(order, OrderAction.ReportReturnIssue, $"Người bán báo vấn đề với hàng trả: {request.Reason.Trim()}");
        }, ct, afterSave: order => NotifyDisputeOpened(order, order.BuyerId, ct));

    public Task<OrderDetailDto> Handle(AddEvidenceCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            if (!IsParticipant(order))
            {
                throw new ForbiddenException("Bạn không có quyền gửi bằng chứng cho đơn này.");
            }

            if (order.Status is not (OrderStatus.ReturnRequested or OrderStatus.Returning or OrderStatus.Disputed))
            {
                throw new ConflictException("Đơn hàng không có yêu cầu trả hàng hoặc khiếu nại đang mở.");
            }

            if (request.AttachmentId is { } id)
            {
                await AddEvidenceFiles(order, [id], ct, request.Text);
            }
            else
            {
                await EnsureEvidenceRoom(order, 1, ct);
                _context.OrderEvidences.Add(NewEvidence(order, null, request.Text));
            }

            order.UpdatedAt = _clock.UtcNow;
            AppendHistory(order, order.Status, order.Status, "Đã bổ sung bằng chứng.", "AddEvidence");
        }, ct);

    public async Task<OrderDetailDto> Handle(ResolveDisputeCommand request, CancellationToken ct)
    {
        if (!IsAdmin())
        {
            throw new ForbiddenException("Chỉ quản trị viên được phán quyết khiếu nại.");
        }

        var orderId = await _context.Disputes.Where(x => x.Id == request.DisputeId)
            .Select(x => (Guid?)x.OrderId).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy khiếu nại.");
        _adminReason = request.ResolutionNote.Trim();

        return await Transition(orderId, async order =>
        {
            // An admin who is a party to the order must not judge it.
            if (order.BuyerId == _currentUser.UserId || order.SellerId == _currentUser.UserId)
            {
                throw new ForbiddenException("Bạn không thể phán quyết đơn hàng của chính mình.");
            }

            var dispute = await _context.Disputes.FirstAsync(x => x.Id == request.DisputeId, ct);
            if (dispute.Status != DisputeStatuses.Open || order.Status != OrderStatus.Disputed)
            {
                throw new ConflictException("Khiếu nại này đã được giải quyết.");
            }

            dispute.Status = DisputeStatuses.Resolved;
            dispute.Resolution = request.Resolution;
            dispute.ResolutionNote = request.ResolutionNote.Trim();
            dispute.ResolvedByAdminId = _currentUser.UserId;
            dispute.ResolvedAt = _clock.UtcNow;
            var note = $"Quản trị viên phán quyết \"{ResolutionLabel(request.Resolution)}\": {dispute.ResolutionNote}";

            switch (request.Resolution)
            {
                case DisputeResolutions.SellerWins:
                    await OrderEffects.MarkSoldAsync(_context, order, ct);
                    order.CompletedAt = _clock.UtcNow;
                    ChangeStatus(order, OrderAction.DisputeSellerWins, note);
                    break;
                case DisputeResolutions.ReturnAndRefund:
                    var ret = await _context.ReturnRequests.FirstOrDefaultAsync(x => x.OrderId == order.Id, ct);
                    if (ret is null)
                    {
                        ret = new ReturnRequest { OrderId = order.Id, ReasonCode = dispute.ReasonCode, ReasonNote = dispute.ReasonNote };
                        _context.ReturnRequests.Add(ret);
                    }

                    ret.Status = ReturnStatuses.Accepted;
                    ret.ShippedAt = null;
                    ret.Carrier = null;
                    ret.TrackingCode = null;
                    ret.ShipDueAt = _clock.UtcNow.AddDays(_policy.ReturnShipDeadlineDays);
                    ChangeStatus(order, OrderAction.DisputeReturnAndRefund, note);
                    break;
                default:
                    // RefundOnly: the order stays Disputed until the money is confirmed back (T33).
                    OrderEffects.MarkRefundPending(order);
                    order.UpdatedAt = _clock.UtcNow;
                    AppendHistory(order, order.Status, order.Status, note, "ResolveRefundOnly");
                    break;
            }
        }, ct, afterSave: async order =>
        {
            foreach (var userId in new[] { order.BuyerId, order.SellerId })
            {
                await _notifications.NotifyAsync(userId, NotificationTypes.DisputeResolved, "Khiếu nại đã được giải quyết",
                    $"Đơn {order.OrderCode}: {ResolutionLabel(request.Resolution)}. Lý do: {request.ResolutionNote.Trim()}",
                    order.Id, "Order", $"/orders/{order.Id}", ct);
            }
        });
    }

    private static string ResolutionLabel(string resolution) => resolution switch
    {
        DisputeResolutions.SellerWins => "Người bán đúng",
        DisputeResolutions.ReturnAndRefund => "Trả hàng rồi hoàn tiền",
        _ => "Hoàn tiền, không cần trả hàng"
    };

    private void EnsureInReturnWindow(Order order)
    {
        if (order.DeliveredAt is null || _clock.UtcNow > order.DeliveredAt.Value.AddDays(_policy.ReturnWindowDays))
        {
            throw new ConflictException("Đã quá thời hạn yêu cầu trả hàng.");
        }
    }

    private async Task<ReturnRequest> RequireReturn(Order order, CancellationToken ct)
        => await _context.ReturnRequests.FirstOrDefaultAsync(x => x.OrderId == order.Id, ct)
            ?? throw new ConflictException("Đơn hàng không có yêu cầu trả hàng.");

    private static void SaveRefundAccount(Order order, RefundAccountInput account)
    {
        order.RefundBankName = account.BankName.Trim();
        order.RefundAccountNumber = account.AccountNumber.Trim();
        order.RefundAccountHolder = account.AccountHolderName.Trim();
    }

    private void OpenCase(Order order, string openedBy, string reasonCode, string note)
        => _context.Disputes.Add(new Dispute
        {
            OrderId = order.Id,
            OpenedByType = openedBy,
            ReasonCode = reasonCode,
            ReasonNote = note.Trim(),
            ResolveDueAt = _clock.UtcNow.AddDays(_policy.DisputeResolveSlaDays)
        });

    private OrderEvidence NewEvidence(Order order, Guid? attachmentId, string? text)
        => new()
        {
            OrderId = order.Id,
            UserId = _currentUser.UserId!.Value,
            Role = ActorType(order),
            AttachmentId = attachmentId,
            Text = text?.Trim()
        };

    private async Task EnsureEvidenceRoom(Order order, int adding, CancellationToken ct)
    {
        var userId = _currentUser.UserId!.Value;
        var existing = await _context.OrderEvidences.CountAsync(x => x.OrderId == order.Id && x.UserId == userId, ct);
        if (existing + adding > _policy.EvidenceMaxFiles)
        {
            throw new ConflictException($"Mỗi bên chỉ được gửi tối đa {_policy.EvidenceMaxFiles} bằng chứng.");
        }
    }

    private async Task AddEvidenceFiles(Order order, IReadOnlyList<Guid> ids, CancellationToken ct, string? text = null)
    {
        var distinct = ids.Distinct().ToList();
        await EnsureEvidenceRoom(order, distinct.Count, ct);
        foreach (var id in distinct)
        {
            await EnsureOwnAttachment(order, id, AttachmentKinds.Evidence, ct);
            _context.OrderEvidences.Add(NewEvidence(order, id, text));
        }
    }

    private async Task NotifyDisputeOpened(Order order, Guid otherParty, CancellationToken ct)
    {
        var recipients = await _context.Users.Where(x => x.Role == UserRole.Admin).Select(x => x.Id).ToListAsync(ct);
        recipients.Add(otherParty);
        foreach (var userId in recipients.Distinct())
        {
            await _notifications.NotifyAsync(userId, NotificationTypes.DisputeOpened, "Có khiếu nại mới",
                $"Đơn {order.OrderCode} - \"{ProductName(order)}\" đang được khiếu nại. Hãy bổ sung bằng chứng.",
                order.Id, "Order", $"/orders/{order.Id}", ct);
        }
    }
}
