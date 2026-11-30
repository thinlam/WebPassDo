namespace PassDo.Domain.Enums;

public enum PaymentStatus
{
    Unpaid = 0,
    AwaitingConfirmation = 1,
    Paid = 2,
    Refunded = 3,
    RefundPending = 4
}
