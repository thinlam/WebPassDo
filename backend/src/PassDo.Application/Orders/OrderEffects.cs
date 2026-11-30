using Microsoft.EntityFrameworkCore;
using PassDo.Application.Common.Interfaces;
using PassDo.Application.Common.Options;
using PassDo.Domain.Entities;
using PassDo.Domain.Enums;

namespace PassDo.Application.Orders;

/// <summary>Side effects shared by user actions and background jobs.</summary>
public static class OrderEffects
{
    /// <summary>BR-TMO-01: store the deadline for the status the order has just entered.</summary>
    public static void SetDeadlines(Order order, OrderPolicyOptions policy, DateTime now)
    {
        order.PaymentDueAt = order.Status == OrderStatus.AwaitingPayment ? now.AddHours(policy.PaymentTimeoutHours) : null;
        order.SellerConfirmDueAt = order.Status == OrderStatus.PendingSellerConfirmation ? now.AddHours(policy.SellerConfirmTimeoutHours) : null;
        order.PrepareDueAt = order.Status == OrderStatus.Preparing ? now.AddDays(policy.PrepareTimeoutDays) : null;
        order.HandoverDueAt = order.Status == OrderStatus.ReadyForShipment ? now.AddDays(policy.HandoverTimeoutDays) : null;
        order.AutoCompleteAt = order.Status == OrderStatus.Delivered ? now.AddDays(policy.ReturnWindowDays) : null;
    }

    /// <summary>BR-PAY-07: money already sent must be tracked until it is returned.</summary>
    public static void MarkRefundPending(Order order)
    {
        if (order.PaymentStatus is not (PaymentStatus.Paid or PaymentStatus.AwaitingConfirmation))
        {
            return;
        }

        SetPaymentStatus(order, PaymentStatus.RefundPending);
    }

    public static void SetPaymentStatus(Order order, PaymentStatus status)
    {
        order.PaymentStatus = status;
        if (order.Payment is not null)
        {
            order.Payment.Status = status;
        }
    }

    /// <summary>BR-PRD-05: give the item back to the shop window.</summary>
    public static async Task RestoreStockAsync(IApplicationDbContext context, Order order, CancellationToken ct)
    {
        var qty = await context.OrderItems
            .Where(x => x.OrderId == order.Id)
            .SumAsync(x => (int?)x.Quantity, ct) ?? 0;

        var product = await context.Products.FirstOrDefaultAsync(x => x.Id == order.ProductId, ct);
        if (product is null)
        {
            return;
        }

        product.Quantity += qty <= 0 ? 1 : qty;
        if (product.Status is ProductStatus.Reserved or ProductStatus.Sold)
        {
            product.Status = ProductStatus.Active;
        }
    }
}
