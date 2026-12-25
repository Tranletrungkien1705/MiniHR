using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MiniHR.Data;
using MiniHR.Endpoints;
using MiniHR.Models;
using MiniHR.Services;
using Serilog;
using VinaCore.Core;
using VinaCore.Core.Auth;

JwtSecurityTokenHandler.DefaultMapInboundClaims = false;
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
FleetObs.ConfigureLogger("minihr");
MiniHrPdfWriter.EnsureFontResolver();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();
builder.WebHost.UseUrls($"http://0.0.0.0:{Environment.GetEnvironmentVariable("PORT") ?? "8080"}");

var conn = Environment.GetEnvironmentVariable("CONNECTION_STRING")
    ?? builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=minihr.db";
builder.Services.AddDbContext<AppDbContext>(o =>
{
    if (DbUtil.IsPostgres(conn)) o.UseNpgsql(DbUtil.ToNpgsql(conn));
    else o.UseSqlite(conn);
});
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped<IHrService, HrService>();
builder.Services.AddScoped<IHrExportService, HrExportService>();
builder.Services.AddScoped<EmployeeSelfService>();
builder.Services.AddScoped<HrOpsService>();
builder.Services.AddScoped<BiPulseAlertService>();
if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddHostedService<AlertEvaluationWorker>();
}
builder.Services.AddHttpClient();
builder.Services.AddMiniHrVinaPlatform(conn);
builder.Services.AddHrStatutoryEssSuite(conn);

var ssoAuthority = Environment.GetEnvironmentVariable("SSO_AUTHORITY");
if (string.IsNullOrWhiteSpace(ssoAuthority))
    throw new InvalidOperationException("Missing required environment variable SSO_AUTHORITY.");
var ssoClientSecret = Environment.GetEnvironmentVariable("SSO_CLIENT_SECRET") ?? string.Empty;
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.Authority = ssoAuthority;
    o.RequireHttpsMetadata = ssoAuthority.StartsWith("https");
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = ssoAuthority,
        ValidateAudience = false,
        ValidateLifetime = true,
        NameClaimType = "name",
        RoleClaimType = "role"
    };
    o.Events = new JwtBearerEvents
    {
        OnMessageReceived = ctx =>
        {
            if (string.IsNullOrEmpty(ctx.Token) && ctx.Request.Cookies.TryGetValue("vc_access_token", out var cookieToken))
                ctx.Token = cookieToken;
            return Task.CompletedTask;
        }
    };
});
var anonymousApiPrefixes = new[] { "/api/auth", "/api/v1/auth", "/api/v1/consent", "/api/v1/copilot" };
var anonymousExact = new[] { "/health", "/healthz" };
static bool IsAnonymousPath(HttpRequest req)
{
    var p = req.Path;
    if (!p.StartsWithSegments("/api") // static files + SPA fallback
        || p.StartsWithSegments("/api/auth") || p.StartsWithSegments("/api/v1/auth")
        || p.StartsWithSegments("/api/v1/consent") || p.StartsWithSegments("/api/v1/copilot")
        || p.StartsWithSegments("/api/seed-status"))
        return true;

    // Public token-authenticated BI shared snapshot read
    if (HttpMethods.IsGet(req.Method) &&
        p.StartsWithSegments("/api/v1/bi/snapshots", out var rem) &&
        rem.HasValue && rem.Value.Length > 1)
        return true;

    return false;
}
static HttpContext? ResolveHttp(object? res) => res switch
{
    HttpContext h => h,
    Microsoft.AspNetCore.Mvc.Filters.FilterContext f => f.HttpContext,
    _ => null
};
var apiGuardPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
    .RequireAssertion(c =>
    {
        if (c.User.Identity?.IsAuthenticated == true) return true;
        var http = ResolveHttp(c.Resource);
        return http != null && (IsAnonymousPath(http.Request) ||
            http.Request.Path.StartsWithSegments("/health") || http.Request.Path.StartsWithSegments("/healthz"));
    }).Build();
builder.Services.AddAuthorization(o => o.FallbackPolicy = apiGuardPolicy);
builder.Services.AddFleetObs();
builder.Services.AddControllers(o => o.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter(apiGuardPolicy)));
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    // Không app nào gọi chéo sang đây kèm cookie: chỉ nhận đúng host của app; localhost cho máy phát triển.
    .SetIsOriginAllowed(origin =>
        Uri.TryCreate(origin, UriKind.Absolute, out var u) &&
        (u.Host is "localhost" or "127.0.0.1"
            ? !builder.Environment.IsProduction()
            : u.Scheme == "https" && u.Host == "minihr-yukw.onrender.com"))
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();
var fwdOpts = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost
};
fwdOpts.KnownNetworks.Clear();
fwdOpts.KnownProxies.Clear();
app.UseForwardedHeaders(fwdOpts);

var isPostgres = DbUtil.IsPostgres(conn);
var seedState = "pending";
string? seedError = null;
if (isPostgres)
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        _ = Task.Run(async () =>
        {
            seedState = "running";
            for (var attempt = 1; attempt <= 4; attempt++)
            {
                try
                {
                    await using var startupLock = await VinaCore.Core.Data.VinaSafeMigrator.LockStartupAsync(conn, "minihr");
                    using var scope = app.Services.CreateScope();
                    await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
                    seedState = "ok";
                    seedError = null;
                    Log.Information("MiniHR Postgres seed completed on attempt {Attempt}", attempt);
                    break;
                }
                catch (Exception ex)
                {
                    var inner = ex.InnerException ?? ex;
                    seedState = $"error_attempt_{attempt}";
                    seedError = inner is Npgsql.PostgresException pg
                        ? $"PG {pg.SqlState} table={pg.TableName} col={pg.ColumnName} constraint={pg.ConstraintName}: {pg.MessageText}"
                        : $"{inner.GetType().Name}: {(inner.Message.Length > 180 ? inner.Message[..180] : inner.Message)}";
                    Log.Error(ex, "MiniHR Postgres seed failed (attempt {Attempt}/4)", attempt);
                    if (attempt < 4) await Task.Delay(TimeSpan.FromSeconds(attempt * 3));
                }
            }
        });
    });
}
else
{
    using var scope = app.Services.CreateScope();
    await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    seedState = "ok";
}

app.UseFleetObs();
FleetObs.ReportLicense(ssoAuthority, "minihr");
app.UseCors();
app.UseVinaSsoSilentRefresh();
app.UseAuthentication();

app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/healthz") ||
        ctx.Request.Path.StartsWithSegments("/api/seed-status") ||
        ctx.Request.Path.StartsWithSegments("/favicon.ico"))
    {
        await next();
        return;
    }

    var headerKey = ctx.Request.Headers["X-Api-Key"].FirstOrDefault();
    var key = headerKey;
    if (string.IsNullOrWhiteSpace(key)) ctx.Request.Cookies.TryGetValue(TenantContext.CookieName, out key);
    if (!string.IsNullOrWhiteSpace(key))
    {
        using var lookup = app.Services.CreateScope();
        var ldb = lookup.ServiceProvider.GetRequiredService<AppDbContext>();
        var org = await ldb.Orgs.FirstOrDefaultAsync(o => o.ApiKey == key);
        if (org != null)
        {
            // Khóa mặc định nằm trong mã nguồn nên ở Production chỉ chọn đơn vị, không được coi là đăng nhập.
            if (app.Environment.IsProduction() && key == TenantContext.DefaultApiKey) headerKey = null;
            ctx.RequestServices.GetRequiredService<ITenantContext>().OrgId = org.Id;
            // Valid X-Api-Key header matching an Org in DB => authenticated principal
            if (!string.IsNullOrWhiteSpace(headerKey) && ctx.User.Identity?.IsAuthenticated != true)
            {
                ctx.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                    new[] { new System.Security.Claims.Claim("org_id", org.Id.ToString()), new System.Security.Claims.Claim("auth_method", "api-key") },
                    "ApiKey"));
            }
        }
    }
    await next();
});
app.UseAuthorization();
app.Use(MiniHR.Services.AccountGate.InvokeAsync);
app.Use(MiniHR.Services.SessionTenant.InvokeAsync);

app.MapGet("/favicon.ico", () =>
{
    const string svg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 32 32'><rect width='32' height='32' rx='8' fill='#00703c'/><text x='16' y='21' text-anchor='middle' fill='white' font-family='sans-serif' font-size='14' font-weight='bold'>MH</text></svg>";
    return Results.Bytes(Encoding.UTF8.GetBytes(svg), "image/svg+xml");
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/healthz", () => "ok");
app.MapGet("/api/seed-status", () => Results.Ok(new { app = "minihr", provider = isPostgres ? "postgres" : "sqlite", seedState, seedError })).AllowAnonymous();
app.MapGet("/api/headcount", async (IHrService svc) => Results.Ok(new { headcount = (await svc.DashboardAsync()).Headcount }));

static IResult? EnforceMinimalApiRole(System.Security.Claims.ClaimsPrincipal user, params string[] allowedRoles)
{
    if (user.Identity?.IsAuthenticated != true) return Results.Unauthorized();
    if (string.Equals(user.Identity.AuthenticationType, "ApiKey", StringComparison.Ordinal)) return null;
    var roles = user.Claims
        .Where(c => c.Type == "role" || c.Type == System.Security.Claims.ClaimTypes.Role)
        .Select(c => c.Value)
        .Where(v => !string.IsNullOrWhiteSpace(v))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
    if (roles.Contains("Guest") || !allowedRoles.Any(r => roles.Contains(r)))
        return Results.Forbid();
    return null;
}

app.MapPost("/api/orgs/register", async (HttpContext http, RegisterOrgDto dto, AppDbContext db) =>
{
    if (EnforceMinimalApiRole(http.User, "Admin") is { } deny) return deny;
    if (string.IsNullOrWhiteSpace(dto.Name)) return Results.BadRequest(new { error = "Cần Name." });
    var org = new Org { Name = dto.Name.Trim(), ApiKey = "hr_" + Guid.NewGuid().ToString("N"), CreatedAt = VnTime.Now };
    db.Orgs.Add(org); await db.SaveChangesAsync();
    return Results.Ok(new { orgId = org.Id, apiKey = org.ApiKey });
});

// Import phòng ban thật (dedupe theo Code)
app.MapPost("/api/import/departments", async (HttpContext http, List<ImportDeptDto> rows, AppDbContext db, ITenantContext tc) =>
{
    if (EnforceMinimalApiRole(http.User, "Admin", "HR") is { } deny) return deny;
    if (rows == null || rows.Count == 0) return Results.BadRequest(new { error = "Không có dữ liệu." });
    int added = 0, skipped = 0;
    var orgId = tc.OrgId;
    var existCodes = db.Departments.Where(d => d.OrgId == orgId).Select(d => d.Code).ToHashSet();
    foreach (var row in rows)
    {
        if (string.IsNullOrWhiteSpace(row.Code)) { skipped++; continue; }
        if (existCodes.Contains(row.Code.Trim())) { skipped++; continue; }
        var code = row.Code.Trim();
        db.Departments.Add(new Department { OrgId = orgId, Code = code, Name = row.Name?.Trim() ?? code, CostCenterCode = $"CC-{code}" });
        existCodes.Add(code); added++;
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { added, skipped, total = added + skipped });
});

// Import nhân viên thật (dedupe theo Code)
app.MapPost("/api/import/employees", async (HttpContext http, List<ImportEmpDto> rows, AppDbContext db, ITenantContext tc) =>
{
    if (EnforceMinimalApiRole(http.User, "Admin", "HR") is { } deny) return deny;
    if (rows == null || rows.Count == 0) return Results.BadRequest(new { error = "Không có dữ liệu." });
    int added = 0, skipped = 0;
    var orgId = tc.OrgId;
    var existCodes = db.Employees.Where(e => e.OrgId == orgId).Select(e => e.Code).ToHashSet();
    foreach (var row in rows)
    {
        if (string.IsNullOrWhiteSpace(row.Code)) { skipped++; continue; }
        if (existCodes.Contains(row.Code.Trim())) { skipped++; continue; }
        int? deptId = null;
        if (!string.IsNullOrWhiteSpace(row.DeptCode))
        {
            var dept = db.Departments.FirstOrDefault(d => d.OrgId == orgId && d.Code == row.DeptCode.Trim());
            deptId = dept?.Id;
        }
        db.Employees.Add(new Employee
        {
            OrgId = orgId, Code = row.Code.Trim(), FullName = row.FullName?.Trim() ?? row.Code.Trim(),
            Position = row.Position, DepartmentId = deptId, Phone = row.Phone, Email = row.Email,
            JoinDate = row.JoinDate ?? VnTime.Today, BaseSalary = row.BaseSalary,
            InsuranceSalary = row.BaseSalary,
            Status = EmpStatus.Active
        });
        existCodes.Add(row.Code.Trim()); added++;
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { added, skipped, total = added + skipped });
});

app.MapVinaSsoAuthEndpoints(o =>
{
    o.Authority = ssoAuthority;
    o.LegacyPasswordClientSecret = ssoClientSecret;
});
app.MapControllers();
app.MapHrStatutoryEssEndpoints();
app.UseVinaCorePlatform();
app.MapFallbackToFile("index.html");
app.Run();

record RegisterOrgDto(string Name);
record ImportDeptDto(string? Code, string? Name);
record ImportEmpDto(string? Code, string? FullName, string? Position, string? DeptCode, string? Phone, string? Email, DateTime? JoinDate, decimal BaseSalary);

public partial class Program { }
