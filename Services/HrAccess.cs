using System.Security.Claims;

namespace MiniHR.Services;

/// <summary>Vai trò được xem lương, tài khoản ngân hàng và mã số thuế của người khác.</summary>
public static class HrAccess
{
    public static bool CanSeePay(ClaimsPrincipal user, params string[] extraRoles) =>
        user.Identity?.IsAuthenticated == true
        && (user.Identity.AuthenticationType == "ApiKey"
            || user.Claims.Where(c => c.Type is "role" or ClaimTypes.Role)
                .Any(c => new[] { "Admin", "HR", "Manager", "C&B", "CFO" }.Concat(extraRoles).Contains(c.Value, StringComparer.OrdinalIgnoreCase)));
}
