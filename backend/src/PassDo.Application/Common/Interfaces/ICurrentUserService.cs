namespace PassDo.Application.Common.Interfaces;

public interface ICurrentUserService
{
    Guid? UserId { get; }
    string? Email { get; }
    string? Role { get; }
    string? AdminReason { get; }
    bool IsAuthenticated { get; }
}
