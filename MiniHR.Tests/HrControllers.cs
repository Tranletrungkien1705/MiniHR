using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MiniHR.Controllers;
using MiniHR.Services;

namespace MiniHR.Tests;

internal static class HrControllers
{
    /// <summary>ExportController gọi trực tiếp với người dùng vai trò HR.</summary>
    public static ExportController Export(IHrExportService svc) => new(svc, null!)
    {
        ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", "HR")], "Test")) }
        }
    };
}
