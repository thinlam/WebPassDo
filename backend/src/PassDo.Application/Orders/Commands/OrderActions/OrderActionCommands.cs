using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PassDo.Application.Common.Exceptions;
using PassDo.Application.Common.Interfaces;
using PassDo.Application.Common.Options;
using PassDo.Application.Orders;
using PassDo.Application.Orders.DTOs;
using PassDo.Application.Orders.Helpers;
using PassDo.Application.Orders.Mappings;
using PassDo.Domain.Constants;
using PassDo.Domain.Entities;
using PassDo.Domain.Enums;

namespace PassDo.Application.Orders.Commands.OrderActions;

public record ConfirmPaymentCommand(Guid OrderId, string? Note) : IRequest<OrderDetailDto>;
public record UploadPaymentProofCommand(Guid OrderId, Guid AttachmentId) : IRequest<OrderDetailDto>;
public record ConfirmOrderCommand(Guid OrderId, string? Note) : IRequest<OrderDetailDto>;
public record RejectOrderCommand(Guid OrderId, OrderRejectReason ReasonCode, string? ReasonNote) : IRequest<OrderDetailDto>;
public record CancelOrderCommand(Guid OrderId, string? Reason) : IRequest<OrderDetailDto>;
public record MarkPreparedCommand(Guid OrderId) : IRequest<OrderDetailDto>;
public record SellerCancelCommand(Guid OrderId, OrderRejectReason ReasonCode, string? ReasonNote) : IRequest<OrderDetailDto>;
public record ConfirmRefundCommand(Guid OrderId) : IRequest<OrderDetailDto>;
public record HandOverToCourierCommand(
    Guid OrderId,
    string DeliveryPersonName,
    string DeliveryPersonPhone,
    string DeliveryCompany,
    string? VehicleNumber,
    string? TrackingCode,
    string? DeliveryNote,
    DateTime? EstimatedDeliveryFrom,
    DateTime? EstimatedDeliveryTo) : IRequest<OrderDetailDto>;
public record ConfirmDeliveredCommand(Guid OrderId) : IRequest<OrderDetailDto>;
public record CompleteOrderCommand(Guid OrderId) : IRequest<OrderDetailDto>;
public record FailDeliveryCommand(Guid OrderId, string Reason) : IRequest<OrderDetailDto>;

public class RejectOrderCommandValidator : AbstractValidator<RejectOrderCommand>
{
    public RejectOrderCommandValidator()
    {
        RuleFor(x => x.ReasonCode).IsInEnum();
        RuleFor(x => x.ReasonNote).MaximumLength(500);
        RuleFor(x => x.ReasonNote)
            .Must(note => !string.IsNullOrWhiteSpace(note))
            .WithMessage("Vui lòng nhập lý do khi chọn 'Khác'.")
            .When(x => x.ReasonCode == OrderRejectReason.Other);
    }
}

public class SellerCancelCommandValidator : AbstractValidator<SellerCancelCommand>
{
    public SellerCancelCommandValidator()
    {
        RuleFor(x => x.ReasonCode).IsInEnum();
        RuleFor(x => x.ReasonNote).MaximumLength(500);
        RuleFor(x => x.ReasonNote)
            .Must(note => !string.IsNullOrWhiteSpace(note))
            .WithMessage("Vui lòng nhập lý do khi chọn 'Khác'.")
            .When(x => x.ReasonCode == OrderRejectReason.Other);
    }
}

public class FailDeliveryCommandValidator : AbstractValidator<FailDeliveryCommand>
{
    public FailDeliveryCommandValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(1000);
}

public class UploadPaymentProofCommandValidator : AbstractValidator<UploadPaymentProofCommand>
{
    public UploadPaymentProofCommandValidator() => RuleFor(x => x.AttachmentId).NotEmpty();
}

public class HandOverToCourierCommandValidator : AbstractValidator<HandOverToCourierCommand>
{
    public HandOverToCourierCommandValidator()
    {
        RuleFor(x => x.DeliveryPersonName)
            .Must(v => !string.IsNullOrWhiteSpace(v))
            .WithMessage("Vui lòng nhập tên người giao.")
            .MaximumLength(200).WithMessage("Tên người giao tối đa 200 ký tự.");
        RuleFor(x => x.DeliveryPersonPhone)
            .Must(v => !string.IsNullOrWhiteSpace(v))
            .WithMessage("Vui lòng nhập số điện thoại người giao.")
            .MaximumLength(30).WithMessage("Số điện thoại tối đa 30 ký tự.");
        RuleFor(x => x.DeliveryCompany)
            .Must(v => !string.IsNullOrWhiteSpace(v))
            .WithMessage("Vui lòng chọn hoặc nhập đơn vị vận chuyển.")
            .MaximumLength(150).WithMessage("Đơn vị vận chuyển tối đa 150 ký tự.");
        RuleFor(x => x.VehicleNumber)
            .MaximumLength(50).WithMessage("Biển số xe tối đa 50 ký tự.")
            .When(x => !string.IsNullOrWhiteSpace(x.VehicleNumber));
        RuleFor(x => x.TrackingCode)
            .MaximumLength(100).WithMessage("Mã vận đơn tối đa 100 ký tự.")
            .When(x => !string.IsNullOrWhiteSpace(x.TrackingCode));
        RuleFor(x => x.DeliveryNote)
            .MaximumLength(1000).WithMessage("Ghi chú tối đa 1000 ký tự.")
            .When(x => !string.IsNullOrWhiteSpace(x.DeliveryNote));
    }
}

public partial class OrderActionHandler :
    IRequestHandler<ConfirmPaymentCommand, OrderDetailDto>,
    IRequestHandler<UploadPaymentProofCommand, OrderDetailDto>,
    IRequestHandler<ConfirmOrderCommand, OrderDetailDto>,
    IRequestHandler<RejectOrderCommand, OrderDetailDto>,
    IRequestHandler<CancelOrderCommand, OrderDetailDto>,
    IRequestHandler<MarkPreparedCommand, OrderDetailDto>,
    IRequestHandler<SellerCancelCommand, OrderDetailDto>,
    IRequestHandler<ConfirmRefundCommand, OrderDetailDto>,
    IRequestHandler<HandOverToCourierCommand, OrderDetailDto>,
    IRequestHandler<ConfirmDeliveredCommand, OrderDetailDto>,
    IRequestHandler<CompleteOrderCommand, OrderDetailDto>,
    IRequestHandler<FailDeliveryCommand, OrderDetailDto>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;
    private readonly IShippingCalculator _shipping;
    private readonly IDateTimeProvider _clock;
    private readonly INotificationService _notifications;
    private readonly OrderPolicyOptions _policy;
    private string? _adminReason;

    public OrderActionHandler(
        IApplicationDbContext context,
        ICurrentUserService currentUser,
        IShippingCalculator shipping,
        IDateTimeProvider clock,
        INotificationService notifications,
        OrderPolicyOptions? policy = null)
    {
        _policy = policy ?? new OrderPolicyOptions();
        _context = context;
        _currentUser = currentUser;
        _shipping = shipping;
        _clock = clock;
        _notifications = notifications;
    }

    public Task<OrderDetailDto> Handle(ConfirmPaymentCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureSellerOrAdmin(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.ConfirmPayment);
            if (order.Status != OrderStatus.AwaitingPayment
                || order.PaymentMethod != PaymentMethod.BankTransfer
                || order.PaymentStatus != PaymentStatus.AwaitingConfirmation
                || order.Payment is null
                || order.Payment.Status != PaymentStatus.AwaitingConfirmation
                || string.IsNullOrWhiteSpace(order.Payment.ProofImageUrl))
            {
                throw new ConflictException("Người mua chưa gửi minh chứng thanh toán.");
            }

            order.PaymentStatus = PaymentStatus.Paid;
            if (order.Payment is not null)
            {
                order.Payment.Status = PaymentStatus.Paid;
                order.Payment.ConfirmedAt = _clock.UtcNow;
                order.Payment.ConfirmedByUserId = _currentUser.UserId;
                order.Payment.Note = request.Note;
            }

            ChangeStatus(order, OrderAction.ConfirmPayment, "Đã xác nhận thanh toán chuyển khoản.");
            await Task.CompletedTask;
        }, ct, afterSave: order => NotifyBuyer(
            order,
            NotificationTypes.PaymentConfirmed,
            "Người bán đã xác nhận thanh toán",
            $"Người bán đã nhận được tiền cho đơn hàng {order.OrderCode} - \"{ProductName(order)}\". Đơn đang chờ người bán xác nhận.",
            ct));

    public Task<OrderDetailDto> Handle(UploadPaymentProofCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureBuyer(order);
            if (order.Status != OrderStatus.AwaitingPayment)
            {
                throw new ConflictException("Payment proof can only be uploaded while awaiting payment.");
            }

            if (order.Payment is null)
            {
                throw new ConflictException("Payment record is missing.");
            }

            await EnsureOwnAttachment(order, request.AttachmentId, AttachmentKinds.PaymentProof, ct);
            order.Payment.ProofImageUrl = AttachmentKinds.Url(request.AttachmentId);
            order.UpdatedAt = _clock.UtcNow;
            order.Payment.Status = PaymentStatus.AwaitingConfirmation;
            order.PaymentStatus = PaymentStatus.AwaitingConfirmation;
            AppendHistory(order, order.Status, order.Status, "Người mua đã tải minh chứng chuyển khoản.", "UploadPaymentProof");
        }, ct, afterSave: order => NotifySeller(
            order,
            NotificationTypes.PaymentProofUploaded,
            "Có minh chứng thanh toán cần xác nhận",
            $"Người mua đã gửi minh chứng chuyển khoản cho đơn hàng {order.OrderCode} - \"{ProductName(order)}\". Vui lòng đối chiếu sao kê và xác nhận.",
            ct));

    public Task<OrderDetailDto> Handle(ConfirmOrderCommand request, CancellationToken ct)
        => Transition(request.OrderId, order =>
        {
            EnsureSellerOrAdmin(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.SellerConfirm);

            order.ConfirmedAt = _clock.UtcNow;
            ChangeStatus(order, OrderAction.SellerConfirm, request.Note ?? "Đơn hàng đã được xác nhận.");
            return Task.CompletedTask;
        }, ct, afterSave: order => NotifyBuyer(
            order,
            NotificationTypes.OrderConfirmed,
            "Đơn hàng đã được xác nhận",
            $"Người bán đã xác nhận đơn hàng {order.OrderCode} - \"{ProductName(order)}\".",
            ct));

    public Task<OrderDetailDto> Handle(RejectOrderCommand request, CancellationToken ct)
    {
        var formattedReason = OrderRejectReasonLabels.Format(request.ReasonCode, request.ReasonNote);
        return Transition(request.OrderId, async order =>
        {
            EnsureSellerOrAdmin(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.SellerReject);

            await OrderEffects.RestoreStockAsync(_context, order, ct);
            OrderEffects.MarkRefundPending(order);
            order.CancelledAt = _clock.UtcNow;
            order.CancellationReason = formattedReason;
            ChangeStatus(order, OrderAction.SellerReject, formattedReason);
        }, ct, afterSave: order => NotifyBuyer(
            order,
            NotificationTypes.OrderRejected,
            "Đơn hàng bị từ chối",
            $"Người bán đã từ chối đơn hàng {order.OrderCode} - \"{ProductName(order)}\". Lý do: {formattedReason}",
            ct));
    }

    public Task<OrderDetailDto> Handle(CancelOrderCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureBuyer(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.BuyerCancel);
            if (order.Status == OrderStatus.AwaitingPayment && order.PaymentStatus == PaymentStatus.AwaitingConfirmation)
            {
                // BR-ORD-09: the seller may already have received the money.
                throw new ConflictException("Bạn đã gửi minh chứng thanh toán. Vui lòng chờ người bán xử lý hoặc liên hệ hỗ trợ.");
            }

            await OrderEffects.RestoreStockAsync(_context, order, ct);
            OrderEffects.MarkRefundPending(order);
            order.CancelledAt = _clock.UtcNow;
            order.CancellationReason = request.Reason;
            ChangeStatus(order, OrderAction.BuyerCancel, request.Reason ?? "Người mua đã hủy đơn.");
        }, ct, afterSave: order => NotifySeller(
            order,
            NotificationTypes.OrderCancelled,
            "Đơn hàng đã bị hủy",
            $"Người mua đã hủy đơn hàng {order.OrderCode} - \"{ProductName(order)}\"." +
                (string.IsNullOrWhiteSpace(request.Reason) ? string.Empty : $" Lý do: {request.Reason}"),
            ct));

    public Task<OrderDetailDto> Handle(MarkPreparedCommand request, CancellationToken ct)
        => Transition(request.OrderId, order =>
        {
            EnsureSellerOrAdmin(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.MarkPrepared);

            order.PreparedAt = _clock.UtcNow;
            if (order.Shipment is not null)
            {
                order.Shipment.PreparedByUserId = _currentUser.UserId;
            }

            ChangeStatus(order, OrderAction.MarkPrepared, "Người bán đã chuẩn bị hàng.");
            return Task.CompletedTask;
        }, ct, afterSave: order => NotifyBuyer(
            order,
            NotificationTypes.OrderPrepared,
            "Đơn hàng đã được chuẩn bị",
            $"Đơn hàng {order.OrderCode} - \"{ProductName(order)}\" đã được chuẩn bị và sẽ sớm được bàn giao vận chuyển.",
            ct));

    public Task<OrderDetailDto> Handle(HandOverToCourierCommand request, CancellationToken ct)
        => Transition(request.OrderId, order =>
        {
            EnsureSellerOrAdmin(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.HandOver);

            var now = _clock.UtcNow;

            var deliveryPersonName = request.DeliveryPersonName.Trim();
            var deliveryPersonPhone = request.DeliveryPersonPhone.Trim();
            var deliveryCompany = request.DeliveryCompany.Trim();

            if (order.Shipment is not null)
            {
                order.Shipment.DeliveryPersonName = deliveryPersonName;
                order.Shipment.DeliveryPersonPhone = deliveryPersonPhone;
                order.Shipment.DeliveryCompany = deliveryCompany;
                order.Shipment.VehicleNumber = request.VehicleNumber?.Trim();
                order.Shipment.TrackingCode = request.TrackingCode?.Trim();
                order.Shipment.DeliveryNote = request.DeliveryNote?.Trim();
                order.Shipment.PickedUpAt = now;
                order.Shipment.SellerHandedOverAt = now;
                order.Shipment.HandedOverByUserId = _currentUser.UserId;
                order.Shipment.CarrierName = deliveryCompany;
            }

            order.PickedUpAt = now;

            if (request.EstimatedDeliveryFrom.HasValue && request.EstimatedDeliveryTo.HasValue)
            {
                order.EstimatedDeliveryFrom = request.EstimatedDeliveryFrom.Value;
                order.EstimatedDeliveryTo = request.EstimatedDeliveryTo.Value;
                if (order.Shipment is not null)
                {
                    order.Shipment.EstimatedDeliveryFrom = request.EstimatedDeliveryFrom.Value;
                    order.Shipment.EstimatedDeliveryTo = request.EstimatedDeliveryTo.Value;
                }
            }
            else
            {
                var quote = _shipping.CalculateForAddresses(
                    order.PickupProvince, order.PickupDistrict,
                    order.ShippingProvince, order.ShippingDistrict,
                    order.DeliverySpeed, now);
                order.EstimatedDeliveryFrom = quote.EstimatedDeliveryFrom;
                order.EstimatedDeliveryTo = quote.EstimatedDeliveryTo;
                if (order.Shipment is not null)
                {
                    order.Shipment.EstimatedDeliveryFrom = quote.EstimatedDeliveryFrom;
                    order.Shipment.EstimatedDeliveryTo = quote.EstimatedDeliveryTo;
                }
            }

            ChangeStatus(order, OrderAction.HandOver, $"Đã bàn giao cho {deliveryCompany} ({deliveryPersonName}).");
            return Task.CompletedTask;
        }, ct, afterSave: order => NotifyBuyer(
            order,
            NotificationTypes.OrderHandedOver,
            "Đơn hàng đang được vận chuyển",
            $"Đơn hàng {order.OrderCode} - \"{ProductName(order)}\" đã được bàn giao cho đơn vị vận chuyển.",
            ct));

    public Task<OrderDetailDto> Handle(ConfirmDeliveredCommand request, CancellationToken ct)
    {
        var actorId = _currentUser.UserId;
        return Transition(request.OrderId, async order =>
        {
            var isBuyer = order.BuyerId == _currentUser.UserId;
            if (!isBuyer && !IsAdmin())
            {
                throw new ForbiddenException("Chỉ người mua mới có thể xác nhận đã nhận hàng.");
            }

            OrderStateMachine.Resolve(order.Status, OrderAction.ConfirmDelivered);

            var now = _clock.UtcNow;
            order.DeliveredAt = now;
            if (order.Shipment is not null)
            {
                order.Shipment.DeliveredAt = now;
                order.Shipment.DeliveredConfirmedByUserId = _currentUser.UserId;
            }

            if (order.PaymentMethod == PaymentMethod.CashOnDelivery)
            {
                order.PaymentStatus = PaymentStatus.Paid;
                if (order.Payment is not null)
                {
                    order.Payment.Status = PaymentStatus.Paid;
                    order.Payment.ConfirmedAt = now;
                    order.Payment.ConfirmedByUserId = _currentUser.UserId;
                }
            }

            // Product stays Reserved until the order is Completed (BR-PRD-04).
            await Task.CompletedTask;
            ChangeStatus(order, OrderAction.ConfirmDelivered, isBuyer ? "Người mua đã nhận hàng." : "Quản trị viên xác nhận đã giao hàng.");
        }, ct, afterSave: async order =>
        {
            // Notify the other party (not the actor who just confirmed).
            var confirmedByBuyer = actorId.HasValue && order.BuyerId == actorId.Value;
            if (confirmedByBuyer)
            {
                await NotifySeller(
                    order,
                    NotificationTypes.OrderDelivered,
                    "Người mua đã xác nhận nhận hàng",
                    $"Người mua đã xác nhận nhận đơn {order.OrderCode} - \"{ProductName(order)}\".",
                    ct);
            }
            else
            {
                await NotifyBuyer(
                    order,
                    NotificationTypes.OrderDelivered,
                    "Đơn hàng đã được giao thành công",
                    $"Đơn hàng {order.OrderCode} - \"{ProductName(order)}\" đã giao thành công. Cảm ơn bạn đã mua hàng trên PassDo.",
                    ct);
            }
        });
    }

    public Task<OrderDetailDto> Handle(CompleteOrderCommand request, CancellationToken ct)
    {
        var didComplete = false;
        return Transition(request.OrderId, async order =>
        {
            EnsureBuyer(order);

            if (order.Status == OrderStatus.Completed)
            {
                return;
            }

            OrderStateMachine.Resolve(order.Status, OrderAction.Complete);

            order.CompletedAt = _clock.UtcNow;
            var product = await _context.Products.FirstOrDefaultAsync(x => x.Id == order.ProductId, ct);
            if (product is not null)
            {
                product.Status = ProductStatus.Sold;
            }

            ChangeStatus(order, OrderAction.Complete, "Người mua đã xác nhận hoàn tất đơn.");
            didComplete = true;
        }, ct, afterSave: order =>
        {
            if (!didComplete)
            {
                return Task.CompletedTask;
            }

            return NotifySeller(
                order,
                NotificationTypes.OrderCompleted,
                "Đơn hàng đã hoàn tất",
                $"Người mua đã xác nhận hoàn tất đơn {order.OrderCode} - \"{ProductName(order)}\".",
                ct);
        });
    }

    public Task<OrderDetailDto> Handle(FailDeliveryCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureSellerOrAdmin(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.FailDelivery);

            await OrderEffects.RestoreStockAsync(_context, order, ct);
            OrderEffects.MarkRefundPending(order);
            order.CancellationReason = request.Reason;
            ChangeStatus(order, OrderAction.FailDelivery, request.Reason);
        }, ct, afterSave: order => NotifyBuyer(
            order,
            NotificationTypes.DeliveryFailed,
            "Giao hàng thất bại",
            $"Đơn hàng {order.OrderCode} - \"{ProductName(order)}\" giao thất bại. {request.Reason}",
            ct));

    public Task<OrderDetailDto> Handle(SellerCancelCommand request, CancellationToken ct)
    {
        var formattedReason = OrderRejectReasonLabels.Format(request.ReasonCode, request.ReasonNote);
        return Transition(request.OrderId, async order =>
        {
            EnsureSellerOrAdmin(order);
            OrderStateMachine.Resolve(order.Status, OrderAction.SellerCancel);

            await OrderEffects.RestoreStockAsync(_context, order, ct);
            OrderEffects.MarkRefundPending(order);
            order.CancelledAt = _clock.UtcNow;
            order.CancellationReason = formattedReason;
            ChangeStatus(order, OrderAction.SellerCancel, formattedReason);
        }, ct, afterSave: order => NotifyBuyer(
            order,
            NotificationTypes.OrderCancelled,
            "Người bán đã hủy đơn hàng",
            $"Người bán đã hủy đơn hàng {order.OrderCode} - \"{ProductName(order)}\". Lý do: {formattedReason}",
            ct));
    }

    public Task<OrderDetailDto> Handle(ConfirmRefundCommand request, CancellationToken ct)
        => Transition(request.OrderId, async order =>
        {
            EnsureBuyer(order);
            if (order.PaymentStatus != PaymentStatus.RefundPending)
            {
                throw new ConflictException("Đơn hàng này không có khoản hoàn tiền đang chờ.");
            }

            // Touching UpdatedAt makes the row version protect this change even without a status change.
            order.UpdatedAt = _clock.UtcNow;
            const string note = "Người mua xác nhận đã nhận tiền hoàn.";
            if (await OrderEffects.CompleteRefundAsync(_context, order, ct) is { } action)
            {
                ChangeStatus(order, action, note);
            }
            else
            {
                AppendHistory(order, order.Status, order.Status, note, "ConfirmRefund");
            }
        }, ct, afterSave: order => NotifySeller(
            order,
            NotificationTypes.Refunded,
            "Hoàn tiền đã được xác nhận",
            $"Người mua đã xác nhận nhận tiền hoàn cho đơn hàng {order.OrderCode} - \"{ProductName(order)}\".",
            ct));

    private async Task<OrderDetailDto> Transition(
        Guid orderId,
        Func<Order, Task> action,
        CancellationToken ct,
        Func<Order, Task>? afterSave = null)
    {
        if (_currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var order = await _context.Orders
            .Include(x => x.Items)
            .Include(x => x.Payment)
            .Include(x => x.Shipment)
            .FirstOrDefaultAsync(x => x.Id == orderId, ct)
            ?? throw new NotFoundException("Order", orderId);

        EnsureShipmentStub(order);
        EnsurePaymentStub(order);

        var paymentBefore = order.PaymentStatus;
        await action(order);
        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // BR-ORD-06: someone else changed the order (and any product stock restore) first; nothing was saved.
            throw new ConflictException("Đơn hàng vừa được cập nhật bởi người khác. Vui lòng tải lại trang.");
        }

        if (afterSave is not null)
        {
            await afterSave(order);
        }

        if (paymentBefore != PaymentStatus.RefundPending && order.PaymentStatus == PaymentStatus.RefundPending)
        {
            await NotifySeller(order, NotificationTypes.RefundPending, "Cần hoàn tiền cho người mua",
                $"Đơn hàng {order.OrderCode} - \"{ProductName(order)}\" cần được hoàn tiền cho người mua.", ct);
            await NotifyBuyer(order, NotificationTypes.RefundPending, "Đơn hàng đang chờ hoàn tiền",
                $"Đơn hàng {order.OrderCode} - \"{ProductName(order)}\" đang chờ người bán hoàn tiền. Hãy xác nhận khi bạn đã nhận được.", ct);
        }

        var loaded = await _context.Orders
            .AsNoTracking()
            .Include(x => x.Items)
            .Include(x => x.Payment)
            .Include(x => x.Shipment)
            .Include(x => x.StatusHistories).ThenInclude(x => x.ChangedByUser)
            .Include(x => x.Buyer)
            .Include(x => x.Seller)
            .FirstAsync(x => x.Id == orderId, ct);

        return await OrderMapper.ToDetailDto(loaded, includeSensitiveContact: true, includeFullBankAccount: IsParticipant(loaded))
            .WithReturnCaseAsync(_context, ct);
    }

    private void AppendHistory(Order order, OrderStatus? oldStatus, OrderStatus newStatus, string? note, string actionCode)
    {
        _context.OrderStatusHistories.Add(OrderHelpers.CreateHistory(
            order.Id,
            oldStatus,
            newStatus,
            _currentUser.UserId,
            _currentUser.Role,
            note,
            actionCode,
            ActorType(order)));

        // BR-ORD-12 / BR-SEC-04: an admin acting on someone else's order must say why, and it is audited.
        if (ActorType(order) == "Admin")
        {
            var reason = _adminReason ?? _currentUser.AdminReason;
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new Common.Exceptions.ValidationException("Quản trị viên phải nhập lý do khi thao tác thay người dùng.");
            }

            _context.AuditLogs.Add(new AuditLog
            {
                ActorUserId = _currentUser.UserId!.Value,
                Action = actionCode,
                OrderId = order.Id,
                OldStatus = oldStatus?.ToString() ?? string.Empty,
                NewStatus = newStatus.ToString(),
                Reason = reason.Trim()
            });
        }
    }

    private string ActorType(Order order)
        => order.BuyerId == _currentUser.UserId ? "Buyer"
            : order.SellerId == _currentUser.UserId ? "Seller"
            : "Admin";

    private void ChangeStatus(Order order, OrderAction action, string note)
    {
        var old = order.Status;
        var newStatus = OrderStateMachine.Resolve(old, action);
        order.Status = newStatus;
        OrderEffects.SetDeadlines(order, _policy, _clock.UtcNow);
        AppendHistory(order, old, newStatus, note, action.ToString());
    }

    private void EnsureShipmentStub(Order order)
    {
        if (order.Shipment is not null)
        {
            return;
        }

        var shipment = new OrderShipment
        {
            OrderId = order.Id,
            DeliverySpeed = order.DeliverySpeed,
            SenderCity = string.IsNullOrWhiteSpace(order.PickupProvince) ? "N/A" : order.PickupProvince,
            ReceiverCity = string.IsNullOrWhiteSpace(order.ShippingProvince) ? "N/A" : order.ShippingProvince,
            ShippingFee = order.ShippingFee,
            CarrierName = "PassDo",
            EstimatedDeliveryFrom = order.EstimatedDeliveryFrom,
            EstimatedDeliveryTo = order.EstimatedDeliveryTo
        };

        _context.OrderShipments.Add(shipment);
        order.Shipment = shipment;
    }

    private void EnsurePaymentStub(Order order)
    {
        if (order.Payment is not null)
        {
            return;
        }

        var payment = new OrderPayment
        {
            OrderId = order.Id,
            Method = order.PaymentMethod,
            Status = order.PaymentStatus,
            Amount = order.GrandTotal > 0 ? order.GrandTotal : order.Price,
            TransferContent = order.PaymentMethod == PaymentMethod.BankTransfer
                ? $"PASSDO {order.OrderCode}"
                : null
        };

        _context.OrderPayments.Add(payment);
        order.Payment = payment;
    }

    private bool IsAdmin() => string.Equals(_currentUser.Role, Roles.Admin, StringComparison.OrdinalIgnoreCase);

    private void EnsureBuyer(Order order)
    {
        if (order.BuyerId != _currentUser.UserId && !IsAdmin())
        {
            throw new ForbiddenException("Only the buyer can perform this action.");
        }
    }

    private void EnsureSellerOrAdmin(Order order)
    {
        if (order.SellerId != _currentUser.UserId && !IsAdmin())
        {
            throw new ForbiddenException("Only the seller or admin can perform this action.");
        }
    }

    private bool IsParticipant(Order order)
        => order.BuyerId == _currentUser.UserId
           || order.SellerId == _currentUser.UserId
           || IsAdmin();

    private static string ProductName(Order order) => order.Items.FirstOrDefault()?.ProductName ?? "sản phẩm";

    private Task NotifyBuyer(Order order, string type, string title, string content, CancellationToken ct)
        => _notifications.NotifyAsync(order.BuyerId, type, title, content, order.Id, "Order", $"/orders/{order.Id}", ct);

    private Task NotifySeller(Order order, string type, string title, string content, CancellationToken ct)
        => _notifications.NotifyAsync(order.SellerId, type, title, content, order.Id, "Order", $"/orders/{order.Id}", ct);
}
