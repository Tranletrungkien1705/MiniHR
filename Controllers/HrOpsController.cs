using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniHR.Data;
using MiniHR.Models;
using MiniHR.Services;

namespace MiniHR.Controllers;

[ApiController]
[Authorize]
[Route("api/v1")]
[Produces("application/json")]
public class HrOpsController(
    HrOpsService ops,
    BiPulseAlertService biPulse,
    EmployeeSelfService ess,
    IHrService hrSvc,
    ICache cache,
    AppDbContext db) : ControllerBase
{
    private (string actor, string role) ResolveActorInfo()
    {
        var name = User.FindFirstValue("name")
            ?? User.FindFirstValue(ClaimTypes.Name)
            ?? User.FindFirstValue("email")
            ?? User.Identity?.Name
            ?? "HR Operator";
        var roles = User.Claims
            .Where(c => c.Type == "role" || c.Type == ClaimTypes.Role)
            .Select(c => c.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return (name.Trim(), roles.Count > 0 ? string.Join(", ", roles) : "HR");
    }

    private IActionResult? EnforcePrivilegedRole(params string[] allowedRoles)
    {
        if (User?.Identity?.IsAuthenticated != true) return null;
        if (string.Equals(User.Identity.AuthenticationType, "ApiKey", StringComparison.Ordinal)) return null;
        var roles = User.Claims
            .Where(c => c.Type == "role" || c.Type == ClaimTypes.Role)
            .Select(c => c.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (roles.Contains("Guest")) return Forbid();
        if (!allowedRoles.Any(r => roles.Contains(r)))
            return Forbid();
        return null;
    }

    // ── Multi-Step Leave Approval & Bulk Actions ──
    [HttpPost("hr/leave-requests/{id:int}/advance-approval")]
    public async Task<IActionResult> AdvanceLeaveApproval(int id, [FromBody] AdvanceApprovalReq req, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var (actor, role) = ResolveActorInfo();
        var (code, msg, data) = await ops.AdvanceLeaveApprovalAsync(id, req.Decision, req.Comment, actor, role, ct);
        if (code == 200) await cache.RemoveByPrefixAsync("hr:");
        return code switch
        {
            200 => Ok(data),
            404 => NotFound(new { error = msg }),
            409 => Conflict(new { error = msg }),
            _ => BadRequest(new { error = msg })
        };
    }

    [HttpGet("hr/leave-requests/{id:int}/approval-history")]
    public async Task<IActionResult> LeaveApprovalHistory(int id, CancellationToken ct)
    {
        var items = await db.ApprovalStepRecords.AsNoTracking()
            .Where(a => a.EntityType == "LeaveRequest" && a.EntityId == id)
            .OrderBy(a => a.StepOrder)
            .ThenBy(a => a.CreatedAt)
            .ToListAsync(ct);
        return Ok(new { items });
    }

    [HttpPost("hr/leave-requests/bulk-action")]
    [HttpPost("leaves/bulk-action")]
    public async Task<IActionResult> BulkLeaveAction([FromBody] BulkLeaveReq req, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B") is { } deny) return deny;
        if (req.Ids == null || req.Ids.Count == 0)
            return BadRequest(new { error = "Cần chọn ít nhất 1 đơn nghỉ phép." });
        var (actor, role) = ResolveActorInfo();
        var res = await ops.BulkLeaveActionAsync(req.Ids, req.Decision, req.Comment, actor, role, ct);
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(res);
    }

    [HttpPost("employees/bulk-action")]
    public async Task<IActionResult> BulkEmployeeAction([FromBody] BulkEmployeeReq req, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        var (actor, _) = ResolveActorInfo();
        var (code, body) = await ops.BulkEmployeeActionAsync(req.Ids, req.Action, req.DepartmentId, actor, ct);
        if (code == 200) await cache.RemoveByPrefixAsync("hr:");
        return StatusCode(code, body);
    }

    // ── Shift Conflict Guard ──
    [HttpPost("hr/shifts/validate-conflicts")]
    public async Task<IActionResult> ValidateShiftConflicts([FromBody] ShiftConflictCheckReq req, CancellationToken ct)
    {
        if (req.EmployeeId <= 0)
            return BadRequest(new { error = "Cần chọn nhân viên hợp lệ." });
        var result = await ShiftConflictValidator.ValidateConflictsAsync(db, req.EmployeeId, req.StartUtc, req.EndUtc, ct);
        return Ok(result);
    }

    // ── 3-Step Payroll Lock Approval Chain (submit-lock -> approve-hr -> approve-cfo) ──
    [HttpGet("hr/payroll-runs/{id:int}/lock-status")]
    public async Task<IActionResult> GetPayrollLockStatus(int id, CancellationToken ct)
        => Ok(await ops.GetPayrollLockStatusAsync(id, ct));

    [HttpPost("hr/payroll-runs/{id:int}/submit-lock")]
    public async Task<IActionResult> SubmitPayrollLock(int id, [FromBody] PayrollGateNoteReq? req, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "C&B", "Manager", "CFO") is { } deny) return deny;
        var (actor, role) = ResolveActorInfo();
        var (code, body) = await ops.TransitionPayrollLockAsync(id, "SubmitLock", actor, role, req?.Note, ct);
        if (code == 200) await cache.RemoveByPrefixAsync("hr:");
        return StatusCode(code, body);
    }

    [HttpPost("hr/payroll-runs/{id:int}/approve-hr")]
    public async Task<IActionResult> ApprovePayrollHr(int id, [FromBody] PayrollGateNoteReq? req, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "C&B") is { } deny) return deny;
        var (actor, role) = ResolveActorInfo();
        var (code, body) = await ops.TransitionPayrollLockAsync(id, "ApproveHr", actor, role, req?.Note, ct);
        if (code == 200) await cache.RemoveByPrefixAsync("hr:");
        return StatusCode(code, body);
    }

    [HttpPost("hr/payroll-runs/{id:int}/approve-cfo")]
    public async Task<IActionResult> ApprovePayrollCfo(int id, [FromBody] PayrollGateNoteReq? req, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "CFO", "Director", "Giám đốc", "C&B") is { } deny) return deny;
        var (actor, role) = ResolveActorInfo();
        var (code, body) = await ops.TransitionPayrollLockAsync(id, "ApproveCfo", actor, role, req?.Note, ct);
        if (code == 200) await cache.RemoveByPrefixAsync("hr:");
        return StatusCode(code, body);
    }

    // ── Employee Self-Service (ESS) ──
    [HttpGet("hr/ess/my-payslips")]
    public async Task<IActionResult> MyPayslips([FromQuery] int? employeeId, CancellationToken ct)
    {
        var data = await ess.GetMyPayslipsAsync(User, employeeId, ct);
        if (data == null) return NotFound(new { error = "Không tìm thấy hồ sơ nhân viên tương ứng." });
        return Ok(data);
    }

    [HttpGet("hr/ess/my-leave-balance")]
    public async Task<IActionResult> MyLeaveBalance([FromQuery] int? employeeId, CancellationToken ct)
    {
        var data = await ess.GetMyLeaveBalanceAsync(User, employeeId, ct);
        if (data == null) return NotFound(new { error = "Không tìm thấy hồ sơ nhân viên tương ứng." });
        return Ok(data);
    }

    [HttpPost("hr/ess/my-leave-requests")]
    public async Task<IActionResult> FileMyLeave([FromBody] EssLeaveReq req, CancellationToken ct)
    {
        var selfEmp = await ess.ResolveSelfEmployeeAsync(User, req.EmployeeId, ct);
        if (selfEmp == null) return NotFound(new { error = "Không tìm thấy hồ sơ nhân viên." });

        try
        {
            var id = await hrSvc.FileLeaveAsync(new LeaveRequest
            {
                EmployeeId = selfEmp.Id,
                Type = (LeaveType)req.Type,
                Session = (LeaveSession)req.Session,
                FromDate = req.FromDate is null || req.FromDate == default ? VnTime.Today : req.FromDate.Value.Date,
                ToDate = req.ToDate is null || req.ToDate == default ? VnTime.Today : req.ToDate.Value.Date,
                Reason = req.Reason
            });
            await cache.RemoveByPrefixAsync("hr:");
            return Ok(new { ok = true, id, employeeId = selfEmp.Id, msg = "Đã gửi đơn xin nghỉ phép thành công." });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    // ── BI Cross-Filter Drill-Down & Expiring Shared Snapshots ──
    [HttpGet("bi/drilldown")]
    public async Task<IActionResult> BiDrilldown(
        [FromQuery] string metric = "ctc",
        [FromQuery] string dimension = "department",
        [FromQuery] string value = "",
        [FromQuery] string? period = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny; // rows carry the salary of each person
        var res = await ops.GetBiDrilldownAsync(new DrilldownQuery(metric, dimension, value, period, page, pageSize), ct);
        return Ok(res);
    }

    [HttpPost("bi/snapshots")]
    public async Task<IActionResult> CreateBiSnapshot([FromBody] CreateSnapshotReq req, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny; // the link is readable by anyone who has it
        var (actor, _) = ResolveActorInfo();
        var created = await ops.CreateBiSnapshotAsync(req.ViewId, req.Title, req.FiltersJson, req.ExpiresInDays, actor, ct);
        return Ok(created);
    }

    [AllowAnonymous]
    [HttpGet("bi/snapshots/{token}")]
    public async Task<IActionResult> GetBiSnapshot(string token, CancellationToken ct)
    {
        var (code, body) = await ops.GetBiSnapshotByTokenAsync(token, ct);
        return StatusCode(code, body);
    }

    // ── Scheduled BI Report Pulses & Threshold Alert Rules ──
    [HttpGet("bi/pulses")]
    public async Task<IActionResult> ListBiPulses(CancellationToken ct)
        => Ok(await biPulse.ListPulsesAsync(ct));

    [HttpPost("bi/pulses")]
    public async Task<IActionResult> CreateBiPulse([FromBody] PulseUpsertReq req, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var (actor, _) = ResolveActorInfo();
        var (code, body) = await biPulse.CreatePulseAsync(req, actor, ct);
        return StatusCode(code, body);
    }

    [HttpPut("bi/pulses/{id:int}")]
    public async Task<IActionResult> UpdateBiPulse(int id, [FromBody] PulseUpsertReq req, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var (actor, _) = ResolveActorInfo();
        var (code, body) = await biPulse.UpdatePulseAsync(id, req, actor, ct);
        return StatusCode(code, body);
    }

    [HttpDelete("bi/pulses/{id:int}")]
    public async Task<IActionResult> DeleteBiPulse(int id, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var (actor, _) = ResolveActorInfo();
        var (code, body) = await biPulse.DeletePulseAsync(id, actor, ct);
        return StatusCode(code, body);
    }

    [HttpPost("bi/pulses/{id:int}/send-test")]
    public async Task<IActionResult> SendTestBiPulse(int id, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var (actor, _) = ResolveActorInfo();
        var (code, body) = await biPulse.SendTestPulseAsync(id, actor, ct);
        return StatusCode(code, body);
    }

    [HttpGet("bi/alert-rules")]
    public async Task<IActionResult> ListAlertRules(CancellationToken ct)
        => Ok(await biPulse.ListAlertRulesAsync(ct));

    [HttpPost("bi/alert-rules")]
    public async Task<IActionResult> CreateAlertRule([FromBody] AlertRuleUpsertReq req, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var (actor, _) = ResolveActorInfo();
        var (code, body) = await biPulse.CreateAlertRuleAsync(req, actor, ct);
        return StatusCode(code, body);
    }

    [HttpPut("bi/alert-rules/{id:int}")]
    public async Task<IActionResult> UpdateAlertRule(int id, [FromBody] AlertRuleUpsertReq req, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var (actor, _) = ResolveActorInfo();
        var (code, body) = await biPulse.UpdateAlertRuleAsync(id, req, actor, ct);
        return StatusCode(code, body);
    }

    [HttpDelete("bi/alert-rules/{id:int}")]
    public async Task<IActionResult> DeleteAlertRule(int id, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var (actor, _) = ResolveActorInfo();
        var (code, body) = await biPulse.DeleteAlertRuleAsync(id, actor, ct);
        return StatusCode(code, body);
    }

    [HttpGet("bi/alert-rules/events")]
    public async Task<IActionResult> ListAlertEvents(
        [FromQuery] int? ruleId = null,
        [FromQuery] string? severity = null,
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
        => Ok(await biPulse.ListAlertEventsAsync(ruleId, severity, status, page, pageSize, ct));

    [HttpPost("bi/alert-rules/events/{eventId:int}/acknowledge")]
    public async Task<IActionResult> AcknowledgeAlertEvent(int eventId, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var (actor, _) = ResolveActorInfo();
        var (code, body) = await biPulse.AcknowledgeAlertEventAsync(eventId, actor, ct);
        return StatusCode(code, body);
    }

    [HttpPost("bi/alert-rules/evaluate-now")]
    public async Task<IActionResult> EvaluateAlertRulesNow([FromBody] EvaluateNowReq? req, CancellationToken ct)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var (actor, _) = ResolveActorInfo();
        var res = await biPulse.EvaluateAlertRulesAsync(req?.Force ?? false, req?.RuleId, actor, ct);
        return Ok(res);
    }
}

public sealed record AdvanceApprovalReq(string Decision, string? Comment);
public sealed record BulkLeaveReq(List<int> Ids, string Decision = "Approve", string? Comment = null);
public sealed record BulkEmployeeReq(List<int> Ids, string Action, int? DepartmentId = null);
public sealed record ShiftConflictCheckReq(int EmployeeId, DateTimeOffset StartUtc, DateTimeOffset EndUtc);
public sealed record PayrollGateNoteReq(string? Note);
public sealed record EssLeaveReq(int? EmployeeId, int Type, int Session, DateTime? FromDate, DateTime? ToDate, string? Reason);
public sealed record CreateSnapshotReq(string? ViewId, string? Title, string? FiltersJson, int ExpiresInDays = 7);
