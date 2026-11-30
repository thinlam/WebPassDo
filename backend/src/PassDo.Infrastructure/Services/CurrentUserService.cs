using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using PassDo.Application.Common.Interfaces;

namespace PassDo.Infrastructure.Services;

public class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUserService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? UserId
    {
        get
        {
            var value = _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? _httpContextAccessor.HttpContext?.User?.FindFirstValue("sub");

            return Guid.TryParse(value, out var userId) ? userId : null;
        }
    }

    public string? Email =>
        _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.Email);

    public string? Role =>
        _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.Role);

    // Sent URL-encoded because HTTP headers cannot carry Vietnamese text.
    public string? AdminReason
    {
        get
        {
            var raw = _httpContextAccessor.HttpContext?.Request.Headers["X-Admin-Reason"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            var text = Uri.UnescapeDataString(raw);
            return text.Length > 1000 ? text[..1000] : text;
        }
    }

    public bool IsAuthenticated =>
        _httpContextAccessor.HttpContext?.User?.Identity?.IsAuthenticated ?? false;
}
