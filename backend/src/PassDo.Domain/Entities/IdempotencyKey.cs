using PassDo.Domain.Common;

namespace PassDo.Domain.Entities;

/// <summary>Remembers which order a client request key produced (BR-ORD-07).</summary>
public class IdempotencyKey : BaseEntity
{
    public Guid UserId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string RequestHash { get; set; } = string.Empty;
    public Guid OrderId { get; set; }
}
