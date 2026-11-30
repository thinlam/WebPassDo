using PassDo.Application.Common.Exceptions;
using PassDo.Domain.Enums;

namespace PassDo.Application.Orders;

/// <summary>Actions that change <see cref="OrderStatus"/> (docs/business/03 transitions T01-T33).</summary>
public enum OrderAction
{
    ConfirmPayment,      // T03
    BuyerCancel,         // T04, T09
    SellerReject,        // T05, T08
    SellerConfirm,       // T07
    MarkPrepared,        // T11
    HandOver,            // T13
    ConfirmDelivered,    // T15, T16
    FailDelivery,        // T18
    Complete,            // T19
    SellerCancel,        // T12, T14
    PaymentTimeout,      // T06
    ConfirmTimeout,      // T10
    RequestReturn,             // T21
    OpenDispute,               // T22
    AcceptReturn,              // T23
    RejectReturn,              // T24
    ReturnResponseTimeout,     // T25
    WithdrawReturn,            // T26
    ConfirmReturnReceived,     // T27
    ReportReturnIssue,         // T28 (seller)
    ReturnReceiveTimeout,      // T28 (system)
    ReturnShipTimeout,         // T29
    ConfirmReturnRefund,       // T30
    DisputeSellerWins,         // T31
    DisputeReturnAndRefund,    // T32
    DisputeRefundCompleted,    // T33
}

/// <summary>
/// Single source of truth for order status transitions (BR-ORD-01).
/// Anything outside this table is rejected with a 409.
/// </summary>
public static class OrderStateMachine
{
    private static readonly Dictionary<OrderAction, (OrderStatus[] From, OrderStatus To)> Table = new()
    {
        [OrderAction.ConfirmPayment] = ([OrderStatus.AwaitingPayment], OrderStatus.PendingSellerConfirmation),
        [OrderAction.BuyerCancel] = ([OrderStatus.AwaitingPayment, OrderStatus.PendingSellerConfirmation], OrderStatus.Cancelled),
        [OrderAction.SellerReject] = ([OrderStatus.AwaitingPayment, OrderStatus.PendingSellerConfirmation], OrderStatus.Cancelled),
        [OrderAction.SellerConfirm] = ([OrderStatus.PendingSellerConfirmation], OrderStatus.Preparing),
        [OrderAction.MarkPrepared] = ([OrderStatus.Preparing], OrderStatus.ReadyForShipment),
        [OrderAction.HandOver] = ([OrderStatus.ReadyForShipment], OrderStatus.Shipping),
        [OrderAction.ConfirmDelivered] = ([OrderStatus.Shipping], OrderStatus.Delivered),
        [OrderAction.FailDelivery] = ([OrderStatus.Shipping], OrderStatus.DeliveryFailed),
        [OrderAction.Complete] = ([OrderStatus.Delivered], OrderStatus.Completed),
        [OrderAction.RequestReturn] = ([OrderStatus.Delivered], OrderStatus.ReturnRequested),
        [OrderAction.OpenDispute] = ([OrderStatus.Delivered], OrderStatus.Disputed),
        [OrderAction.AcceptReturn] = ([OrderStatus.ReturnRequested], OrderStatus.Returning),
        [OrderAction.RejectReturn] = ([OrderStatus.ReturnRequested], OrderStatus.Disputed),
        [OrderAction.ReturnResponseTimeout] = ([OrderStatus.ReturnRequested], OrderStatus.Disputed),
        [OrderAction.WithdrawReturn] = ([OrderStatus.ReturnRequested], OrderStatus.Delivered),
        [OrderAction.ConfirmReturnReceived] = ([OrderStatus.Returning], OrderStatus.Returned),
        [OrderAction.ReportReturnIssue] = ([OrderStatus.Returning], OrderStatus.Disputed),
        [OrderAction.ReturnReceiveTimeout] = ([OrderStatus.Returning], OrderStatus.Disputed),
        [OrderAction.ReturnShipTimeout] = ([OrderStatus.Returning], OrderStatus.Completed),
        [OrderAction.ConfirmReturnRefund] = ([OrderStatus.Returned], OrderStatus.Refunded),
        [OrderAction.DisputeSellerWins] = ([OrderStatus.Disputed], OrderStatus.Completed),
        [OrderAction.DisputeReturnAndRefund] = ([OrderStatus.Disputed], OrderStatus.Returning),
        [OrderAction.DisputeRefundCompleted] = ([OrderStatus.Disputed], OrderStatus.Refunded),
        [OrderAction.PaymentTimeout] = ([OrderStatus.AwaitingPayment], OrderStatus.Cancelled),
        [OrderAction.ConfirmTimeout] = ([OrderStatus.PendingSellerConfirmation], OrderStatus.Cancelled),
        [OrderAction.SellerCancel] = ([OrderStatus.Preparing, OrderStatus.ReadyForShipment], OrderStatus.Cancelled),
    };

    public static bool CanApply(OrderStatus from, OrderAction action)
        => Table.TryGetValue(action, out var rule) && rule.From.Contains(from);

    /// <summary>Returns the target status or throws 409 when the transition is not in the table.</summary>
    public static OrderStatus Resolve(OrderStatus from, OrderAction action)
    {
        if (!CanApply(from, action))
        {
            throw new ConflictException(
                $"Đơn hàng đang ở trạng thái \"{from}\", không thể thực hiện thao tác này.");
        }

        return Table[action].To;
    }

    public static IReadOnlyList<(OrderStatus From, OrderStatus To)> Transitions(OrderAction action)
        => Table[action].From.Select(f => (f, Table[action].To)).ToList();
}
