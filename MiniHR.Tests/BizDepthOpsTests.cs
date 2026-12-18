using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniHR.Data;
using MiniHR.Models;
using Xunit;

namespace MiniHR.Tests;

public sealed class BizDepthOpsTests : IClassFixture<HrPlatformWebFactory>
{
    private readonly HrPlatformWebFactory _factory;
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public BizDepthOpsTests(HrPlatformWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PayrollThreeStepLock_IsImmutableOnceCfoLocked()
    {
        using var hrClient = _factory.CreateRoleClient("HR", "C&B");
        using var cfoClient = _factory.CreateRoleClient("CFO", "Admin");
        using var empClient = _factory.CreateRoleClient("Nhân viên");

        // Create a dedicated payroll run for 2028-04
        var runResp = await hrClient.PostAsJsonAsync("/api/v1/payrolls", new { period = "2028-04" });
        Assert.Equal(HttpStatusCode.OK, runResp.StatusCode);
        var runId = (await runResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts)).GetProperty("id").GetInt32();

        // Precondition: approve-hr before submit-lock fails with 400
        var prematureHr = await hrClient.PostAsJsonAsync($"/api/v1/hr/payroll-runs/{runId}/approve-hr", new { note = "Sớm" });
        Assert.Equal(HttpStatusCode.BadRequest, prematureHr.StatusCode);

        // RBAC: employee cannot submit-lock
        var empForbidden = await empClient.PostAsJsonAsync($"/api/v1/hr/payroll-runs/{runId}/submit-lock", new { note = "Hack" });
        Assert.Equal(HttpStatusCode.Forbidden, empForbidden.StatusCode);

        // Step 1: submit-lock
        var s1 = await hrClient.PostAsJsonAsync($"/api/v1/hr/payroll-runs/{runId}/submit-lock", new { note = "Gửi khóa kỳ 2028-04" });
        Assert.Equal(HttpStatusCode.OK, s1.StatusCode);
        var s1Json = await s1.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.Equal("SubmittedLock", s1Json.GetProperty("lockApproval").GetProperty("stage").GetString());

        // Step 2: approve-hr
        var s2 = await hrClient.PostAsJsonAsync($"/api/v1/hr/payroll-runs/{runId}/approve-hr", new { note = "HR đã đối chiếu" });
        Assert.Equal(HttpStatusCode.OK, s2.StatusCode);
        var s2Json = await s2.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.Equal("HrApproved", s2Json.GetProperty("lockApproval").GetProperty("stage").GetString());

        // Step 3: approve-cfo -> immutable lock + SHA-256 hash
        var s3 = await cfoClient.PostAsJsonAsync($"/api/v1/hr/payroll-runs/{runId}/approve-cfo", new { note = "CFO khóa cứng" });
        Assert.Equal(HttpStatusCode.OK, s3.StatusCode);
        var s3Json = await s3.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        var lockApproval = s3Json.GetProperty("lockApproval");
        Assert.Equal("CfoLocked", lockApproval.GetProperty("stage").GetString());
        Assert.True(lockApproval.GetProperty("isImmutableLocked").GetBoolean());
        Assert.Equal(64, lockApproval.GetProperty("lockHash").GetString()!.Length);
        Assert.Equal(3, lockApproval.GetProperty("approvalSteps").GetArrayLength());

        // Immutability checks: subsequent submit-lock, approve-cfo, recalculate, reopen MUST return 409 Conflict
        Assert.Equal(HttpStatusCode.Conflict, (await hrClient.PostAsJsonAsync($"/api/v1/hr/payroll-runs/{runId}/submit-lock", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cfoClient.PostAsJsonAsync($"/api/v1/hr/payroll-runs/{runId}/approve-cfo", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await hrClient.PostAsync($"/api/v1/payrolls/{runId}/recalculate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await hrClient.PostAsJsonAsync($"/api/v1/payrolls/{runId}/reopen", new { reason = "Thử mở lại kỳ đã khóa" })).StatusCode);
    }

    [Fact]
    public async Task ShiftConflictValidator_DetectsOverlappingShifts_And_AllowsClearWindows()
    {
        using var hrClient = _factory.CreateRoleClient("HR");

        // Create employee & shift 08:00-17:30
        var empResp = await hrClient.PostAsJsonAsync("/api/v1/employees", new
        {
            code = "NV-SHIFT-GUARD",
            fullName = "Trần Kiểm Ca",
            baseSalary = 15_000_000m,
            annualLeaveDays = 12
        });
        Assert.Equal(HttpStatusCode.OK, empResp.StatusCode);
        var empId = (await empResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts)).GetProperty("id").GetInt32();

        var shiftResp = await hrClient.PostAsJsonAsync("/api/v1/shifts", new
        {
            code = "CA-HC-GUARD",
            name = "Ca Hành chính Guard",
            startTime = "08:00",
            endTime = "17:30",
            breakMinutes = 90,
            standardHours = 8m,
            graceLateMinutes = 15,
            isOvernight = false,
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, shiftResp.StatusCode);
        var shiftId = (await shiftResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts)).GetProperty("id").GetInt32();

        // Assign shift on 2028-05-10 (Wednesday)
        var assignResp = await hrClient.PostAsJsonAsync("/api/v1/shift-schedules/bulk", new
        {
            shiftId,
            employeeIds = new[] { empId },
            fromDate = "2028-05-10",
            toDate = "2028-05-10"
        });
        Assert.Equal(HttpStatusCode.OK, assignResp.StatusCode);

        // Overlapping window: 2028-05-10 09:00-13:00 VN = 02:00-06:00 UTC -> 4h overlap
        var conflictResp = await hrClient.PostAsJsonAsync("/api/v1/hr/shifts/validate-conflicts", new
        {
            employeeId = empId,
            startUtc = "2028-05-10T02:00:00Z",
            endUtc = "2028-05-10T06:00:00Z"
        });
        Assert.Equal(HttpStatusCode.OK, conflictResp.StatusCode);
        var conflictJson = await conflictResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.True(conflictJson.GetProperty("hasConflict").GetBoolean());
        Assert.True(conflictJson.GetProperty("conflictingShiftIds").GetArrayLength() >= 1);
        Assert.Equal(4m, conflictJson.GetProperty("overlapHours").GetDecimal());

        // Non-overlapping window: 2028-05-10 18:00-22:00 VN = 11:00-15:00 UTC -> no conflict
        var clearResp = await hrClient.PostAsJsonAsync("/api/v1/hr/shifts/validate-conflicts", new
        {
            employeeId = empId,
            startUtc = "2028-05-10T11:00:00Z",
            endUtc = "2028-05-10T15:00:00Z"
        });
        Assert.Equal(HttpStatusCode.OK, clearResp.StatusCode);
        var clearJson = await clearResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.False(clearJson.GetProperty("hasConflict").GetBoolean());
        Assert.Equal(0, clearJson.GetProperty("conflictingShiftIds").GetArrayLength());
        Assert.Equal(0m, clearJson.GetProperty("overlapHours").GetDecimal());
    }

    [Fact]
    public async Task MultiStepLeaveAdvanceApproval_And_BulkActions_WorkEndToEnd()
    {
        using var hrClient = _factory.CreateRoleClient("HR", "Admin");
        using var mgrClient = _factory.CreateRoleClient("Manager");
        using var empClient = _factory.CreateRoleClient("Nhân viên");

        var empResp = await hrClient.PostAsJsonAsync("/api/v1/employees", new
        {
            code = "NV-LV-MULTI",
            fullName = "Phạm Đa Cấp",
            baseSalary = 16_000_000m,
            annualLeaveDays = 12
        });
        var empId = (await empResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts)).GetProperty("id").GetInt32();

        // File 4-day annual leave (2028-06-05 .. 2028-06-08 Mon-Thu => 4 working days > 3 => needs L2)
        var leaveResp = await empClient.PostAsJsonAsync("/api/v1/leaves", new
        {
            employeeId = empId,
            type = 0,
            session = 0,
            fromDate = "2028-06-05",
            toDate = "2028-06-08",
            reason = "Nghỉ phép gia đình"
        });
        Assert.Equal(HttpStatusCode.OK, leaveResp.StatusCode);
        var leaveId = (await leaveResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts)).GetProperty("id").GetInt32();

        // Employee cannot advance approval -> 403
        Assert.Equal(HttpStatusCode.Forbidden, (await empClient.PostAsJsonAsync($"/api/v1/hr/leave-requests/{leaveId}/advance-approval", new { decision = "Approve" })).StatusCode);

        // Step 1: Manager Escalate -> PendingL2 (3)
        var escResp = await mgrClient.PostAsJsonAsync($"/api/v1/hr/leave-requests/{leaveId}/advance-approval", new
        {
            decision = "Escalate",
            comment = "Nghỉ > 3 ngày, chuyển HR xem xét"
        });
        Assert.Equal(HttpStatusCode.OK, escResp.StatusCode);
        var escJson = await escResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.Equal(3, escJson.GetProperty("status").GetInt32());

        // Step 2: HR Return -> Pending (0)
        var retResp = await hrClient.PostAsJsonAsync($"/api/v1/hr/leave-requests/{leaveId}/advance-approval", new
        {
            decision = "Return",
            comment = "Bổ sung người bàn giao"
        });
        Assert.Equal(HttpStatusCode.OK, retResp.StatusCode);
        var retJson = await retResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.Equal(0, retJson.GetProperty("status").GetInt32());

        // Step 3: Manager Approve L1 -> PendingL2 (3)
        var l1Resp = await mgrClient.PostAsJsonAsync($"/api/v1/hr/leave-requests/{leaveId}/advance-approval", new
        {
            decision = "Approve",
            comment = "Quản lý đồng ý C1"
        });
        Assert.Equal(HttpStatusCode.OK, l1Resp.StatusCode);
        Assert.Equal(3, (await l1Resp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts)).GetProperty("status").GetInt32());

        // Step 4: HR Approve L2 -> Approved (1) & deduct 4 days from 12 -> 8
        var l2Resp = await hrClient.PostAsJsonAsync($"/api/v1/hr/leave-requests/{leaveId}/advance-approval", new
        {
            decision = "Approve",
            comment = "HR phê duyệt C2"
        });
        Assert.Equal(HttpStatusCode.OK, l2Resp.StatusCode);
        var l2Json = await l2Resp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.Equal(1, l2Json.GetProperty("status").GetInt32());
        Assert.Equal(8m, l2Json.GetProperty("remainingLeaveDays").GetDecimal());
        Assert.Equal(4, l2Json.GetProperty("approvalHistory").GetArrayLength());

        // Bulk leave action & bulk employee action
        var lv2Resp = await empClient.PostAsJsonAsync("/api/v1/leaves", new
        {
            employeeId = empId,
            type = 0,
            session = 1,
            fromDate = "2028-06-12",
            toDate = "2028-06-12",
            reason = "Khám sức khỏe buổi sáng"
        });
        var lv2Id = (await lv2Resp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts)).GetProperty("id").GetInt32();

        var bulkLvResp = await hrClient.PostAsJsonAsync("/api/v1/hr/leave-requests/bulk-action", new
        {
            ids = new[] { lv2Id },
            decision = "Approve",
            comment = "Duyệt hàng loạt"
        });
        Assert.Equal(HttpStatusCode.OK, bulkLvResp.StatusCode);
        var bulkLvJson = await bulkLvResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.Equal(1, bulkLvJson.GetProperty("processedCount").GetInt32());

        var bulkEmpResp = await hrClient.PostAsJsonAsync("/api/v1/employees/bulk-action", new
        {
            ids = new[] { empId },
            action = "SetOnLeave"
        });
        Assert.Equal(HttpStatusCode.OK, bulkEmpResp.StatusCode);
        var bulkEmpJson = await bulkEmpResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.Equal(1, bulkEmpJson.GetProperty("processedCount").GetInt32());
    }

    [Fact]
    public async Task EssEndpoints_ReturnSelfScopedPayslipsAndLeaveBalance()
    {
        using var empClient = _factory.CreateRoleClient("Nhân viên");

        var balResp = await empClient.GetAsync("/api/v1/hr/ess/my-leave-balance");
        Assert.Equal(HttpStatusCode.OK, balResp.StatusCode);
        var balJson = await balResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.Equal("SELF_ONLY", balJson.GetProperty("scope").GetString());
        Assert.True(balJson.GetProperty("employeeId").GetInt32() > 0);
        Assert.True(balJson.GetProperty("annualLeaveDays").GetInt32() > 0);

        var payResp = await empClient.GetAsync("/api/v1/hr/ess/my-payslips");
        Assert.Equal(HttpStatusCode.OK, payResp.StatusCode);
        var payJson = await payResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.Equal("SELF_ONLY", payJson.GetProperty("scope").GetString());
        Assert.True(payJson.GetProperty("payslips").GetArrayLength() >= 1);
    }

    [Fact]
    public async Task BiDrilldown_And_SharedSnapshotWithExpiry_WorkEndToEnd()
    {
        using var hrClient = _factory.CreateRoleClient("HR", "C&B");
        using var anonClient = _factory.CreateClient();

        // 1. BI Drilldown by department & pit_bracket
        var ctcDrill = await hrClient.GetFromJsonAsync<JsonElement>("/api/v1/bi/drilldown?metric=ctc&dimension=department&value=KD&page=1", JsonOpts);
        Assert.True(ctcDrill.GetProperty("totalCount").GetInt32() >= 1);
        Assert.True(ctcDrill.GetProperty("summary").GetProperty("totalAmount").GetDecimal() > 0m);

        var pitDrill = await hrClient.GetFromJsonAsync<JsonElement>("/api/v1/bi/drilldown?metric=pit_bracket&dimension=bracket&value=B0&page=1", JsonOpts);
        Assert.True(pitDrill.GetProperty("items").ValueKind == JsonValueKind.Array);

        // 2. Shared Snapshot requires auth on POST
        var unauthPost = await anonClient.PostAsJsonAsync("/api/v1/bi/snapshots", new { title = "Unauth", expiresInDays = 3 });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthPost.StatusCode);

        // Create signed snapshot
        var createSnap = await hrClient.PostAsJsonAsync("/api/v1/bi/snapshots", new
        {
            viewId = "bi-ctc",
            title = "Snapshot Chi phí Nhân sự Test",
            filtersJson = "{\"tab\":\"ctc\"}",
            expiresInDays = 7
        });
        Assert.Equal(HttpStatusCode.OK, createSnap.StatusCode);
        var snapJson = await createSnap.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        var token = snapJson.GetProperty("token").GetString()!;
        Assert.NotEmpty(token);

        // Public token-authenticated read succeeds
        var getSnap = await anonClient.GetAsync($"/api/v1/bi/snapshots/{Uri.EscapeDataString(token)}");
        Assert.Equal(HttpStatusCode.OK, getSnap.StatusCode);
        var getSnapJson = await getSnap.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.True(getSnapJson.GetProperty("readOnly").GetBoolean());
        Assert.Equal("Snapshot Chi phí Nhân sự Test", getSnapJson.GetProperty("title").GetString());
        Assert.True(getSnapJson.GetProperty("viewCount").GetInt32() >= 1);

        // Tampered token rejected (401)
        var tampered = await anonClient.GetAsync($"/api/v1/bi/snapshots/{Uri.EscapeDataString(token + "x")}");
        Assert.Equal(HttpStatusCode.Unauthorized, tampered.StatusCode);

        // Expired snapshot rejected with 410 Gone
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await db.SharedSnapshots.IgnoreQueryFilters().FirstAsync(s => s.Token == token);
            row.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-5);
            await db.SaveChangesAsync();
        }
        var expiredResp = await anonClient.GetAsync($"/api/v1/bi/snapshots/{Uri.EscapeDataString(token)}");
        Assert.Equal(HttpStatusCode.Gone, expiredResp.StatusCode);
    }
}
