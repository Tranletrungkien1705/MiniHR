using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniHR.Data;
using Xunit;

namespace MiniHR.Tests;

public sealed class HrPlatformWebFactory : WebApplicationFactory<Program>, IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"minihr_plat_{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SSO_AUTHORITY")))
            Environment.SetEnvironmentVariable("SSO_AUTHORITY", "https://minisso-pw2f.onrender.com");
        builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}");
        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = HrRoleAuthHandler.SchemeName;
                options.DefaultChallengeScheme = HrRoleAuthHandler.SchemeName;
                options.DefaultScheme = HrRoleAuthHandler.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, HrRoleAuthHandler>(HrRoleAuthHandler.SchemeName, _ => { });
        });
    }

    public HttpClient CreateRoleClient(params string[] roles)
    {
        var client = CreateClient();
        if (roles.Length > 0)
        {
            client.DefaultRequestHeaders.Add(HrRoleAuthHandler.HeaderName, string.Join(",", roles));
        }
        return client;
    }

    public new void Dispose()
    {
        base.Dispose();
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
        {
            try { File.Delete(_dbPath); } catch { }
        }
    }
}

public sealed class HrRoleAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "HrRoleTest";
    public const string HeaderName = "X-Test-Roles";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(HeaderName, out var rawRoles) || string.IsNullOrWhiteSpace(rawRoles))
            return Task.FromResult(AuthenticateResult.NoResult());

        var roles = rawRoles.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var claims = new List<Claim>
        {
            new("sub", $"hr-{string.Join("-", roles)}"),
            new("name", "HR Test Operator"),
            new("email", "operator@minihr.local")
        };
        foreach (var r in roles) claims.Add(new Claim("role", r));

        var identity = new ClaimsIdentity(claims, SchemeName, "name", "role");
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}

public sealed class PlatformCopilotAndConsentTests : IClassFixture<HrPlatformWebFactory>
{
    private readonly HrPlatformWebFactory _factory;

    public PlatformCopilotAndConsentTests(HrPlatformWebFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("https://minihr-yukw.onrender.com", true)]
    [InlineData("https://ke-la.onrender.com", false)]
    [InlineData("http://minihr-yukw.onrender.com", false)]
    public async Task Cors_ChiNhanHostCuaApp(string origin, bool allowed)
    {
        using var client = _factory.CreateClient();
        using var req = new HttpRequestMessage(HttpMethod.Get, "/healthz");
        req.Headers.Add("Origin", origin);
        using var res = await client.SendAsync(req);
        Assert.Equal(allowed, res.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task ConsentEndpoints_EnforceTier1_AndPersistExportRevoke()
    {
        using var client = _factory.CreateRoleClient("C&B");

        var policyResp = await client.GetAsync("/api/v1/consent/policy");
        Assert.Equal(HttpStatusCode.OK, policyResp.StatusCode);
        var policyJson = await policyResp.Content.ReadAsStringAsync();
        Assert.Contains("2026.1", policyJson);

        var badResp = await client.PostAsJsonAsync("/api/v1/consent/accept", new
        {
            userId = "hr-C&B",
            email = "operator@minihr.local",
            fullName = "Hoàng Lan Hương",
            consentProfileAndLogin = false,
            consentPreferencesAndAiHistory = true
        });
        Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);

        var okResp = await client.PostAsJsonAsync("/api/v1/consent/accept", new
        {
            userId = "hr-C&B",
            email = "operator@minihr.local",
            fullName = "Hoàng Lan Hương",
            role = "C&B",
            systemCode = "MiniHR",
            consentProfileAndLogin = true,
            consentPreferencesAndAiHistory = true
        });
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);

        var statusResp = await client.GetFromJsonAsync<JsonElement>("/api/v1/consent/me");
        Assert.True(statusResp.GetProperty("hasAcceptedTier1").GetBoolean());
        Assert.True(statusResp.GetProperty("hasAcceptedTier2").GetBoolean());

        var exportResp = await client.GetAsync("/api/v1/consent/export");
        Assert.Equal(HttpStatusCode.OK, exportResp.StatusCode);
        Assert.Contains("operator@minihr.local", await exportResp.Content.ReadAsStringAsync());

        var revokeResp = await client.PostAsJsonAsync("/api/v1/consent/revoke", new
        {
            userId = "hr-C&B",
            revokeTier2Only = true
        });
        Assert.Equal(HttpStatusCode.OK, revokeResp.StatusCode);

        var afterRevoke = await client.GetFromJsonAsync<JsonElement>("/api/v1/consent/me");
        Assert.True(afterRevoke.GetProperty("hasAcceptedTier1").GetBoolean());
        Assert.False(afterRevoke.GetProperty("hasAcceptedTier2").GetBoolean());
    }

    [Fact]
    public async Task HrCopilot_NeverServesVisitors_OrAccountsWithoutARole()
    {
        string[] asks = ["Tính thử lương NET/GROSS mức lương 25 triệu 1 người phụ thuộc", "Kiểm tra phép năm của nhân viên NV0002", "Danh sách ứng viên và lịch phỏng vấn đang mở", "Tạo đơn xin nghỉ phép năm cho NV0002 ngày mai lý do việc gia đình", "Danh sách nhân viên và mức lương"];
        using var staff = _factory.CreateRoleClient("Nhân viên");
        var drafted = await staff.PostAsJsonAsync("/api/v1/copilot/chat", new { message = asks[3] });
        var actionId = (await drafted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("pendingAction").GetProperty("actionId").GetString();

        List<string> secrets;
        int leaves;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            secrets = [.. await db.Employees.IgnoreQueryFilters().Select(e => e.FullName).ToListAsync(), .. await db.Candidates.IgnoreQueryFilters().Select(c => c.FullName).ToListAsync()];
            leaves = await db.Leaves.IgnoreQueryFilters().CountAsync();
        }
        Assert.NotEmpty(secrets);

        using var visitor = _factory.CreateClient();
        using var noRole = _factory.CreateRoleClient(",");
        foreach (var (who, blocked) in new[] { (visitor, HttpStatusCode.Unauthorized), (noRole, HttpStatusCode.Forbidden) })
        {
            foreach (var message in asks)
            {
                var r = await who.PostAsJsonAsync("/api/v1/copilot/chat", new { message, role = "Admin" });
                var body = await r.Content.ReadAsStringAsync();
                Assert.DoesNotContain(secrets, body.Contains);
                if (who == visitor || message != asks[4]) Assert.Equal(blocked, r.StatusCode);
            }
            Assert.Equal(0, (await who.GetFromJsonAsync<JsonElement>("/api/v1/copilot/meta")).GetProperty("allowedTools").GetArrayLength());
            var confirm = await who.PostAsync($"/api/v1/copilot/confirm/{actionId}", null);
            Assert.False(confirm.IsSuccessStatusCode);
        }
        foreach (var path in new[] { "history", "apis", "audit" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync($"/api/v1/copilot/{path}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PostAsync($"/api/v1/copilot/cancel/{actionId}", null)).StatusCode);
        using (var scope = _factory.Services.CreateScope())
            Assert.Equal(leaves, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Leaves.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task HrCopilot_EnforcesRbac_RealPayrollAndAtsTools_AndConfirmBeforeWriteLeave()
    {
        using var guestClient = _factory.CreateRoleClient("Guest");
        using var empClient = _factory.CreateRoleClient("Nhân viên");
        using var cbClient = _factory.CreateRoleClient("C&B");
        using var recClient = _factory.CreateRoleClient("Tuyển dụng");

        // 1. Guest has 0 tools and is blocked by RBAC
        var guestMeta = await guestClient.GetFromJsonAsync<JsonElement>("/api/v1/copilot/meta");
        Assert.Equal(0, guestMeta.GetProperty("allowedTools").GetArrayLength());
        var guestBlocked = await guestClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Kiểm tra phép năm của nhân viên NV0002" });
        Assert.True(guestBlocked.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

        // 2. Meta exposes role-filtered tools for Nhân viên
        var empMeta = await empClient.GetFromJsonAsync<JsonElement>("/api/v1/copilot/meta");
        Assert.Equal("HrCopilot", empMeta.GetProperty("persona").GetProperty("botName").GetString());
        var empTools = empMeta.GetProperty("allowedTools").EnumerateArray().Select(x => x.GetProperty("name").GetString()).ToList();
        Assert.Contains("check_employee_leave_balance", empTools);
        Assert.Contains("create_leave_request_draft", empTools);
        Assert.DoesNotContain("calculate_vn_2026_payroll_preview", empTools);
        Assert.DoesNotContain("list_active_candidates_and_interviews", empTools);

        // 3. Nhân viên can read leave balance, but is blocked from C&B Payroll & ATS
        var leaveBalResp = await empClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Kiểm tra phép năm của nhân viên NV0002" });
        Assert.Equal(HttpStatusCode.OK, leaveBalResp.StatusCode);
        var leaveBalJson = await leaveBalResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("check_employee_leave_balance", leaveBalJson.GetProperty("toolExecuted").GetString());
        Assert.Contains("NV0002", leaveBalJson.GetProperty("reply").GetString());
        Assert.Equal(1, leaveBalJson.GetProperty("table").GetProperty("rows").GetArrayLength());

        var empDeniedPayroll = await empClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Tính thử lương NET/GROSS mức lương 25 triệu 1 người phụ thuộc" });
        Assert.Equal(HttpStatusCode.Forbidden, empDeniedPayroll.StatusCode);

        var empDeniedAts = await empClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Danh sách ứng viên và lịch phỏng vấn đang mở" });
        Assert.Equal(HttpStatusCode.Forbidden, empDeniedAts.StatusCode);

        // 4. C&B can calculate VN 2026 payroll preview, blocked from ATS
        var cbPayrollResp = await cbClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Tính thử lương NET/GROSS mức lương 25 triệu 1 người phụ thuộc" });
        Assert.Equal(HttpStatusCode.OK, cbPayrollResp.StatusCode);
        var cbPayrollJson = await cbPayrollResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("calculate_vn_2026_payroll_preview", cbPayrollJson.GetProperty("toolExecuted").GetString());
        Assert.Contains("NET", cbPayrollJson.GetProperty("reply").GetString());
        Assert.True(cbPayrollJson.GetProperty("table").GetProperty("rows").GetArrayLength() >= 6);

        var cbDeniedAts = await cbClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Danh sách ứng viên và lịch phỏng vấn đang mở" });
        Assert.Equal(HttpStatusCode.Forbidden, cbDeniedAts.StatusCode);

        // 5. Tuyển dụng can list ATS candidates & interviews, blocked from C&B Payroll
        var recAtsResp = await recClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Danh sách ứng viên và lịch phỏng vấn đang mở" });
        Assert.Equal(HttpStatusCode.OK, recAtsResp.StatusCode);
        var recAtsJson = await recAtsResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("list_active_candidates_and_interviews", recAtsJson.GetProperty("toolExecuted").GetString());
        Assert.True(recAtsJson.GetProperty("table").GetProperty("rows").GetArrayLength() >= 1);

        var recDeniedPayroll = await recClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Tính thử lương NET/GROSS mức lương 25 triệu 1 người phụ thuộc" });
        Assert.Equal(HttpStatusCode.Forbidden, recDeniedPayroll.StatusCode);

        // 6. Confirm-Before-Write: staging leave request does NOT persist until confirmed
        int leavesBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            leavesBefore = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Leaves.IgnoreQueryFilters().CountAsync();
        }

        var draftResp = await empClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Tạo đơn xin nghỉ phép năm cho NV0002 ngày mai lý do việc gia đình" });
        Assert.Equal(HttpStatusCode.OK, draftResp.StatusCode);
        var draftJson = await draftResp.Content.ReadFromJsonAsync<JsonElement>();
        var actionId = draftJson.GetProperty("pendingAction").GetProperty("actionId").GetString()!;
        Assert.False(string.IsNullOrWhiteSpace(actionId));

        using (var scope = _factory.Services.CreateScope())
        {
            Assert.Equal(leavesBefore, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Leaves.IgnoreQueryFilters().CountAsync());
        }

        var confResp = await empClient.PostAsync($"/api/v1/copilot/confirm/{actionId}", null);
        Assert.Equal(HttpStatusCode.OK, confResp.StatusCode);
        var confJson = await confResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("create_leave_request_draft", confJson.GetProperty("toolExecuted").GetString());
        Assert.StartsWith("LV-", confJson.GetProperty("entityCode").GetString());

        using (var scope = _factory.Services.CreateScope())
        {
            Assert.Equal(leavesBefore + 1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Leaves.IgnoreQueryFilters().CountAsync());
        }

        // 7. Cancel flow must not mutate DB
        var draft2Resp = await empClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Tạo đơn xin nghỉ phép năm cho NV0005 ngày mai lý do khám sức khỏe" });
        Assert.Equal(HttpStatusCode.OK, draft2Resp.StatusCode);
        var actionId2 = (await draft2Resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("pendingAction").GetProperty("actionId").GetString()!;

        var cancelResp = await empClient.PostAsync($"/api/v1/copilot/cancel/{actionId2}", null);
        Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            Assert.Equal(leavesBefore + 1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Leaves.IgnoreQueryFilters().CountAsync());
        }
    }
}
