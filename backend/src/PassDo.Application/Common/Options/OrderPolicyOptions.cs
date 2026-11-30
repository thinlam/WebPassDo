namespace PassDo.Application.Common.Options;

/// <summary>Deadlines and limits for the order flow (docs/business/08). Bound from the "OrderPolicy" section.</summary>
public class OrderPolicyOptions
{
    public const string SectionName = "OrderPolicy";

    public int PaymentTimeoutHours { get; set; } = 24;
    public int SellerConfirmTimeoutHours { get; set; } = 48;
    public int PrepareTimeoutDays { get; set; } = 3;
    public int HandoverTimeoutDays { get; set; } = 3;
    public int ReturnWindowDays { get; set; } = 3;
    public int RefundConfirmTimeoutDays { get; set; } = 3;
    public int ProofMaxAttempts { get; set; } = 3;
    public int ReturnWithdrawGraceHours { get; set; } = 24;
    public int SellerReturnResponseHours { get; set; } = 48;
    public int ReturnShipDeadlineDays { get; set; } = 5;
    public int ReturnReceiveConfirmDays { get; set; } = 3;
    public int DisputeResolveSlaDays { get; set; } = 5;
    public int SellerPaymentConfirmSlaHours { get; set; } = 12;
    public int RefundProofDueDays { get; set; } = 3;
    public int EvidenceMaxFiles { get; set; } = 6;
    public int ProofMaxSizeMB { get; set; } = 10;
    public bool JobsEnabled { get; set; } = true;
    public int JobIntervalMinutes { get; set; } = 5;
    public int JobBatchSize { get; set; } = 200;
    public int JobSafetyMarginMinutes { get; set; } = 10;
}
