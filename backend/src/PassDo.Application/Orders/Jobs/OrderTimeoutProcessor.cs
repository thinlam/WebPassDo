using Microsoft.EntityFrameworkCore;
using PassDo.Application.Common.Interfaces;
using PassDo.Application.Common.Options;
using PassDo.Application.Orders.Helpers;
using PassDo.Domain.Constants;
using PassDo.Domain.Entities;
using PassDo.Domain.Enums;

namespace PassDo.Application.Orders.Jobs;

/// <summary>
/// Applies expired deadlines (docs/business/08). Idempotent: every order is re-checked on load,
/// and the row version rejects a save that lost a race with a user or another instance.
/// Use a fresh scope per order.
/// </summary>
public class OrderTimeoutProcessor
{
    private const string SystemActor = "System";

    private readonly IApplicationDbContext _context;
    private readonly IDateTimeProvider _clock;
    private readonly INotificationService _notifications;
    private readonly OrderPolicyOptions _policy;

    public OrderTimeoutProcessor(
        IApplicationDbContext context,
        IDateTimeProvider clock,
        INotificationService notifications,
        OrderPolicyOptions policy)
    {
        _context = context;
        _clock = clock;
        _notifications = notifications;
        _policy = policy;
    }

    public async Task<IReadOnlyList<Guid>> FindDueAsync(CancellationToken ct)
    {
        var cut = _clock.UtcNow.AddMinutes(-_policy.JobSafetyMarginMinutes);
        var refundCut = cut.AddDays(-_policy.RefundConfirmTimeoutDays);

        var returnShipCut = cut.AddDays(-_policy.ReturnReceiveConfirmDays);

        return await _context.Orders.AsNoTracking()
            .Where(x =>
                (x.Status == OrderStatus.AwaitingPayment && x.PaymentStatus == PaymentStatus.Unpaid && x.PaymentDueAt <= cut)
                || (x.Status == OrderStatus.PendingSellerConfirmation && x.SellerConfirmDueAt <= cut)
                || (x.Status == OrderStatus.Preparing && x.PrepareDueAt <= cut)
                || (x.Status == OrderStatus.ReadyForShipment && x.HandoverDueAt <= cut)
                || (x.Status == OrderStatus.Delivered && x.AutoCompleteAt <= cut)
                || (x.PaymentStatus == PaymentStatus.RefundPending && x.Payment!.RefundProofSentAt <= refundCut)
                || (x.Status == OrderStatus.ReturnRequested && _context.ReturnRequests.Any(r => r.OrderId == x.Id && r.SellerDueAt <= cut))
                || (x.Status == OrderStatus.Returning && _context.ReturnRequests.Any(r => r.OrderId == x.Id
                    && ((r.ShippedAt == null && r.ShipDueAt <= cut) || r.ShippedAt <= returnShipCut))))
            .OrderBy(x => x.CreatedAt)
            .Select(x => x.Id)
            .Take(_policy.JobBatchSize)
            .ToListAsync(ct);
    }

    /// <returns>true when something was changed.</returns>
    public async Task<bool> ProcessAsync(Guid orderId, CancellationToken ct)
    {
        var order = await _context.Orders
            .Include(x => x.Items)
            .Include(x => x.Payment)
            .FirstOrDefaultAsync(x => x.Id == orderId, ct);
        if (order is null)
        {
            return false;
        }

        var cut = _clock.UtcNow.AddMinutes(-_policy.JobSafetyMarginMinutes);
        var paymentBefore = order.PaymentStatus;
        var ret = order.Status is OrderStatus.ReturnRequested or OrderStatus.Returning
            ? await _context.ReturnRequests.FirstOrDefaultAsync(x => x.OrderId == order.Id, ct)
            : null;
        var notifyAdmins = false;
        string type, title, message;

        if (order.PaymentStatus == PaymentStatus.RefundPending
            && order.Payment?.RefundProofSentAt <= cut.AddDays(-_policy.RefundConfirmTimeoutDays))
        {
            order.UpdatedAt = _clock.UtcNow;
            const string note = "Hết hạn xác nhận hoàn tiền, hệ thống tự xác nhận.";
            if (await OrderEffects.CompleteRefundAsync(_context, order, ct) is { } action)
            {
                Change(order, action, note);
            }
            else
            {
                AddHistory(order, order.Status, note, "AutoConfirmRefund");
            }

            (type, title, message) = (NotificationTypes.Refunded, "Hoàn tiền đã được tự xác nhận",
                $"Đơn hàng {order.OrderCode} đã được xác nhận hoàn tiền do hết hạn phản hồi.");
        }
        else if (order.Status == OrderStatus.AwaitingPayment && order.PaymentStatus == PaymentStatus.Unpaid && order.PaymentDueAt <= cut)
        {
            await CancelAsync(order, OrderAction.PaymentTimeout, "Quá hạn thanh toán.", ct);
            (type, title, message) = CancelledMessage(order, "chưa nhận được thanh toán đúng hạn");
        }
        else if (order.Status == OrderStatus.PendingSellerConfirmation && order.SellerConfirmDueAt <= cut)
        {
            await CancelAsync(order, OrderAction.ConfirmTimeout, "Người bán không xác nhận đúng hạn.", ct);
            (type, title, message) = CancelledMessage(order, "người bán không xác nhận đúng hạn");
        }
        else if ((order.Status == OrderStatus.Preparing && order.PrepareDueAt <= cut)
                 || (order.Status == OrderStatus.ReadyForShipment && order.HandoverDueAt <= cut))
        {
            await CancelAsync(order, OrderAction.SellerCancel, "Người bán không chuẩn bị/bàn giao đúng hạn.", ct);
            (type, title, message) = CancelledMessage(order, "người bán không bàn giao hàng đúng hạn");
        }
        else if (order.Status == OrderStatus.Delivered && order.AutoCompleteAt <= cut)
        {
            order.CompletedAt = _clock.UtcNow;
            var product = await _context.Products.FirstOrDefaultAsync(x => x.Id == order.ProductId, ct);
            if (product is not null)
            {
                product.Status = ProductStatus.Sold;
            }

            Change(order, OrderAction.Complete, "Hết thời gian chờ, hệ thống tự hoàn tất đơn.");
            (type, title, message) = (NotificationTypes.OrderCompleted, "Đơn hàng đã tự hoàn tất",
                $"Đơn hàng {order.OrderCode} đã được hệ thống tự hoàn tất.");
        }
        else if (order.Status == OrderStatus.ReturnRequested && ret?.SellerDueAt <= cut)
        {
            ret!.Status = ReturnStatuses.Rejected;
            ret.SellerDueAt = null;
            OpenCase(order, ret.ReasonCode, "Người bán không phản hồi yêu cầu trả hàng.");
            Change(order, OrderAction.ReturnResponseTimeout, "Người bán không phản hồi đúng hạn, chuyển khiếu nại.");
            notifyAdmins = true;
            (type, title, message) = (NotificationTypes.DisputeOpened, "Yêu cầu trả hàng chuyển thành khiếu nại",
                $"Đơn hàng {order.OrderCode}: người bán không phản hồi đúng hạn.");
        }
        else if (order.Status == OrderStatus.Returning && ret is { ShippedAt: null } && ret.ShipDueAt <= cut)
        {
            ret.Status = ReturnStatuses.Expired;
            order.CompletedAt = _clock.UtcNow;
            await OrderEffects.MarkSoldAsync(_context, order, ct);
            Change(order, OrderAction.ReturnShipTimeout, "Hết hạn gửi trả hàng.");
            (type, title, message) = (NotificationTypes.ReturnExpired, "Hết hạn gửi trả hàng",
                $"Đơn hàng {order.OrderCode} đã hoàn tất vì người mua không gửi trả đúng hạn.");
        }
        else if (order.Status == OrderStatus.Returning && ret?.ShippedAt <= cut.AddDays(-_policy.ReturnReceiveConfirmDays))
        {
            OpenCase(order, ret!.ReasonCode, "Người bán không xác nhận nhận hàng trả.");
            Change(order, OrderAction.ReturnReceiveTimeout, "Người bán không xác nhận hàng trả đúng hạn, chuyển khiếu nại.");
            notifyAdmins = true;
            (type, title, message) = (NotificationTypes.DisputeOpened, "Hàng trả chuyển thành khiếu nại",
                $"Đơn hàng {order.OrderCode}: người bán chưa xác nhận hàng trả đúng hạn.");
        }
        else
        {
            return false;
        }

        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }

        if (paymentBefore != PaymentStatus.RefundPending && order.PaymentStatus == PaymentStatus.RefundPending)
        {
            message += " Khoản tiền đã trả đang chờ được hoàn.";
        }

        var recipients = new List<Guid> { order.BuyerId, order.SellerId };
        if (notifyAdmins)
        {
            recipients.AddRange(await _context.Users.Where(x => x.Role == UserRole.Admin).Select(x => x.Id).ToListAsync(ct));
        }

        foreach (var userId in recipients.Distinct())
        {
            await _notifications.NotifyAsync(userId, type, title, message, order.Id, "Order", $"/orders/{order.Id}", ct);
        }

        return true;
    }

    private void OpenCase(Order order, string reasonCode, string note)
        => _context.Disputes.Add(new Dispute
        {
            OrderId = order.Id,
            OpenedByType = SystemActor,
            ReasonCode = reasonCode,
            ReasonNote = note,
            ResolveDueAt = _clock.UtcNow.AddDays(_policy.DisputeResolveSlaDays)
        });

    private static (string, string, string) CancelledMessage(Order order, string why)
        => (NotificationTypes.OrderCancelled, "Đơn hàng đã tự hủy", $"Đơn hàng {order.OrderCode} đã bị hủy vì {why}.");

    private async Task CancelAsync(Order order, OrderAction action, string reason, CancellationToken ct)
    {
        await OrderEffects.RestoreStockAsync(_context, order, ct);
        OrderEffects.MarkRefundPending(order);
        order.CancelledAt = _clock.UtcNow;
        order.CancellationReason = reason;
        Change(order, action, reason);
    }

    private void Change(Order order, OrderAction action, string note)
    {
        var old = order.Status;
        order.Status = OrderStateMachine.Resolve(old, action);
        OrderEffects.SetDeadlines(order, _policy, _clock.UtcNow);
        AddHistory(order, old, note, action.ToString());
    }

    private void AddHistory(Order order, OrderStatus oldStatus, string note, string actionCode)
        => _context.OrderStatusHistories.Add(OrderHelpers.CreateHistory(
            order.Id, oldStatus, order.Status, null, SystemActor, note, actionCode, SystemActor));
}
