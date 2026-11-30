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
