using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PassDo.Application.Common.Exceptions;
using PassDo.Application.Orders.DTOs;
using PassDo.Domain.Constants;
using PassDo.Domain.Entities;
using PassDo.Domain.Enums;

namespace PassDo.Application.Orders.Commands.OrderActions;

public record RejectPaymentProofCommand(Guid OrderId, string Reason) : IRequest<OrderDetailDto>;
public record SetRefundAccountCommand(Guid OrderId, string BankName, string AccountNumber, string AccountHolderName) : IRequest<OrderDetailDto>;
public record UploadRefundProofCommand(Guid OrderId, Guid AttachmentId) : IRequest<OrderDetailDto>;

public class RejectPaymentProofCommandValidator : AbstractValidator<RejectPaymentProofCommand>
{
    public RejectPaymentProofCommandValidator()
        => RuleFor(x => x.Reason).NotEmpty().WithMessage("Vui lòng nhập lý do từ chối minh chứng.").MaximumLength(500);
}

public class SetRefundAccountCommandValidator : AbstractValidator<SetRefundAccountCommand>
{
    public SetRefundAccountCommandValidator()
    {
        RuleFor(x => x.BankName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.AccountNumber).NotEmpty().MaximumLength(50);
        RuleFor(x => x.AccountHolderName).NotEmpty().MaximumLength(200);
    }
}

public partial class OrderActionHandler :
    IRequestHandler<RejectPaymentProofCommand, OrderDetailDto>,
    IRequestHandler<SetRefundAccountCommand, OrderDetailDto>,
    IRequestHandler<UploadRefundProofCommand, OrderDetailDto>
{
    public Task<OrderDetailDto> Handle(RejectPaymentProofCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureSellerOrAdmin(order);
            if (order.Status != OrderStatus.AwaitingPayment || order.PaymentStatus != PaymentStatus.AwaitingConfirmation)
            {
                throw new ConflictException("Không có minh chứng thanh toán đang chờ xác nhận.");
            }

            var attempts = await _context.OrderStatusHistories
                .CountAsync(x => x.OrderId == order.Id && x.ActionCode == "RejectPaymentProof", ct);
            if (attempts >= _policy.ProofMaxAttempts)
            {
                throw new ConflictException("Đã quá số lần yêu cầu gửi lại minh chứng.");
            }

            OrderEffects.SetPaymentStatus(order, PaymentStatus.Unpaid);
            order.Payment!.ProofImageUrl = null;
            order.UpdatedAt = _clock.UtcNow;
            AppendHistory(order, order.Status, order.Status, $"Người bán từ chối minh chứng: {request.Reason.Trim()}", "RejectPaymentProof");
        }, ct, afterSave: order => NotifyBuyer(
            order,
            NotificationTypes.PaymentProofRejected,
            "Minh chứng thanh toán bị từ chối",
            $"Người bán từ chối minh chứng của đơn {order.OrderCode}. Lý do: {request.Reason.Trim()}. Vui lòng gửi lại trước hạn thanh toán.",
            ct));

    public Task<OrderDetailDto> Handle(SetRefundAccountCommand request, CancellationToken ct)
        => Transition(request.OrderId, order =>
        {
            EnsureBuyer(order);
            EnsureRefundPending(order);
            order.RefundBankName = request.BankName.Trim();
            order.RefundAccountNumber = request.AccountNumber.Trim();
            order.RefundAccountHolder = request.AccountHolderName.Trim();
            order.UpdatedAt = _clock.UtcNow;
            AppendHistory(order, order.Status, order.Status, "Người mua đã cung cấp tài khoản nhận hoàn tiền.", "SetRefundAccount");
            return Task.CompletedTask;
        }, ct, afterSave: order => NotifySeller(
            order,
            NotificationTypes.RefundPending,
            "Người mua đã gửi tài khoản nhận hoàn tiền",
            $"Đơn hàng {order.OrderCode}: vui lòng hoàn tiền vào tài khoản người mua đã cung cấp và gửi minh chứng.",
            ct));

    public Task<OrderDetailDto> Handle(UploadRefundProofCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureSellerOrAdmin(order);
            EnsureRefundPending(order);
            await EnsureOwnAttachment(order, request.AttachmentId, AttachmentKinds.RefundProof, ct);
            order.Payment!.RefundProofUrl = AttachmentKinds.Url(request.AttachmentId);
            order.Payment.RefundProofSentAt = _clock.UtcNow;
            order.UpdatedAt = _clock.UtcNow;
            AppendHistory(order, order.Status, order.Status, "Người bán đã gửi minh chứng hoàn tiền.", "UploadRefundProof");
        }, ct, afterSave: order => NotifyBuyer(
            order,
            NotificationTypes.RefundSent,
            "Người bán báo đã hoàn tiền",
            $"Đơn hàng {order.OrderCode}: vui lòng kiểm tra tài khoản và xác nhận đã nhận tiền hoàn.",
            ct));

    private static void EnsureRefundPending(Order order)
    {
        if (order.PaymentStatus != PaymentStatus.RefundPending)
        {
            throw new ConflictException("Đơn hàng này không có khoản hoàn tiền đang chờ.");
        }
    }

    // BR-PAY-03: only a file this actor uploaded for this order can be used as proof.
    private async Task EnsureOwnAttachment(Order order, Guid attachmentId, string kind, CancellationToken ct)
    {
        var actorId = _currentUser.UserId;
        var isAdmin = IsAdmin();
        var ok = await _context.Attachments.AnyAsync(
            x => x.Id == attachmentId && x.OrderId == order.Id && x.Kind == kind
                 && (isAdmin || x.UploaderId == actorId), ct);
        if (!ok)
        {
            throw new ConflictException("Tệp minh chứng không hợp lệ cho đơn hàng này.");
        }
    }
}
