using FluentAssertions;
using PassDo.Application.Common.Exceptions;
using PassDo.Application.Orders;
using PassDo.Domain.Enums;

namespace PassDo.UnitTests.Orders;

public class OrderStateMachineTests
{
    private static readonly (OrderAction Action, OrderStatus From, OrderStatus To)[] Allowed =
    [
        (OrderAction.ConfirmPayment, OrderStatus.AwaitingPayment, OrderStatus.PendingSellerConfirmation),
        (OrderAction.BuyerCancel, OrderStatus.AwaitingPayment, OrderStatus.Cancelled),
        (OrderAction.BuyerCancel, OrderStatus.PendingSellerConfirmation, OrderStatus.Cancelled),
        (OrderAction.SellerReject, OrderStatus.AwaitingPayment, OrderStatus.Cancelled),
        (OrderAction.SellerReject, OrderStatus.PendingSellerConfirmation, OrderStatus.Cancelled),
        (OrderAction.SellerConfirm, OrderStatus.PendingSellerConfirmation, OrderStatus.Preparing),
        (OrderAction.MarkPrepared, OrderStatus.Preparing, OrderStatus.ReadyForShipment),
        (OrderAction.HandOver, OrderStatus.ReadyForShipment, OrderStatus.Shipping),
        (OrderAction.ConfirmDelivered, OrderStatus.Shipping, OrderStatus.Delivered),
        (OrderAction.FailDelivery, OrderStatus.Shipping, OrderStatus.DeliveryFailed),
        (OrderAction.Complete, OrderStatus.Delivered, OrderStatus.Completed),
        (OrderAction.RequestReturn, OrderStatus.Delivered, OrderStatus.ReturnRequested),
        (OrderAction.OpenDispute, OrderStatus.Delivered, OrderStatus.Disputed),
        (OrderAction.AcceptReturn, OrderStatus.ReturnRequested, OrderStatus.Returning),
        (OrderAction.RejectReturn, OrderStatus.ReturnRequested, OrderStatus.Disputed),
        (OrderAction.ReturnResponseTimeout, OrderStatus.ReturnRequested, OrderStatus.Disputed),
        (OrderAction.WithdrawReturn, OrderStatus.ReturnRequested, OrderStatus.Delivered),
        (OrderAction.ConfirmReturnReceived, OrderStatus.Returning, OrderStatus.Returned),
        (OrderAction.ReportReturnIssue, OrderStatus.Returning, OrderStatus.Disputed),
        (OrderAction.ReturnReceiveTimeout, OrderStatus.Returning, OrderStatus.Disputed),
        (OrderAction.ReturnShipTimeout, OrderStatus.Returning, OrderStatus.Completed),
        (OrderAction.ConfirmReturnRefund, OrderStatus.Returned, OrderStatus.Refunded),
        (OrderAction.DisputeSellerWins, OrderStatus.Disputed, OrderStatus.Completed),
        (OrderAction.DisputeReturnAndRefund, OrderStatus.Disputed, OrderStatus.Returning),
        (OrderAction.DisputeRefundCompleted, OrderStatus.Disputed, OrderStatus.Refunded),
        (OrderAction.PaymentTimeout, OrderStatus.AwaitingPayment, OrderStatus.Cancelled),
        (OrderAction.ConfirmTimeout, OrderStatus.PendingSellerConfirmation, OrderStatus.Cancelled),
        (OrderAction.SellerCancel, OrderStatus.Preparing, OrderStatus.Cancelled),
        (OrderAction.SellerCancel, OrderStatus.ReadyForShipment, OrderStatus.Cancelled),
    ];

    [Fact]
    public void Resolve_AllowsEveryTransitionInTheTable()
    {
        foreach (var (action, from, to) in Allowed)
        {
            OrderStateMachine.Resolve(from, action).Should().Be(to);
        }
    }

    [Fact]
    public void Resolve_RejectsEveryPairOutsideTheTable_With409()
    {
        foreach (var action in Enum.GetValues<OrderAction>())
        {
            foreach (var from in Enum.GetValues<OrderStatus>())
            {
                var expected = Allowed.Any(a => a.Action == action && a.From == from);
                OrderStateMachine.CanApply(from, action).Should().Be(expected, $"{action} from {from}");
                if (!expected)
                {
                    FluentActions.Invoking(() => OrderStateMachine.Resolve(from, action))
                        .Should().Throw<ConflictException>();
                }
            }
        }
    }

    [Fact]
    public void TerminalStatuses_HaveNoOutgoingTransition()
    {
        foreach (var from in Enum.GetValues<OrderStatus>().Where(OrderStatusTransitions.IsTerminal))
        {
            Enum.GetValues<OrderAction>().Should().OnlyContain(a => !OrderStateMachine.CanApply(from, a));
        }
    }
}
