using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MiniHR.Data;
using MiniHR.Models;

namespace MiniHR.Services;

public static class ShiftConflictValidator
{
    private static readonly TimeZoneInfo VnTz = ResolveVnTz();

    private static TimeZoneInfo ResolveVnTz()
    {
        foreach (var id in new[] { "SE Asia Standard Time", "Asia/Ho_Chi_Minh" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch { /* fallback */ }
        }
        return TimeZoneInfo.CreateCustomTimeZone("VN", TimeSpan.FromHours(7), "Vietnam Standard Time", "Vietnam Standard Time");
    }

    public static DateTime ToVnLocal(DateTimeOffset utcOrOffset)
        => DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(utcOrOffset, VnTz).DateTime, DateTimeKind.Unspecified);

    public static async Task<ShiftConflictResult> ValidateConflictsAsync(
        AppDbContext db,
        int employeeId,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        CancellationToken ct = default)
    {
        var vnStart = ToVnLocal(startUtc);
        var vnEnd = ToVnLocal(endUtc);
        if (vnEnd <= vnStart)
        {
            return new ShiftConflictResult(false, [], 0m, "Khoảng thời gian kiểm tra không hợp lệ (thời điểm kết thúc phải sau thời điểm bắt đầu).", [], []);
        }

        var minDate = vnStart.Date.AddDays(-1);
        var maxDate = vnEnd.Date.AddDays(1);

        var schedules = await db.ShiftSchedules.AsNoTracking()
            .Include(s => s.Shift)
            .Where(s => s.EmployeeId == employeeId && !s.IsDayOff && s.WorkDate >= minDate && s.WorkDate <= maxDate)
            .ToListAsync(ct);

        var conflicts = new List<ShiftConflictDetail>();
        var conflictShiftIds = new List<int>();
        decimal totalOverlapHours = 0m;

        foreach (var s in schedules)
        {
            if (s.Shift == null) continue;
            if (!TimeSpan.TryParse(s.Shift.StartTime, out var stTs)) stTs = new TimeSpan(8, 0, 0);
            if (!TimeSpan.TryParse(s.Shift.EndTime, out var enTs)) enTs = new TimeSpan(17, 30, 0);

            var sStart = s.WorkDate.Date.Add(stTs);
            var sEnd = (s.Shift.IsOvernight || enTs <= stTs)
                ? s.WorkDate.Date.AddDays(1).Add(enTs)
                : s.WorkDate.Date.Add(enTs);

            var ovStart = vnStart > sStart ? vnStart : sStart;
            var ovEnd = vnEnd < sEnd ? vnEnd : sEnd;
            if (ovEnd > ovStart)
            {
                decimal hrs = Math.Round((decimal)(ovEnd - ovStart).TotalHours, 2);
                totalOverlapHours += hrs;
                conflictShiftIds.Add(s.Id);
                conflicts.Add(new ShiftConflictDetail(
                    s.Id,
                    s.ShiftId,
                    s.Shift.Code,
                    s.Shift.Name,
                    s.WorkDate.ToString("yyyy-MM-dd"),
                    s.Shift.StartTime,
                    s.Shift.EndTime,
                    hrs));
            }
        }

        var leaves = await db.Leaves.AsNoTracking()
            .Where(l => l.EmployeeId == employeeId
                && (l.Status == LeaveStatus.Approved || l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.PendingL2)
                && l.FromDate <= vnEnd.Date && l.ToDate >= vnStart.Date)
            .ToListAsync(ct);

        var conflictLeaveIds = new List<int>();
        foreach (var lv in leaves)
        {
            var lStart = lv.Session == LeaveSession.Afternoon
                ? lv.FromDate.Date.AddHours(13.5)
                : lv.FromDate.Date.AddHours(8);
            var lEnd = lv.Session == LeaveSession.Morning
                ? lv.ToDate.Date.AddHours(12)
                : lv.ToDate.Date.AddHours(17.5);
            var ovStart = vnStart > lStart ? vnStart : lStart;
            var ovEnd = vnEnd < lEnd ? vnEnd : lEnd;
            if (ovEnd > ovStart)
            {
                conflictLeaveIds.Add(lv.Id);
                if (conflictShiftIds.Count == 0)
                {
                    totalOverlapHours += Math.Round((decimal)(ovEnd - ovStart).TotalHours, 2);
                }
            }
        }

        bool hasConflict = conflictShiftIds.Count > 0 || conflictLeaveIds.Count > 0;
        var parts = new List<string>();
        if (conflicts.Count > 0)
        {
            var labels = string.Join(", ", conflicts.Select(c => $"{c.ShiftCode} ({c.WorkDate} {c.StartTime}–{c.EndTime})"));
            parts.Add($"Trùng {conflicts.Count} ca làm việc: {labels} ({totalOverlapHours:0.##}h chồng lấn)");
        }
        if (conflictLeaveIds.Count > 0)
        {
            parts.Add($"Trùng {conflictLeaveIds.Count} đơn nghỉ phép (#{string.Join(", #", conflictLeaveIds)})");
        }

        string msg = hasConflict
            ? string.Join(" · ", parts) + "."
            : "Không phát hiện xung đột ca làm việc hoặc đơn nghỉ phép.";

        return new ShiftConflictResult(
            hasConflict,
            conflictShiftIds,
            Math.Round(totalOverlapHours, 2),
            msg,
            conflicts,
            conflictLeaveIds);
    }
}

public static class PublicSnapshotToken
{
    private static byte[] ResolveKeyBytes()
    {
        var raw = Environment.GetEnvironmentVariable("SNAPSHOT_SIGNING_KEY")
            ?? Environment.GetEnvironmentVariable("SSO_CLIENT_SECRET");
        if (string.IsNullOrWhiteSpace(raw))
            raw = "MiniHR-VinaCore-BI-Snapshot-2026-Key";
        return SHA256.HashData(Encoding.UTF8.GetBytes(raw));
    }

    private static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Sign(Guid snapshotId, long expUnix)
    {
        var payload = $"{snapshotId:N}.{expUnix}";
        using var hmac = new HMACSHA256(ResolveKeyBytes());
        return Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));
    }

    public static string CreateToken(Guid snapshotId, DateTime expiresAtUtc)
    {
        var expUnix = new DateTimeOffset(DateTime.SpecifyKind(expiresAtUtc, DateTimeKind.Utc)).ToUnixTimeSeconds();
        var sig = Sign(snapshotId, expUnix);
        return $"{snapshotId:N}.{expUnix}.{sig}";
    }

    public static bool VerifyToken(string? token, out Guid snapshotId, out long expUnix)
    {
        snapshotId = Guid.Empty;
        expUnix = 0;
        if (string.IsNullOrWhiteSpace(token)) return false;
        var parts = token.Trim().Split('.');
        if (parts.Length != 3) return false;
        if (!Guid.TryParseExact(parts[0], "N", out snapshotId)) return false;
        if (!long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out expUnix)) return false;

        var expectedSig = Sign(snapshotId, expUnix);
        var actualBytes = Encoding.UTF8.GetBytes(parts[2]);
        var expectedBytes = Encoding.UTF8.GetBytes(expectedSig);
        return actualBytes.Length == expectedBytes.Length
            && CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }
}

public sealed class EmployeeSelfService(AppDbContext db, IHostEnvironment env)
{
    public async Task<Employee?> ResolveSelfEmployeeAsync(ClaimsPrincipal? user, int? requestedEmployeeId = null, CancellationToken ct = default)
    {
        var roles = user?.Claims
            .Where(c => c.Type == "role" || c.Type == ClaimTypes.Role)
            .Select(c => c.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool isPrivileged = roles.Any(r => r is "Admin" or "SuperAdmin" or "HR" or "C&B" or "Manager" or "CFO");

        if (requestedEmployeeId.HasValue && isPrivileged)
        {
            var specific = await db.Employees.AsNoTracking()
                .Include(e => e.Department)
                .FirstOrDefaultAsync(e => e.Id == requestedEmployeeId.Value && !e.IsDeleted, ct);
            if (specific != null) return specific;
        }

        var email = user?.FindFirstValue("email") ?? user?.FindFirstValue(ClaimTypes.Email);
        var name = user?.FindFirstValue("name") ?? user?.FindFirstValue(ClaimTypes.Name);
        var sub = user?.FindFirstValue("sub") ?? user?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!string.IsNullOrWhiteSpace(email))
        {
            var byEmail = await db.Employees.AsNoTracking()
                .Include(e => e.Department)
                .FirstOrDefaultAsync(e => !e.IsDeleted && e.Email != null && e.Email.ToLower() == email.Trim().ToLower(), ct);
            if (byEmail != null) return byEmail;
        }

        if (!string.IsNullOrWhiteSpace(sub))
        {
            var byCode = await db.Employees.AsNoTracking()
                .Include(e => e.Department)
                .FirstOrDefaultAsync(e => !e.IsDeleted && e.Code.ToLower() == sub.Trim().ToLower(), ct);
            if (byCode != null) return byCode;
        }

        if (!string.IsNullOrWhiteSpace(name))
        {
            var byName = await db.Employees.AsNoTracking()
                .Include(e => e.Department)
                .FirstOrDefaultAsync(e => !e.IsDeleted && e.FullName.ToLower() == name.Trim().ToLower(), ct);
            if (byName != null) return byName;
        }

        // Tài khoản không khớp hồ sơ nào: ở Production không được trả hồ sơ (và phiếu lương) của người khác.
        if (env.IsProduction()) return null;

        // Demo/test operator fallback strictly scoped to 1 single employee record in current tenant
        var withPayslip = await db.Employees.AsNoTracking()
            .Include(e => e.Department)
            .Where(e => !e.IsDeleted && e.Status != EmpStatus.Resigned && db.PayrollLines.Any(pl => pl.EmployeeId == e.Id))
            .OrderBy(e => e.Code)
            .FirstOrDefaultAsync(ct);
        if (withPayslip != null) return withPayslip;

        return await db.Employees.AsNoTracking()
            .Include(e => e.Department)
            .Where(e => !e.IsDeleted && e.Status != EmpStatus.Resigned)
            .OrderBy(e => e.Code)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<object?> GetMyPayslipsAsync(ClaimsPrincipal? user, int? requestedEmployeeId = null, CancellationToken ct = default)
    {
        var emp = await ResolveSelfEmployeeAsync(user, requestedEmployeeId, ct);
        if (emp == null) return null;

        var lines = await db.PayrollLines.AsNoTracking()
            .Include(l => l.Run)
            .Where(l => l.EmployeeId == emp.Id)
            .OrderByDescending(l => l.Run.Period)
            .Take(24)
            .ToListAsync(ct);

        var runIds = lines.Select(l => l.RunId).Distinct().ToList();
        var lockMap = await db.PayrollLockApprovals.AsNoTracking()
            .Where(p => runIds.Contains(p.PayrollRunId))
            .ToDictionaryAsync(p => p.PayrollRunId, ct);

        string maskedBank = string.IsNullOrWhiteSpace(emp.BankAccountNo)
            ? "Chưa cập nhật"
            : emp.BankAccountNo.Length > 4
                ? "****" + emp.BankAccountNo[^4..]
                : "****";

        return new
        {
            scope = "SELF_ONLY",
            employee = new
            {
                emp.Id,
                emp.Code,
                emp.FullName,
                emp.Position,
                deptName = emp.Department?.Name ?? "—",
                emp.Email,
                emp.TaxCode,
                emp.SocialInsNo,
                emp.BankName,
                maskedBankAccount = maskedBank,
                emp.WageRegion,
                emp.DependentsCount
            },
            payslips = lines.Select(l =>
            {
                lockMap.TryGetValue(l.RunId, out var lk);
                decimal empIns = l.BhxhEmp + l.BhytEmp + l.BhtnEmp;
                decimal gross = l.GrossPay > 0 ? l.GrossPay : l.BaseSalary + l.Allowance;
                return new
                {
                    l.Id,
                    l.RunId,
                    period = l.Run?.Period ?? "—",
                    closed = l.Run?.Closed ?? false,
                    lockStage = lk?.Stage ?? (l.Run?.Closed == true ? "CfoLocked" : "Draft"),
                    isImmutableLocked = lk?.IsImmutableLocked ?? false,
                    l.StandardDays,
                    l.PaidDays,
                    l.UnpaidDays,
                    contractBaseSalary = l.ContractBaseSalary > 0 ? l.ContractBaseSalary : l.BaseSalary,
                    l.BaseSalary,
                    l.OvertimeHours,
                    l.OvertimePay,
                    l.ExemptOtAmount,
                    l.CommissionAmount,
                    l.MealAllowance,
                    l.TaxableAllowances,
                    allowances = l.MealAllowance + l.TaxableAllowances,
                    grossPay = gross,
                    l.BhxhEmp,
                    l.BhytEmp,
                    l.BhtnEmp,
                    totalEmpIns = empIns,
                    l.PersonalDeduction,
                    l.DependentDeduction,
                    l.AssessableIncome,
                    l.PitTax,
                    l.Deduction,
                    net = l.Net,
                    createdAt = l.Run?.CreatedAt
                };
            }).ToList()
        };
    }

    public async Task<object?> GetMyLeaveBalanceAsync(ClaimsPrincipal? user, int? requestedEmployeeId = null, CancellationToken ct = default)
    {
        var emp = await ResolveSelfEmployeeAsync(user, requestedEmployeeId, ct);
        if (emp == null) return null;

        var leaves = await db.Leaves.AsNoTracking()
            .Where(l => l.EmployeeId == emp.Id)
            .OrderByDescending(l => l.FromDate)
            .Take(30)
            .ToListAsync(ct);

        decimal usedAnnual = leaves
            .Where(l => l.Type == LeaveType.Annual && l.Status == LeaveStatus.Approved)
            .Sum(l => l.EffectiveDays > 0 ? l.EffectiveDays : l.Days);

        decimal pendingAnnual = leaves
            .Where(l => l.Type == LeaveType.Annual && (l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.PendingL2))
            .Sum(l => l.EffectiveDays > 0 ? l.EffectiveDays : l.Days);

        decimal remaining = emp.LeaveBalanceDays > 0m || usedAnnual > 0m
            ? emp.LeaveBalanceDays
            : emp.AnnualLeaveDays;

        return new
        {
            scope = "SELF_ONLY",
            employeeId = emp.Id,
            employeeCode = emp.Code,
            fullName = emp.FullName,
            department = emp.Department?.Name ?? "—",
            position = emp.Position ?? "—",
            annualLeaveDays = emp.AnnualLeaveDays,
            usedDays = usedAnnual,
            pendingDays = pendingAnnual,
            leaveBalanceDays = remaining,
            remainingDays = remaining,
            leaves = leaves.Select(l => new
            {
                l.Id,
                type = Ui.Leave(l.Type),
                typeCode = (int)l.Type,
                session = (int)l.Session,
                sessionText = Ui.LeaveSessionName(l.Session),
                l.FromDate,
                l.ToDate,
                days = l.EffectiveDays > 0 ? l.EffectiveDays : l.Days,
                l.Reason,
                status = (int)l.Status,
                statusText = Ui.LeaveSt(l.Status).t,
                statusCss = Ui.LeaveSt(l.Status).css,
                l.ApproverL1,
                l.ApproverL2,
                l.RejectReason,
                l.CreatedAt
            }).ToList()
        };
    }
}

public sealed class HrOpsService(AppDbContext db, ITenantContext tenant, IHrService hrSvc)
{
    public async Task<(int statusCode, string message, object? data)> AdvanceLeaveApprovalAsync(
        int id,
        string decision,
        string? comment,
        string actor,
        string actorRole,
        CancellationToken ct = default)
    {
        var l = await db.Leaves.Include(x => x.Employee).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (l == null) return (404, "Không tìm thấy đơn nghỉ phép.", null);

        var normDecision = (decision ?? "").Trim();
        if (normDecision is not ("Approve" or "Reject" or "Return" or "Escalate"))
        {
            if (string.Equals(normDecision, "approve", StringComparison.OrdinalIgnoreCase)) normDecision = "Approve";
            else if (string.Equals(normDecision, "reject", StringComparison.OrdinalIgnoreCase)) normDecision = "Reject";
            else if (string.Equals(normDecision, "return", StringComparison.OrdinalIgnoreCase)) normDecision = "Return";
            else if (string.Equals(normDecision, "escalate", StringComparison.OrdinalIgnoreCase)) normDecision = "Escalate";
            else return (400, "Quyết định phải là Approve, Reject, Return hoặc Escalate.", null);
        }

        if (l.Status is LeaveStatus.Approved or LeaveStatus.Rejected or LeaveStatus.Cancelled)
            return (409, $"Đơn nghỉ phép #{id} đã ở trạng thái kết thúc ({Ui.LeaveSt(l.Status).t}).", null);

        if (l.EffectiveDays <= 0m)
            l.EffectiveDays = LeaveRequest.ComputeWorkingDays(l.FromDate, l.ToDate, l.Session);

        int existingSteps = await db.ApprovalStepRecords.CountAsync(
            a => a.EntityType == "LeaveRequest" && a.EntityId == id, ct);

        int stepOrder = existingSteps + 1;
        string stepName;
        string msg;

        switch (normDecision)
        {
            case "Approve":
            {
                bool needsL2 = l.EffectiveDays > 3m || l.Type is LeaveType.Unpaid or LeaveType.Maternity;
                if (l.Status == LeaveStatus.Pending && needsL2)
                {
                    l.Status = LeaveStatus.PendingL2;
                    l.ApproverL1 = actor;
                    l.ApprovedL1At = VnTime.Now;
                    stepName = "Quản lý C1 duyệt → Chuyển HR/GĐ C2";
                    msg = "Đã duyệt Cấp 1 — đơn chuyển lên HR/Giám đốc duyệt Cấp 2.";
                }
                else
                {
                    if (l.Status == LeaveStatus.Pending)
                    {
                        l.ApproverL1 = actor;
                        l.ApprovedL1At = VnTime.Now;
                    }
                    l.ApproverL2 = actor;
                    l.ApprovedL2At = VnTime.Now;
                    l.Status = LeaveStatus.Approved;
                    if (l.Type == LeaveType.Annual)
                    {
                        decimal deduct = l.EffectiveDays > 0m ? l.EffectiveDays : l.Days;
                        if (l.Employee.LeaveBalanceDays <= 0m && l.Employee.AnnualLeaveDays > 0)
                            l.Employee.LeaveBalanceDays = l.Employee.AnnualLeaveDays;
                        l.Employee.LeaveBalanceDays = Math.Max(0m, l.Employee.LeaveBalanceDays - deduct);
                        l.Employee.AnnualLeaveDays = Math.Max(0, (int)Math.Floor(l.Employee.LeaveBalanceDays));
                    }
                    stepName = "Phê duyệt hoàn tất & Trừ quỹ phép";
                    msg = "Đã phê duyệt đơn nghỉ phép hoàn tất.";
                }
                break;
            }
            case "Escalate":
            {
                stepName = l.Status == LeaveStatus.Pending
                    ? "Chuyển cấp vượt (Escalate C1 → C2 HR/GĐ)"
                    : "Chuyển cấp cao hơn (Escalate C2 → Ban Giám đốc)";
                if (l.Status == LeaveStatus.Pending)
                {
                    l.ApproverL1 = $"{actor} (Chuyển cấp)";
                    l.ApprovedL1At = VnTime.Now;
                    l.Status = LeaveStatus.PendingL2;
                }
                msg = "Đã chuyển cấp (Escalate) đơn nghỉ phép lên cấp phê duyệt cao hơn.";
                break;
            }
            case "Return":
            {
                stepName = "Trả lại bổ sung thông tin (Return)";
                if (l.Status == LeaveStatus.PendingL2)
                {
                    l.Status = LeaveStatus.Pending;
                    l.ApproverL2 = null;
                    l.ApprovedL2At = null;
                }
                l.RejectReason = string.IsNullOrWhiteSpace(comment) ? "Trả lại yêu cầu bổ sung thông tin" : comment.Trim();
                msg = "Đã trả lại đơn nghỉ phép để bổ sung/điều chỉnh thông tin.";
                break;
            }
            default: // Reject
            {
                stepName = "Từ chối đơn nghỉ phép (Reject)";
                if (l.Status == LeaveStatus.Pending)
                {
                    l.ApproverL1 = actor;
                    l.ApprovedL1At = VnTime.Now;
                }
                else
                {
                    l.ApproverL2 = actor;
                    l.ApprovedL2At = VnTime.Now;
                }
                l.Status = LeaveStatus.Rejected;
                l.RejectReason = string.IsNullOrWhiteSpace(comment) ? "Từ chối đơn nghỉ phép" : comment.Trim();
                msg = "Đã từ chối đơn nghỉ phép.";
                break;
            }
        }

        db.ApprovalStepRecords.Add(new ApprovalStepRecord
        {
            OrgId = tenant.OrgId,
            EntityType = "LeaveRequest",
            EntityId = id,
            StepOrder = stepOrder,
            StepName = stepName,
            Decision = normDecision,
            Actor = actor,
            ActorRole = actorRole,
            Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(),
            CreatedAt = VnTime.Now
        });

        db.AuditLogs.Add(new AuditLog
        {
            OrgId = tenant.OrgId,
            Actor = actor,
            Action = $"Leave{normDecision}",
            EntityName = "LeaveRequest",
            EntityId = id.ToString(),
            Summary = $"{l.Employee?.Code} {l.Employee?.FullName}: {stepName}" + (string.IsNullOrWhiteSpace(comment) ? "" : $" ({comment.Trim()})"),
            CreatedAt = VnTime.Now
        });

        await db.SaveChangesAsync(ct);

        var history = await db.ApprovalStepRecords.AsNoTracking()
            .Where(a => a.EntityType == "LeaveRequest" && a.EntityId == id)
            .OrderBy(a => a.StepOrder)
            .ThenBy(a => a.CreatedAt)
            .ToListAsync(ct);

        return (200, msg, new
        {
            ok = true,
            msg,
            id = l.Id,
            decision = normDecision,
            status = (int)l.Status,
            statusText = Ui.LeaveSt(l.Status).t,
            statusCss = Ui.LeaveSt(l.Status).css,
            l.ApproverL1,
            l.ApprovedL1At,
            l.ApproverL2,
            l.ApprovedL2At,
            l.RejectReason,
            remainingLeaveDays = l.Employee?.LeaveBalanceDays,
            approvalHistory = history
        });
    }

    public async Task<object> BulkLeaveActionAsync(
        List<int> ids,
        string decision,
        string? comment,
        string actor,
        string actorRole,
        CancellationToken ct = default)
    {
        int processed = 0, skipped = 0;
        var errors = new List<string>();
        foreach (var id in ids.Distinct())
        {
            if (string.Equals(decision, "Cancel", StringComparison.OrdinalIgnoreCase))
            {
                var (ok, m) = await hrSvc.CancelLeaveAsync(id, comment);
                if (ok) processed++; else { skipped++; errors.Add($"#{id}: {m}"); }
            }
            else
            {
                var (code, m, _) = await AdvanceLeaveApprovalAsync(id, decision, comment, actor, actorRole, ct);
                if (code == 200) processed++; else { skipped++; errors.Add($"#{id}: {m}"); }
            }
        }
        return new
        {
            ok = true,
            processedCount = processed,
            skippedCount = skipped,
            message = $"Đã xử lý hàng loạt {processed}/{ids.Distinct().Count()} đơn nghỉ phép" + (skipped > 0 ? $" (bỏ qua {skipped})." : "."),
            errors
        };
    }

    public async Task<(int statusCode, object body)> BulkEmployeeActionAsync(
        List<int> ids,
        string action,
        int? departmentId,
        string actor,
        CancellationToken ct = default)
    {
        if (ids == null || ids.Count == 0)
            return (400, new { error = "Cần chọn ít nhất 1 nhân viên." });

        var norm = (action ?? "").Trim();
        var emps = await db.Employees.Where(e => ids.Contains(e.Id) && !e.IsDeleted).ToListAsync(ct);
        if (emps.Count == 0)
            return (404, new { error = "Không tìm thấy nhân viên phù hợp." });

        int processed = 0, skipped = 0;
        switch (norm)
        {
            case "Activate":
                foreach (var e in emps) { e.Status = EmpStatus.Active; processed++; }
                break;
            case "SetOnLeave":
                foreach (var e in emps) { e.Status = EmpStatus.OnLeave; processed++; }
                break;
            case "UpdateDepartment":
                if (!departmentId.HasValue || !await db.Departments.AnyAsync(d => d.Id == departmentId.Value, ct))
                    return (400, new { error = "Phòng ban đích không hợp lệ." });
                foreach (var e in emps) { e.DepartmentId = departmentId.Value; processed++; }
                break;
            case "Archive":
                foreach (var e in emps)
                {
                    e.IsDeleted = true;
                    e.Status = EmpStatus.Resigned;
                    processed++;
                }
                break;
            default:
                return (400, new { error = "Hành động không hợp lệ (Activate | SetOnLeave | UpdateDepartment | Archive)." });
        }

        db.AuditLogs.Add(new AuditLog
        {
            OrgId = tenant.OrgId,
            Actor = actor,
            Action = $"BulkEmployee_{norm}",
            EntityName = "Employee",
            EntityId = string.Join(",", emps.Select(x => x.Id)),
            Summary = $"Thao tác hàng loạt ({norm}) trên {processed} nhân viên.",
            CreatedAt = VnTime.Now
        });
        await db.SaveChangesAsync(ct);
        return (200, new
        {
            ok = true,
            processedCount = processed,
            skippedCount = skipped,
            message = $"Đã cập nhật hàng loạt {processed} nhân viên ({norm})."
        });
    }

    public async Task<PayrollLockApproval> GetOrCreatePayrollLockAsync(PayrollRun run, CancellationToken ct = default)
    {
        var lockRow = await db.PayrollLockApprovals
            .FirstOrDefaultAsync(x => x.PayrollRunId == run.Id, ct);
        if (lockRow != null) return lockRow;

        lockRow = new PayrollLockApproval
        {
            OrgId = run.OrgId != Guid.Empty ? run.OrgId : tenant.OrgId,
            PayrollRunId = run.Id,
            Period = run.Period,
            Stage = run.Closed ? "CfoLocked" : "Draft",
            IsImmutableLocked = false,
            UpdatedAt = VnTime.Now
        };
        db.PayrollLockApprovals.Add(lockRow);
        await db.SaveChangesAsync(ct);
        return lockRow;
    }

    public async Task<(int statusCode, object body)> TransitionPayrollLockAsync(
        int runId,
        string targetStep, // SubmitLock | ApproveHr | ApproveCfo
        string actor,
        string actorRole,
        string? note,
        CancellationToken ct = default)
    {
        var run = await db.PayrollRuns.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == runId, ct);
        if (run == null) return (404, new { error = "NOT_FOUND", message = "Không tìm thấy kỳ bảng lương." });

        var lockRow = await GetOrCreatePayrollLockAsync(run, ct);
        if (lockRow.IsImmutableLocked || lockRow.Stage is "CfoLocked" or "Disbursed")
        {
            return (409, new
            {
                error = "PAYROLL_IMMUTABLE_LOCKED",
                message = $"Bảng lương kỳ {run.Period} đã khóa cứng CFO (SHA-256) và bất biến, không thể thay đổi."
            });
        }

        int stepOrder;
        string stepName;
        string msg;

        switch (targetStep)
        {
            case "SubmitLock":
                if (run.Lines.Count == 0)
                    return (400, new { error = "EMPTY_PAYROLL", message = "Bảng lương chưa có dòng nhân viên để gửi khóa." });
                if (lockRow.Stage != "Draft")
                    return (409, new { error = "INVALID_STAGE", message = $"Kỳ lương đang ở trạng thái '{lockRow.Stage}', không thể gửi khóa lại." });
                lockRow.Stage = "SubmittedLock";
                lockRow.SubmittedBy = actor;
                lockRow.SubmittedAt = VnTime.Now;
                stepOrder = 1;
                stepName = "Bước 1: Gửi khóa bảng lương (Submit Lock)";
                msg = $"Đã gửi khóa kỳ bảng lương {run.Period} — chờ HR / C&B kiểm tra.";
                break;

            case "ApproveHr":
                if (lockRow.Stage != "SubmittedLock")
                    return (400, new { error = "PRECONDITION_FAILED", message = "Kỳ lương phải ở trạng thái SubmittedLock trước khi HR phê duyệt." });
                lockRow.Stage = "HrApproved";
                lockRow.HrApprovedBy = actor;
                lockRow.HrApprovedAt = VnTime.Now;
                stepOrder = 2;
                stepName = "Bước 2: HR / C&B kiểm tra & xác nhận (Approve HR)";
                msg = $"HR đã kiểm tra kỳ bảng lương {run.Period} — chờ CFO khóa cứng.";
                break;

            case "ApproveCfo":
                if (lockRow.Stage != "HrApproved")
                    return (400, new { error = "PRECONDITION_FAILED", message = "Kỳ lương phải được HR phê duyệt (HrApproved) trước khi CFO khóa cứng." });
                lockRow.LockHash = ComputePayrollSha256(run);
                lockRow.Stage = "CfoLocked";
                lockRow.IsImmutableLocked = true;
                lockRow.CfoApprovedBy = actor;
                lockRow.CfoApprovedAt = VnTime.Now;
                run.Closed = true;
                run.ClosedAt = VnTime.Now;
                stepOrder = 3;
                stepName = "Bước 3: CFO khóa cứng bất biến SHA-256 (Approve CFO)";
                msg = $"CFO đã khóa cứng bất biến kỳ bảng lương {run.Period} (SHA-256: {lockRow.LockHash[..16]}…).";
                break;

            default:
                return (400, new { error = "INVALID_STEP", message = "Bước chuyển khóa không hợp lệ." });
        }

        if (!string.IsNullOrWhiteSpace(note)) lockRow.Notes = note.Trim();
        lockRow.UpdatedAt = VnTime.Now;

        db.ApprovalStepRecords.Add(new ApprovalStepRecord
        {
            OrgId = tenant.OrgId,
            EntityType = "PayrollRun",
            EntityId = run.Id,
            StepOrder = stepOrder,
            StepName = stepName,
            Decision = targetStep,
            Actor = actor,
            ActorRole = actorRole,
            Comment = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            CreatedAt = VnTime.Now
        });

        db.AuditLogs.Add(new AuditLog
        {
            OrgId = tenant.OrgId,
            Actor = actor,
            Action = $"Payroll_{targetStep}",
            EntityName = "PayrollRun",
            EntityId = run.Id.ToString(),
            Summary = $"{stepName} · Kỳ {run.Period}" + (lockRow.LockHash != null ? $" · SHA256={lockRow.LockHash[..16]}" : ""),
            CreatedAt = VnTime.Now
        });

        await db.SaveChangesAsync(ct);

        var steps = await db.ApprovalStepRecords.AsNoTracking()
            .Where(a => a.EntityType == "PayrollRun" && a.EntityId == run.Id)
            .OrderBy(a => a.StepOrder)
            .ThenBy(a => a.CreatedAt)
            .ToListAsync(ct);

        return (200, new
        {
            ok = true,
            msg,
            payrollRunId = run.Id,
            period = run.Period,
            closed = run.Closed,
            lockApproval = new
            {
                lockRow.Id,
                lockRow.Stage,
                lockRow.IsImmutableLocked,
                lockRow.LockHash,
                lockRow.SubmittedBy,
                lockRow.SubmittedAt,
                lockRow.HrApprovedBy,
                lockRow.HrApprovedAt,
                lockRow.CfoApprovedBy,
                lockRow.CfoApprovedAt,
                lockRow.DisbursedAt,
                lockRow.Notes,
                approvalSteps = steps
            }
        });
    }

    public static string ComputePayrollSha256(PayrollRun run)
    {
        var sb = new StringBuilder();
        sb.Append(run.OrgId).Append('|').Append(run.Period).Append('|')
          .Append(run.TotalGross.ToString("0.00", CultureInfo.InvariantCulture)).Append('|')
          .Append(run.TotalEmployerCost.ToString("0.00", CultureInfo.InvariantCulture)).Append(';');
        foreach (var l in run.Lines.OrderBy(x => x.EmployeeId))
        {
            sb.Append(l.EmployeeId).Append(':')
              .Append(l.BaseSalary.ToString("0.00", CultureInfo.InvariantCulture)).Append(':')
              .Append(l.OvertimePay.ToString("0.00", CultureInfo.InvariantCulture)).Append(':')
              .Append(l.CommissionAmount.ToString("0.00", CultureInfo.InvariantCulture)).Append(':')
              .Append(l.PitTax.ToString("0.00", CultureInfo.InvariantCulture)).Append(':')
              .Append(l.Net.ToString("0.00", CultureInfo.InvariantCulture)).Append(';');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }

    public async Task<object> GetPayrollLockStatusAsync(int runId, CancellationToken ct = default)
    {
        var lockRow = await db.PayrollLockApprovals.AsNoTracking()
            .FirstOrDefaultAsync(x => x.PayrollRunId == runId, ct);
        var steps = await db.ApprovalStepRecords.AsNoTracking()
            .Where(a => a.EntityType == "PayrollRun" && a.EntityId == runId)
            .OrderBy(a => a.StepOrder)
            .ThenBy(a => a.CreatedAt)
            .ToListAsync(ct);

        return new
        {
            payrollRunId = runId,
            stage = lockRow?.Stage ?? "Draft",
            isImmutableLocked = lockRow?.IsImmutableLocked ?? false,
            lockHash = lockRow?.LockHash,
            submittedBy = lockRow?.SubmittedBy,
            submittedAt = lockRow?.SubmittedAt,
            hrApprovedBy = lockRow?.HrApprovedBy,
            hrApprovedAt = lockRow?.HrApprovedAt,
            cfoApprovedBy = lockRow?.CfoApprovedBy,
            cfoApprovedAt = lockRow?.CfoApprovedAt,
            disbursedAt = lockRow?.DisbursedAt,
            approvalSteps = steps
        };
    }

    public async Task<object> GetBiDrilldownAsync(DrilldownQuery query, CancellationToken ct = default)
    {
        var metric = (query.Metric ?? "ctc").Trim().ToLowerInvariant();
        var dim = (query.Dimension ?? "department").Trim().ToLowerInvariant();
        var val = (query.Value ?? "").Trim();
        int pageSize = query.PageSize is 15 or 25 or 50 ? query.PageSize : 15;
        int page = Math.Max(1, query.Page);

        var costReport = await hrSvc.GetPayrollCostReportAsync(query.Period);
        var bhxhReport = await hrSvc.GetBhxhPitSummaryAsync(query.Period);
        string period = costReport.Period;

        List<Dictionary<string, object?>> rows = [];
        string title;
        decimal totalAmount = 0m;

        if (metric is "headcount" or "employees")
        {
            var emps = await db.Employees.AsNoTracking()
                .Include(e => e.Department)
                .Where(e => !e.IsDeleted)
                .OrderBy(e => e.Code)
                .ToListAsync(ct);

            if (!string.IsNullOrEmpty(val) && dim == "department")
            {
                emps = emps.Where(e =>
                    string.Equals(e.Department?.Code, val, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(e.Department?.Name, val, StringComparison.OrdinalIgnoreCase)).ToList();
            }
            else if (!string.IsNullOrEmpty(val) && dim == "status")
            {
                emps = emps.Where(e => string.Equals(Ui.Emp(e.Status).t, val, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            title = $"Chi tiết Nhân sự ({dim}: {val})";
            totalAmount = emps.Sum(e => e.BaseSalary);
            rows = emps.Select(e => new Dictionary<string, object?>
            {
                ["employeeId"] = e.Id,
                ["code"] = e.Code,
                ["fullName"] = e.FullName,
                ["department"] = e.Department?.Name ?? "—",
                ["position"] = e.Position ?? "—",
                ["baseSalary"] = e.BaseSalary,
                ["status"] = Ui.Emp(e.Status).t
            }).ToList();
        }
        else if (metric is "pit_bracket" || dim == "bracket")
        {
            var matched = bhxhReport.Lines.AsEnumerable();
            if (!string.IsNullOrEmpty(val))
            {
                var normVal = val.Replace("B", "", StringComparison.OrdinalIgnoreCase).Trim();
                matched = matched.Where(l =>
                    l.PitBracketLabel.Contains(val, StringComparison.OrdinalIgnoreCase) ||
                    (int.TryParse(normVal, out var bNum) && ((bNum == 0 && l.AssessableIncome <= 0) || l.PitBracketLabel.StartsWith($"Bậc {bNum}", StringComparison.OrdinalIgnoreCase))));
            }
            var list = matched.OrderByDescending(l => l.PitTax).ToList();
            title = $"Chi tiết Bậc Thuế TNCN ({val}) — Kỳ {period}";
            totalAmount = list.Sum(l => l.PitTax);
            rows = list.Select(l => new Dictionary<string, object?>
            {
                ["employeeId"] = l.EmployeeId,
                ["code"] = l.EmployeeCode,
                ["fullName"] = l.FullName,
                ["department"] = l.DeptName,
                ["bracket"] = l.PitBracketLabel,
                ["assessableIncome"] = l.AssessableIncome,
                ["amount"] = l.PitTax
            }).ToList();
        }
        else if (metric is "statutory" or "bhxh" or "bhyt" or "bhtn" or "pit" || dim == "obligation")
        {
            var list = bhxhReport.Lines.ToList();
            string vLower = val.ToLowerInvariant();
            bool isBhxh = metric == "bhxh" || vLower.Contains("bhxh");
            bool isBhyt = metric == "bhyt" || vLower.Contains("bhyt");
            bool isBhtn = metric == "bhtn" || vLower.Contains("bhtn") || vLower.Contains("kpcđ");
            bool isPit = metric == "pit" || vLower.Contains("tncn") || vLower.Contains("thuế");

            decimal PickVal(BhxhPitLineDto l) =>
                isBhxh ? l.BhxhEmp + l.BhxhEr :
                isBhyt ? l.BhytEmp + l.BhytEr :
                isBhtn ? l.BhtnEmp + l.BhtnEr + l.TradeUnionEr :
                isPit ? l.PitTax :
                l.BhxhEmp + l.BhytEmp + l.BhtnEmp + l.BhxhEr + l.BhytEr + l.BhtnEr + l.TradeUnionEr + l.PitTax;

            var ordered = list.Select(l => (Line: l, Amt: PickVal(l)))
                .Where(x => x.Amt > 0 || (!isPit && x.Line.InsEligible))
                .OrderByDescending(x => x.Amt)
                .ToList();

            title = $"Chi tiết Nghĩa vụ {(string.IsNullOrEmpty(val) ? metric.ToUpperInvariant() : val)} — Kỳ {period}";
            totalAmount = ordered.Sum(x => x.Amt);
            rows = ordered.Select(x => new Dictionary<string, object?>
            {
                ["employeeId"] = x.Line.EmployeeId,
                ["code"] = x.Line.EmployeeCode,
                ["fullName"] = x.Line.FullName,
                ["department"] = x.Line.DeptName,
                ["changeType"] = x.Line.ChangeType,
                ["baseSalary"] = x.Line.BhxhBhytBase,
                ["amount"] = x.Amt
            }).ToList();
        }
        else // default: ctc / payroll by department
        {
            var deptCodesByName = await db.Departments.AsNoTracking()
                .ToDictionaryAsync(d => d.Name, d => d.Code, StringComparer.OrdinalIgnoreCase, ct);

            var list = costReport.Lines.AsEnumerable();
            if (!string.IsNullOrEmpty(val) && dim == "department")
            {
                list = list.Where(l =>
                    string.Equals(l.DeptName, val, StringComparison.OrdinalIgnoreCase) ||
                    (deptCodesByName.TryGetValue(l.DeptName, out var dc) && string.Equals(dc, val, StringComparison.OrdinalIgnoreCase)));
            }
            var mat = list.OrderByDescending(l => l.TotalEmployerCost).ToList();
            title = $"Phân rã Chi phí Nhân sự CTC ({(string.IsNullOrEmpty(val) ? "Toàn công ty" : val)}) — Kỳ {period}";
            totalAmount = mat.Sum(l => l.TotalEmployerCost);
            rows = mat.Select(l => new Dictionary<string, object?>
            {
                ["employeeId"] = l.EmployeeId,
                ["code"] = l.EmployeeCode,
                ["fullName"] = l.EmployeeName,
                ["department"] = l.DeptName,
                ["grossPay"] = l.GrossPay,
                ["net"] = l.Net,
                ["amount"] = l.TotalEmployerCost
            }).ToList();
        }

        int totalCount = rows.Count;
        int totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
        int curPage = Math.Clamp(page, 1, totalPages);
        var paged = rows.Skip((curPage - 1) * pageSize).Take(pageSize).ToList();

        return new
        {
            metric,
            dimension = dim,
            value = val,
            period,
            title,
            summary = new
            {
                count = totalCount,
                totalAmount,
                avgAmount = totalCount > 0 ? Math.Round(totalAmount / totalCount, 0) : 0m
            },
            page = curPage,
            pageSize,
            totalCount,
            totalPages,
            items = paged
        };
    }

    public async Task<object> CreateBiSnapshotAsync(
        string? viewId,
        string? title,
        string? filtersJson,
        int expiresInDays,
        string actor,
        CancellationToken ct = default)
    {
        int validDays = Math.Clamp(expiresInDays <= 0 ? 7 : expiresInDays, 1, 365);
        string? period = null;
        if (!string.IsNullOrWhiteSpace(filtersJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(filtersJson);
                if (doc.RootElement.TryGetProperty("period", out var pEl) && pEl.ValueKind == JsonValueKind.String)
                    period = pEl.GetString();
            }
            catch { /* keep null period */ }
        }

        var cost = await hrSvc.GetPayrollCostReportAsync(period);
        var bhxh = await hrSvc.GetBhxhPitSummaryAsync(cost.Period);

        var id = Guid.NewGuid();
        var nowUtc = DateTime.UtcNow;
        var expUtc = nowUtc.AddDays(validDays);
        var token = PublicSnapshotToken.CreateToken(id, expUtc);

        var payloadObj = new
        {
            capturedAtUtc = nowUtc,
            period = cost.Period,
            payrollCost = cost,
            bhxhPit = new
            {
                bhxh.Period,
                bhxh.EligibleCount,
                bhxh.ExemptCount,
                bhxh.TotalEmpIns,
                bhxh.TotalErIns,
                bhxh.TotalTradeUnion,
                bhxh.TotalPitTax,
                bhxh.BracketDistribution
            }
        };

        var snap = new SharedSnapshot
        {
            Id = id,
            OrgId = tenant.OrgId,
            ViewId = viewId,
            Title = string.IsNullOrWhiteSpace(title) ? $"Báo cáo BI Chi phí Nhân sự Kỳ {cost.Period}" : title.Trim(),
            FiltersJson = string.IsNullOrWhiteSpace(filtersJson) ? "{}" : filtersJson.Trim(),
            PayloadJson = JsonSerializer.Serialize(payloadObj, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            Token = token,
            CreatedBy = actor,
            CreatedAtUtc = nowUtc,
            ExpiresAtUtc = expUtc,
            ViewCount = 0,
            IsRevoked = false
        };

        db.SharedSnapshots.Add(snap);
        db.AuditLogs.Add(new AuditLog
        {
            OrgId = tenant.OrgId,
            Actor = actor,
            Action = "CreateBiSnapshot",
            EntityName = "SharedSnapshot",
            EntityId = id.ToString("N")[..12],
            Summary = $"Chia sẻ Snapshot BI '{snap.Title}' (hiệu lực {validDays} ngày)",
            CreatedAt = VnTime.Now
        });
        await db.SaveChangesAsync(ct);

        return new
        {
            id = snap.Id,
            token = snap.Token,
            shareUrl = $"/reports?snapshot={Uri.EscapeDataString(snap.Token)}",
            apiUrl = $"/api/v1/bi/snapshots/{Uri.EscapeDataString(snap.Token)}",
            title = snap.Title,
            viewId = snap.ViewId,
            filtersJson = snap.FiltersJson,
            expiresInDays = validDays,
            createdAtUtc = snap.CreatedAtUtc,
            expiresAtUtc = snap.ExpiresAtUtc
        };
    }

    public async Task<(int statusCode, object body)> GetBiSnapshotByTokenAsync(string token, CancellationToken ct = default)
    {
        if (!PublicSnapshotToken.VerifyToken(token, out var snapshotId, out var expUnix))
        {
            return (401, new { error = "INVALID_SNAPSHOT_TOKEN", message = "Token chia sẻ báo cáo không hợp lệ hoặc đã bị chỉnh sửa." });
        }

        var snap = await db.SharedSnapshots.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.Id == snapshotId && s.Token == token, ct);
        if (snap == null)
        {
            return (404, new { error = "SNAPSHOT_NOT_FOUND", message = "Không tìm thấy bản chụp báo cáo chia sẻ." });
        }

        var nowUtc = DateTime.UtcNow;
        var tokenExpUtc = DateTimeOffset.FromUnixTimeSeconds(expUnix).UtcDateTime;
        if (snap.IsRevoked || nowUtc > snap.ExpiresAtUtc || nowUtc > tokenExpUtc)
        {
            return (410, new { error = "SNAPSHOT_EXPIRED", message = "Liên kết báo cáo chia sẻ đã hết hạn hoặc bị thu hồi." });
        }

        snap.ViewCount += 1;
        await db.SaveChangesAsync(ct);

        using var payloadDoc = JsonDocument.Parse(snap.PayloadJson);
        return (200, new
        {
            id = snap.Id,
            title = snap.Title,
            viewId = snap.ViewId,
            filtersJson = snap.FiltersJson,
            createdBy = snap.CreatedBy,
            createdAtUtc = snap.CreatedAtUtc,
            expiresAtUtc = snap.ExpiresAtUtc,
            viewCount = snap.ViewCount,
            readOnly = true,
            data = payloadDoc.RootElement.Clone()
        });
    }
}
