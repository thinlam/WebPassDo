using PassDo.Domain.Enums;

namespace PassDo.Application.Orders;

public static class OrderStatusTransitions
{
    // Returned is NOT terminal: it must still reach Refunded (docs/business/03, ADR-10).
    public static bool IsTerminal(OrderStatus s) =>
        s is OrderStatus.Cancelled
            or OrderStatus.DeliveryFailed
            or OrderStatus.Refunded
            or OrderStatus.Completed;

    public static bool IsActive(OrderStatus s) => !IsTerminal(s);

    public static bool CanBuyerConfirmComplete(OrderStatus s) =>
        OrderStateMachine.CanApply(s, OrderAction.Complete);

    // Statuses in which the order still holds the product (BR-PRD-07).
    public static bool IsProductReserving(OrderStatus s) =>
        s is OrderStatus.AwaitingPayment
            or OrderStatus.PendingSellerConfirmation
            or OrderStatus.Preparing
            or OrderStatus.ReadyForShipment
            or OrderStatus.Shipping
            or OrderStatus.Delivered
            or OrderStatus.ReturnRequested
            or OrderStatus.Returning
            or OrderStatus.Returned
            or OrderStatus.Disputed;
}
