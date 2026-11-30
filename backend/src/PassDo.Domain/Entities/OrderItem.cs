using PassDo.Domain.Common;

namespace PassDo.Domain.Entities;

public class OrderItem : BaseEntity
{
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string? ProductImageUrl { get; set; }
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }

    // Listing as it was when ordered, kept as dispute evidence (BR-PRD-09).
    public string? DescriptionSnapshot { get; set; }
    public string? ConditionSnapshot { get; set; }
    public string? ImageUrlsSnapshot { get; set; }

    public Order Order { get; set; } = null!;
    public Product Product { get; set; } = null!;
}
