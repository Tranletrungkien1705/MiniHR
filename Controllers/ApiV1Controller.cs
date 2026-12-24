using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniHR.Data;
using MiniHR.Models;
using MiniHR.Services;

namespace MiniHR.Controllers;

/// <summary>
/// API JSON cho SPA React. DTO phẳng. Dashboard cache Redis 30s theo tenant (X-Cache).
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Controller(IHrService svc, ICache cache, ITenantContext tenant, AppDbContext db) : ControllerBase
{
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
    private static string SafeCsvCell(string? value)
    {
        var s = value ?? "";
        if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@' || s[0] == '\t' || s[0] == '\r'))
            s = "'" + s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }

    private static object PaginateOrAll<T>(IReadOnlyList<T> all, int? page, int? pageSize)
    {
        if (!page.HasValue || page.Value <= 0) return all;
        int ps = pageSize is 15 or 25 or 50 ? pageSize.Value : 15;
        int totalCount = all.Count;
        int totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)ps));
        int curPage = Math.Clamp(page.Value, 1, totalPages);
        var items = all.Skip((curPage - 1) * ps).Take(ps).ToList();
        return new { items, page = curPage, pageSize = ps, totalCount, totalPages };
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard()
    {
        var key = $"hr:dash:{tenant.OrgId}";
        var hit = await cache.GetAsync<DashDto>(key);
        if (hit != null) { Response.Headers["X-Cache"] = "HIT"; return Ok(hit); }
        var d = await svc.DashboardAsync();
        var dto = new DashDto(d.Headcount, d.OnLeave, d.PendingLeaves, d.PayrollMonth,
            d.ByDept.Select(x => new ByDeptDto(x.Dept, x.Count, x.Code)).ToList(),
            d.PendingOvertimes, d.CurrentMonthCommission);
        await cache.SetAsync(key, dto, TimeSpan.FromSeconds(30));
        Response.Headers["X-Cache"] = "MISS";
        return Ok(dto);
    }

    // ── Orgs & Tenant Switcher ──
    [HttpGet("orgs")]
    public async Task<IActionResult> Orgs()
    {
        // Khóa API chỉ trả cho quản trị viên và chỉ của đơn vị đang chọn.
        var showKey = EnforcePrivilegedRole("Admin") is null;
        var orgs = await db.Orgs.AsNoTracking().IgnoreQueryFilters().OrderBy(o => o.CreatedAt)
            .Select(o => new { o.Id, o.Name, ApiKey = showKey && o.Id == tenant.OrgId ? o.ApiKey : null, o.CreatedAt, current = o.Id == tenant.OrgId,
                o.TaxCode, o.BusinessRegNo, o.Address, o.LegalRepresentative, o.EntityType, o.LogoUrl, o.ParentOrgId }).ToListAsync();
        return Ok(new { currentOrgId = tenant.OrgId, items = orgs });
    }

    [HttpPost("orgs")]
    public async Task<IActionResult> CreateOrg([FromBody] OrgReq r)
    {
        if (EnforcePrivilegedRole("Admin") is { } deny) return deny;
        if (string.IsNullOrWhiteSpace(r.Name)) return BadRequest(new { error = "Cần tên đơn vị." });
        var org = new Org { Name = r.Name.Trim(), ApiKey = "hr_" + Guid.NewGuid().ToString("N")[..16], CreatedAt = VnTime.Now };
        var perr = await ApplyOrgProfileAsync(org, r);
        if (perr != null) return BadRequest(new { error = perr });
        db.Orgs.Add(org);
        await db.SaveChangesAsync();
        if (r.SwitchTo) SetOrgCookie(org.ApiKey);
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { org.Id, org.Name, org.ApiKey, org.CreatedAt, switched = r.SwitchTo });
    }

    [HttpPut("orgs/{id:guid}")]
    public async Task<IActionResult> UpdateOrg(Guid id, [FromBody] OrgReq r)
    {
        if (EnforcePrivilegedRole("Admin") is { } deny) return deny;
        if (string.IsNullOrWhiteSpace(r.Name)) return BadRequest(new { error = "Cần tên đơn vị." });
        var org = await db.Orgs.IgnoreQueryFilters().FirstOrDefaultAsync(o => o.Id == id);
        if (org == null) return NotFound(new { error = "Không tìm thấy đơn vị." });
        org.Name = r.Name.Trim();
        var perr = await ApplyOrgProfileAsync(org, r);
        if (perr != null) return BadRequest(new { error = perr });
        await db.SaveChangesAsync();
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { org.Id, org.Name, org.ApiKey, org.TaxCode, org.BusinessRegNo, org.Address, org.LegalRepresentative, org.EntityType, org.LogoUrl, org.ParentOrgId });
    }

    // Validates & copies legal-entity profile fields. Returns an error message or null.
    private async Task<string?> ApplyOrgProfileAsync(Org org, OrgReq r)
    {
        static string? Clean(string? s, int max) { s = s?.Trim(); return string.IsNullOrEmpty(s) ? null : (s.Length > max ? s[..max] : s); }
        var tax = Clean(r.TaxCode, 20);
        if (tax != null && !System.Text.RegularExpressions.Regex.IsMatch(tax, @"^\d{10}(-\d{3})?$"))
            return "Mã số thuế không hợp lệ (10 số hoặc 10 số-3 số chi nhánh).";
        var type = Clean(r.EntityType, 30);
        if (type != null && type is not ("company" or "branch" or "representative_office" or "subsidiary"))
            return "Loại pháp nhân không hợp lệ.";
        var logo = Clean(r.LogoUrl, 500);
        if (logo != null && !(logo.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || logo.StartsWith("/")))
            return "Logo phải là URL https hoặc đường dẫn nội bộ.";
        if (r.ParentOrgId.HasValue)
        {
            if (r.ParentOrgId.Value == org.Id) return "Đơn vị không thể là cha của chính nó.";
            // walk up the chain to prevent cycles
            Guid? cur = r.ParentOrgId;
            var guard = 0;
            while (cur.HasValue && guard++ < 50)
            {
                if (cur.Value == org.Id) return "Quan hệ cha-con bị vòng lặp.";
                var p = await db.Orgs.IgnoreQueryFilters().Where(o => o.Id == cur.Value).Select(o => new { o.Id, o.ParentOrgId }).FirstOrDefaultAsync();
                if (p == null) return "Không tìm thấy pháp nhân cha.";
                cur = p.ParentOrgId;
            }
        }
        org.TaxCode = tax;
        org.BusinessRegNo = Clean(r.BusinessRegNo, 30);
        org.Address = Clean(r.Address, 300);
        org.LegalRepresentative = Clean(r.LegalRepresentative, 150);
        org.EntityType = type;
        org.LogoUrl = logo;
        org.ParentOrgId = r.ParentOrgId;
        return null;
    }

    [HttpPost("orgs/switch")]
    public async Task<IActionResult> SwitchOrg([FromBody] OrgSwitchReq r)
    {
        if (EnforcePrivilegedRole("Admin") is { } deny) return deny;
        Org? org = null;
        if (r.OrgId.HasValue)
            org = await db.Orgs.IgnoreQueryFilters().FirstOrDefaultAsync(o => o.Id == r.OrgId.Value);
        else if (!string.IsNullOrWhiteSpace(r.ApiKey))
            org = await db.Orgs.IgnoreQueryFilters().FirstOrDefaultAsync(o => o.ApiKey == r.ApiKey.Trim());

        if (org == null) return NotFound(new { error = "Không tìm thấy đơn vị." });
        SetOrgCookie(org.ApiKey);
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { ok = true, currentOrgId = org.Id, name = org.Name, apiKey = org.ApiKey });
    }

    [HttpPost("orgs/reset")]
    public async Task<IActionResult> ResetOrg()
    {
        if (EnforcePrivilegedRole("Admin") is { } deny) return deny;
        Response.Cookies.Delete(TenantContext.CookieName);
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { ok = true, currentOrgId = TenantContext.DefaultOrgId });
    }

    private void SetOrgCookie(string apiKey)
    {
        Response.Cookies.Append(TenantContext.CookieName, apiKey, new CookieOptions
        {
            IsEssential = true,
            HttpOnly = false,
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddDays(30)
        });
    }

    // ── Departments & Org Chart ──
    [HttpGet("departments")]
    public async Task<IActionResult> Departments([FromQuery] string? q, [FromQuery] int? page, [FromQuery] int? pageSize)
    {
        var depts = await svc.DepartmentsAsync(q);
        var hc = await svc.HeadcountByDeptAsync();
        var emps = await db.Employees.AsNoTracking().Where(e => !e.IsDeleted).ToDictionaryAsync(e => e.Id, e => e.FullName);
        var deptLookup = await db.Departments.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name);

        var rows = depts.Select(d => new
        {
            d.Id,
            d.Code,
            d.Name,
            d.ParentDepartmentId,
            parentDeptName = d.ParentDepartmentId.HasValue && deptLookup.TryGetValue(d.ParentDepartmentId.Value, out var pn) ? pn : null,
            d.ManagerEmployeeId,
            managerName = d.ManagerEmployeeId.HasValue && emps.TryGetValue(d.ManagerEmployeeId.Value, out var mn) ? mn : null,
            costCenterCode = d.CostCenterCode ?? $"CC-{d.Code}",
            d.BudgetHeadcount,
            headcount = hc.GetValueOrDefault(d.Id)
        }).ToList();

        return Ok(PaginateOrAll(rows, page, pageSize));
    }

    [HttpGet("departments/tree")]
    public async Task<IActionResult> DepartmentTree() => Ok(await svc.DepartmentTreeAsync());

    [HttpPost("departments")]
    public async Task<IActionResult> CreateDept([FromBody] DeptReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR") is { } deny) return deny;
        if (string.IsNullOrWhiteSpace(r.Name)) return BadRequest(new { error = "Cần tên phòng ban." });
        try
        {
            var id = await svc.CreateDepartmentAsync(new Department
            {
                Name = r.Name.Trim(),
                Code = r.Code ?? "",
                ParentDepartmentId = r.ParentDepartmentId,
                ManagerEmployeeId = r.ManagerEmployeeId,
                CostCenterCode = r.CostCenterCode,
                BudgetHeadcount = Math.Max(0, r.BudgetHeadcount)
            });
            await cache.RemoveByPrefixAsync("hr:");
            return Ok(new { id });
        }
        catch (Exception ex) { return BadRequest(new { error = ex.InnerException?.Message ?? ex.Message }); }
    }

    [HttpPut("departments/{id:int}")]
    public async Task<IActionResult> UpdateDept(int id, [FromBody] DeptReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR") is { } deny) return deny;
        var (ok, msg, d) = await svc.UpdateDepartmentAsync(id, r.Code ?? "", r.Name, r.ParentDepartmentId, r.ManagerEmployeeId, r.CostCenterCode, r.BudgetHeadcount);
        if (!ok) return BadRequest(new { error = msg });
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { ok, msg, dept = d });
    }

    [HttpDelete("departments/{id:int}")]
    public async Task<IActionResult> DeleteDept(int id)
    {
        if (EnforcePrivilegedRole("Admin", "HR") is { } deny) return deny;
        var (ok, msg) = await svc.DeleteDepartmentAsync(id);
        if (!ok) return BadRequest(new { error = msg });
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { ok, msg });
    }

    // ── Employees ──
    [HttpGet("employees")]
    public async Task<IActionResult> Employees([FromQuery] string? q, [FromQuery] int? deptId, [FromQuery] int? status, [FromQuery] int? page, [FromQuery] int? pageSize)
    {
        var all = await svc.EmployeesAsync(q, deptId);
        if (status.HasValue) all = all.Where(e => (int)e.Status == status.Value).ToList();
        // Danh bạ dùng cho mọi nhân viên; lương, tài khoản, mã số thuế chỉ dành cho vai trò nhân sự.
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is not null)
            return Ok(PaginateOrAll(all.Select(e => new
            {
                e.Id, e.Code, e.FullName, e.Position, departmentId = e.DepartmentId, dept = e.Department?.Name,
                e.Email, status = (int)e.Status, statusText = Ui.Emp(e.Status).t, statusCss = Ui.Emp(e.Status).css
            }).ToList(), page, pageSize));
        var rows = all.Select(e => new
        {
            e.Id, e.Code, e.FullName, e.Position, departmentId = e.DepartmentId, dept = e.Department?.Name,
            e.Phone, e.Email, e.JoinDate, e.BaseSalary,
            insuranceSalary = e.InsuranceSalary > 0 ? e.InsuranceSalary : e.BaseSalary,
            e.WageRegion, e.DependentsCount,
            e.MealAllowance, e.TransportAllowance, e.PhoneAllowance, e.ResponsibilityAllowance,
            e.BankName, e.BankAccountNo, e.TaxCode, e.SocialInsNo,
            e.AnnualLeaveDays,
            leaveBalanceDays = e.LeaveBalanceDays > 0 ? e.LeaveBalanceDays : e.AnnualLeaveDays,
            status = (int)e.Status, statusText = Ui.Emp(e.Status).t, statusCss = Ui.Emp(e.Status).css
        }).ToList();
        return Ok(PaginateOrAll(rows, page, pageSize));
    }

    [HttpGet("employees/{id:int}")]
    public async Task<IActionResult> Employee(int id)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var e = await svc.GetEmployeeAsync(id);
        if (e == null) return NotFound(new { error = "Không tìm thấy nhân viên." });

        var attendances = await db.Attendances.AsNoTracking()
            .Where(a => a.EmployeeId == id)
            .OrderByDescending(a => a.WorkDate)
            .Take(60)
            .ToListAsync();

        var shiftSchedules = await db.ShiftSchedules.AsNoTracking()
            .Include(s => s.Shift)
            .Where(s => s.EmployeeId == id)
            .OrderByDescending(s => s.WorkDate)
            .Take(60)
            .ToListAsync();

        var overtimes = await db.OvertimeRequests.AsNoTracking()
            .Where(o => o.EmployeeId == id)
            .OrderByDescending(o => o.WorkDate)
            .Take(60)
            .ToListAsync();

        var payrollLines = await db.PayrollLines.AsNoTracking()
            .Include(l => l.Run)
            .Where(l => l.EmployeeId == id)
            .OrderByDescending(l => l.Run.Period)
            .Take(24)
            .ToListAsync();

        var commissions = await db.CommissionRecords.AsNoTracking()
            .Where(c => c.EmployeeId == id)
            .OrderByDescending(c => c.Period)
            .Take(36)
            .ToListAsync();

        var reviews = await db.PerformanceReviews.AsNoTracking()
            .Include(r => r.Cycle)
            .Where(r => r.EmployeeId == id)
            .OrderByDescending(r => r.UpdatedAt)
            .Take(30)
            .ToListAsync();

        var checklists = await db.EmployeeChecklists.AsNoTracking()
            .Include(cl => cl.Items)
            .Where(cl => cl.EmployeeId == id)
            .OrderByDescending(cl => cl.CreatedAt)
            .Take(20)
            .ToListAsync();

        var idStr = id.ToString();
        var auditLogs = await db.AuditLogs
            .Where(a => (a.EntityName == "Employee" && a.EntityId == idStr)
                || (e.Code != "" && a.Summary.Contains(e.Code))
                || (e.FullName != "" && a.Summary.Contains(e.FullName)))
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .Take(50)
            .ToListAsync();

        return Ok(new
        {
            e.Id, e.Code, e.FullName, e.Position, deptId = e.DepartmentId, dept = e.Department?.Name, e.Phone, e.Email, e.JoinDate, e.BaseSalary,
            insuranceSalary = e.InsuranceSalary > 0 ? e.InsuranceSalary : e.BaseSalary,
            e.WageRegion, e.DependentsCount,
            e.MealAllowance, e.TransportAllowance, e.PhoneAllowance, e.ResponsibilityAllowance,
            e.BankName, e.BankAccountNo, e.TaxCode, e.SocialInsNo,
            e.AnnualLeaveDays,
            leaveBalanceDays = e.LeaveBalanceDays > 0 ? e.LeaveBalanceDays : e.AnnualLeaveDays,
            status = (int)e.Status, statusText = Ui.Emp(e.Status).t, statusCss = Ui.Emp(e.Status).css,
            leaves = e.Leaves.OrderByDescending(l => l.FromDate).Select(l => new
            {
                l.Id, type = Ui.Leave(l.Type), typeCode = (int)l.Type, session = (int)l.Session, sessionText = Ui.LeaveSessionName(l.Session),
                l.FromDate, l.ToDate, days = l.EffectiveDays > 0 ? l.EffectiveDays : l.Days, l.Reason,
                l.ApproverL1, l.ApproverL2, l.RejectReason,
                statusCode = (int)l.Status, status = Ui.LeaveSt(l.Status).t, statusCss = Ui.LeaveSt(l.Status).css
            }),
            attendances = attendances.Select(a => new
            {
                a.Id, workDate = a.WorkDate.ToString("yyyy-MM-dd"),
                checkIn = a.CheckIn, checkOut = a.CheckOut, status = (int)a.Status,
                statusText = a.Status switch { AttendanceStatus.Present => "Đúng giờ", AttendanceStatus.Late => "Đi muộn", AttendanceStatus.Absent => "Vắng mặt", _ => "Nghỉ phép" },
                statusCss = a.Status switch { AttendanceStatus.Present => "success", AttendanceStatus.Late => "warning", AttendanceStatus.Absent => "danger", _ => "info" },
                workHours = a.WorkHours, a.ShiftId, a.LateMinutes, a.EarlyMinutes, a.Note
            }),
            shiftSchedules = shiftSchedules.Select(s => new
            {
                s.Id, workDate = s.WorkDate.ToString("yyyy-MM-dd"), s.ShiftId,
                shiftCode = s.Shift?.Code, shiftName = s.Shift?.Name,
                shiftTime = s.Shift != null ? $"{s.Shift.StartTime}–{s.Shift.EndTime}" : "—",
                s.IsDayOff, s.Note
            }),
            overtimes = overtimes.Select(o => new
            {
                o.Id, workDate = o.WorkDate.ToString("yyyy-MM-dd"), o.Hours, otType = (int)o.OtType,
                otTypeName = Ui.OtTypeName(o.OtType), o.Multiplier, o.Reason,
                estPay = Math.Round((e.BaseSalary / 208m) * o.Hours * o.Multiplier, 0),
                o.ApproverL1, o.ApproverL2, o.RejectReason,
                status = (int)o.Status, statusText = Ui.OtSt(o.Status).t, statusCss = Ui.OtSt(o.Status).css
            }),
            payrollLines = payrollLines.Select(l => new
            {
                l.Id, l.RunId, period = l.Run?.Period ?? "—", closed = l.Run?.Closed ?? false,
                l.PaidDays, l.StandardDays, l.BaseSalary, l.OvertimeHours, l.OvertimePay, l.CommissionAmount,
                allowances = l.MealAllowance + l.TaxableAllowances,
                grossPay = l.GrossPay > 0 ? l.GrossPay : l.BaseSalary + l.Allowance,
                totalEmpIns = l.BhxhEmp + l.BhytEmp + l.BhtnEmp,
                l.PitTax, l.Deduction, net = l.Net,
                totalErIns = l.BhxhEr + l.BhytEr + l.BhtnEr + l.TradeUnionEr,
                totalEmployerCost = l.TotalEmployerCost > 0 ? l.TotalEmployerCost : (l.GrossPay > 0 ? l.GrossPay : l.BaseSalary + l.Allowance)
            }),
            commissions = commissions.Select(c => new
            {
                c.Id, c.Period, mode = (int)c.Mode, modeName = c.Mode == CommissionMode.Sales ? "Sales / TMĐT" : "KTV Xưởng",
                c.NetRevenue, c.AttainmentPct, c.AppliedRatePct, c.StandardBillableHours, c.QualityMultiplier,
                c.CalculatedAmount, c.AdjustmentAmount, c.FinalAmount, c.Note,
                status = (int)c.Status, statusText = Ui.CommSt(c.Status).t, statusCss = Ui.CommSt(c.Status).css
            }),
            reviews = reviews.Select(r => new
            {
                r.Id, r.CycleId, cycleCode = r.Cycle?.Code, cycleName = r.Cycle?.Name,
                r.ReviewerName, r.ObjectiveTitle, r.KeyResultsText, r.WeightPct,
                r.SelfScore, r.ManagerScore, r.FinalScore, r.RatingGrade,
                status = (int)r.Status, statusText = Ui.PerfRevSt(r.Status).t, statusCss = Ui.PerfRevSt(r.Status).css,
                r.Feedback, r.UpdatedAt
            }),
            checklists = checklists.Select(cl =>
            {
                int done = cl.Items.Count(i => i.IsCompleted);
                int total = cl.Items.Count;
                return new
                {
                    cl.Id, flowType = (int)cl.FlowType, flowTypeName = cl.FlowType == ChecklistFlowType.Onboarding ? "Onboarding" : "Offboarding",
                    cl.Title, targetDate = cl.TargetDate.ToString("yyyy-MM-dd"),
                    status = (int)cl.Status, statusText = Ui.CheckSt(cl.Status).t, statusCss = Ui.CheckSt(cl.Status).css,
                    cl.Notes, cl.CompletedAt, doneCount = done, totalCount = total,
                    progressPct = total > 0 ? Math.Round(done * 100.0 / total, 0) : 0,
                    items = cl.Items.OrderBy(i => i.SortOrder).Select(i => new
                    {
                        i.Id, i.Category, i.Title, i.AssigneeRole, i.IsCompleted, i.CompletedBy, i.CompletedAt
                    }).ToList()
                };
            }),
            auditLogs = auditLogs.Select(a => new
            {
                a.Id, a.Actor, a.Action, a.EntityName, a.EntityId, a.Summary, a.CreatedAt
            })
        });
    }

    [HttpPost("employees")]
    public async Task<IActionResult> CreateEmployee([FromBody] EmpReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        if (string.IsNullOrWhiteSpace(r.FullName)) return BadRequest(new { error = "Cần họ tên." });
        try
        {
            var id = await svc.CreateEmployeeAsync(new Employee
            {
                FullName = r.FullName.Trim(),
                Code = r.Code ?? "",
                Position = r.Position,
                DepartmentId = r.DepartmentId,
                Phone = r.Phone,
                Email = r.Email,
                BaseSalary = r.BaseSalary,
                InsuranceSalary = r.InsuranceSalary > 0 ? r.InsuranceSalary : r.BaseSalary,
                WageRegion = r.WageRegion is >= 1 and <= 4 ? r.WageRegion : 1,
                DependentsCount = Math.Max(0, r.DependentsCount),
                MealAllowance = Math.Max(0m, r.MealAllowance),
                TransportAllowance = Math.Max(0m, r.TransportAllowance),
                PhoneAllowance = Math.Max(0m, r.PhoneAllowance),
                ResponsibilityAllowance = Math.Max(0m, r.ResponsibilityAllowance),
                BankName = r.BankName,
                BankAccountNo = r.BankAccountNo,
                TaxCode = r.TaxCode,
                SocialInsNo = r.SocialInsNo,
                AnnualLeaveDays = r.AnnualLeaveDays <= 0 ? 12 : r.AnnualLeaveDays,
                LeaveBalanceDays = r.AnnualLeaveDays <= 0 ? 12m : r.AnnualLeaveDays,
                JoinDate = r.JoinDate == default ? VnTime.Today : r.JoinDate
            });
            await cache.RemoveByPrefixAsync("hr:");
            return Ok(new { id });
        }
        catch (Exception ex) { return BadRequest(new { error = ex.InnerException?.Message ?? ex.Message }); }
    }

    [HttpPut("employees/{id:int}")]
    public async Task<IActionResult> UpdateEmployee(int id, [FromBody] EmpUpdateReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        var e = await svc.UpdateEmployeeFullAsync(id, r.FullName, r.Position, r.DepartmentId, r.Phone, r.Email,
            r.BaseSalary, r.InsuranceSalary, r.WageRegion, r.DependentsCount,
            r.MealAllowance, r.TransportAllowance, r.PhoneAllowance, r.ResponsibilityAllowance,
            r.BankName, r.BankAccountNo, r.TaxCode, r.SocialInsNo,
            r.AnnualLeaveDays, r.Status.HasValue ? (EmpStatus)r.Status.Value : null);
        if (e == null) return NotFound(new { error = "Không tìm thấy nhân viên." });
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { e.Id, e.Code, e.FullName, e.Position, e.DepartmentId, dept = e.Department?.Name, e.BaseSalary, e.InsuranceSalary, e.WageRegion, e.DependentsCount, e.AnnualLeaveDays, e.LeaveBalanceDays, status = (int)e.Status, statusText = Ui.Emp(e.Status).t });
    }

    [HttpDelete("employees/{id:int}")]
    public async Task<IActionResult> DeleteEmployee(int id)
    {
        if (EnforcePrivilegedRole("Admin", "HR") is { } deny) return deny;
        var (ok, archived, msg) = await svc.DeleteOrArchiveEmployeeAsync(id);
        if (!ok) return NotFound(new { error = msg });
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { ok, archived, msg });
    }

    // ── Leaves (Multi-Level L1->L2, 0.5 day, cancel/revoke) ──
    [HttpGet("leaves")]
    public async Task<IActionResult> Leaves([FromQuery] LeaveStatus? status, [FromQuery] string? q, [FromQuery] int? page, [FromQuery] int? pageSize)
    {
        var list = await svc.LeavesAsync(status);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            list = list.Where(l =>
                (l.Employee?.FullName?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (l.Employee?.Code?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (l.Reason?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }
        var leaveIds = list.Select(l => l.Id).ToList();
        var stepRecords = await db.ApprovalStepRecords.AsNoTracking()
            .Where(a => a.EntityType == "LeaveRequest" && leaveIds.Contains(a.EntityId))
            .OrderBy(a => a.StepOrder)
            .ThenBy(a => a.CreatedAt)
            .ToListAsync();
        var stepsByLeave = stepRecords.GroupBy(a => a.EntityId).ToDictionary(g => g.Key, g => g.ToList());

        var rows = list.Select(l => new
        {
            l.Id, l.EmployeeId, employeeCode = l.Employee?.Code, employee = l.Employee?.FullName,
            annualLeaveDays = l.Employee?.LeaveBalanceDays > 0 ? l.Employee.LeaveBalanceDays : (l.Employee?.AnnualLeaveDays ?? 0),
            typeCode = (int)l.Type, type = Ui.Leave(l.Type),
            session = (int)l.Session, sessionText = Ui.LeaveSessionName(l.Session),
            l.FromDate, l.ToDate,
            days = l.EffectiveDays > 0 ? l.EffectiveDays : l.Days,
            calendarDays = l.Days,
            l.Reason, l.ApproverL1, l.ApprovedL1At, l.ApproverL2, l.ApprovedL2At, l.RejectReason, l.CancelledAt, l.CreatedAt,
            status = (int)l.Status, statusText = Ui.LeaveSt(l.Status).t, statusCss = Ui.LeaveSt(l.Status).css,
            approvalHistory = stepsByLeave.TryGetValue(l.Id, out var hist) ? hist : []
        }).ToList();
        return Ok(PaginateOrAll(rows, page, pageSize));
    }

    [HttpPost("leaves")]
    public async Task<IActionResult> FileLeave([FromBody] LeaveReq r)
    {
        int id;
        try
        {
            id = await svc.FileLeaveAsync(new LeaveRequest
            {
                EmployeeId = r.EmployeeId,
                Type = (LeaveType)r.Type,
                Session = (LeaveSession)r.Session,
                FromDate = r.FromDate is null || r.FromDate == default ? VnTime.Today : r.FromDate.Value.Date,
                ToDate = r.ToDate is null || r.ToDate == default ? VnTime.Today : r.ToDate.Value.Date,
                Reason = r.Reason
            });
            await cache.RemoveByPrefixAsync("hr:");
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
        return Ok(new { id });
    }

    [HttpPut("leaves/{id:int}")]
    public async Task<IActionResult> UpdateLeave(int id, [FromBody] LeaveReq r)
    {
        var fromDate = r.FromDate is null || r.FromDate == default ? VnTime.Today : r.FromDate.Value.Date;
        var toDate = r.ToDate is null || r.ToDate == default ? VnTime.Today : r.ToDate.Value.Date;
        var (ok, msg) = await svc.UpdateLeaveAsync(id, (LeaveType)r.Type, fromDate, toDate, (LeaveSession)r.Session, r.Reason);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("leaves/{id:int}/approve")]
    public async Task<IActionResult> Approve(int id, [FromBody] ApproveReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B") is { } deny) return deny;
        var (ok, msg) = await svc.ApproveLeaveAsync(id, r.Approve, r.Level, User?.Identity?.Name ?? r.ApproverName, r.Note);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("leaves/{id:int}/cancel")]
    public async Task<IActionResult> CancelLeave(int id, [FromBody] CancelReq? r)
    {
        var (ok, msg) = await svc.CancelLeaveAsync(id, r?.Reason);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("leaves/{id:int}")]
    public async Task<IActionResult> DeleteLeave(int id)
    {
        var (ok, msg) = await svc.DeleteLeaveAsync(id);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    // ── Overtimes (Multi-Level L1->L2 + 40h/month & 200h/year Cap Watch) ──
    [HttpGet("overtimes")]
    public async Task<IActionResult> Overtimes([FromQuery] OvertimeStatus? status, [FromQuery] string? period, [FromQuery] int? employeeId, [FromQuery] string? q, [FromQuery] int? page, [FromQuery] int? pageSize)
    {
        var list = await svc.OvertimesAsync(status, period, employeeId);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            list = list.Where(o =>
                (o.Employee?.FullName?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (o.Employee?.Code?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (o.Reason?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }
        var allYearOts = await db.OvertimeRequests.AsNoTracking()
            .Where(o => o.Status == OvertimeStatus.Approved || o.Status == OvertimeStatus.PendingL1 || o.Status == OvertimeStatus.PendingL2)
            .ToListAsync();

        var seePay = HrAccess.CanSeePay(User); // the estimate gives the base salary away
        var rows = list.Select(o =>
        {
            decimal mHours = allYearOts.Where(x => x.EmployeeId == o.EmployeeId && x.WorkDate.Year == o.WorkDate.Year && x.WorkDate.Month == o.WorkDate.Month).Sum(x => x.Hours);
            decimal yHours = allYearOts.Where(x => x.EmployeeId == o.EmployeeId && x.WorkDate.Year == o.WorkDate.Year).Sum(x => x.Hours);
            decimal? estPay = !seePay ? null : o.Employee != null ? Math.Round((o.Employee.BaseSalary / 208m) * o.Hours * o.Multiplier, 0) : 0m;
            return new
            {
                o.Id, o.EmployeeId, employeeCode = o.Employee?.Code, employee = o.Employee?.FullName,
                workDate = o.WorkDate.ToString("yyyy-MM-dd"), o.Hours, otType = (int)o.OtType,
                otTypeName = Ui.OtTypeName(o.OtType), o.Multiplier, o.Reason, estPay,
                monthHours = mHours, ytdHours = yHours,
                exceedsMonthlyCap = mHours > 40m, exceedsYtdCap = yHours > 200m,
                o.ApproverL1, o.ApprovedL1At, o.ApproverL2, o.ApprovedL2At, o.RejectReason, o.CreatedAt,
                status = (int)o.Status, statusText = Ui.OtSt(o.Status).t, statusCss = Ui.OtSt(o.Status).css
            };
        }).ToList();
        return Ok(PaginateOrAll(rows, page, pageSize));
    }

    [HttpGet("overtimes/caps/{employeeId:int}")]
    public async Task<IActionResult> OvertimeCaps(int employeeId, [FromQuery] DateTime? workDate)
        => Ok(await svc.GetOvertimeCapsAsync(employeeId, workDate ?? VnTime.Today));

    [HttpPost("overtimes")]
    public async Task<IActionResult> CreateOvertime([FromBody] OvertimeReq r)
    {
        var (ok, msg, id, caps) = await svc.CreateOvertimeAsync(new OvertimeRequest
        {
            EmployeeId = r.EmployeeId,
            WorkDate = r.WorkDate == default ? VnTime.Today : r.WorkDate,
            Hours = r.Hours,
            OtType = (OtType)r.OtType,
            Reason = r.Reason
        }, r.SubmitImmediately ?? true);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg, id, caps }) : BadRequest(new { error = msg });
    }

    [HttpPut("overtimes/{id:int}")]
    public async Task<IActionResult> UpdateOvertime(int id, [FromBody] OvertimeReq r)
    {
        var (ok, msg) = await svc.UpdateOvertimeAsync(id, r.WorkDate == default ? VnTime.Today : r.WorkDate, r.Hours, (OtType)r.OtType, r.Reason);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("overtimes/{id:int}/submit")]
    public async Task<IActionResult> SubmitOvertime(int id)
    {
        var (ok, msg) = await svc.SubmitOvertimeAsync(id);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("overtimes/{id:int}/approve")]
    public async Task<IActionResult> ApproveOvertime(int id, [FromBody] ApproveReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B") is { } deny) return deny;
        var (ok, msg) = await svc.ApproveOvertimeAsync(id, r.Approve, r.Level, User?.Identity?.Name ?? r.ApproverName, r.Note);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("overtimes/{id:int}/cancel")]
    public async Task<IActionResult> CancelOvertime(int id, [FromBody] CancelReq? r)
    {
        var (ok, msg) = await svc.CancelOvertimeAsync(id, r?.Reason);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("overtimes/{id:int}")]
    public async Task<IActionResult> DeleteOvertime(int id)
    {
        var (ok, msg) = await svc.DeleteOvertimeAsync(id);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    // ── Sales & Technician Commission Calculator ──
    [HttpGet("commission-policies")]
    public async Task<IActionResult> CommissionPolicies() => Ok(await svc.CommissionPoliciesAsync());

    [HttpPost("commission-policies")]
    public async Task<IActionResult> SaveCommissionPolicy([FromBody] CommissionPolicyReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "C&B") is { } deny) return deny;
        if (string.IsNullOrWhiteSpace(r.Name)) return BadRequest(new { error = "Cần tên chính sách." });
        var id = await svc.SaveCommissionPolicyAsync(new CommissionPolicy
        {
            Id = r.Id, Code = r.Code ?? "", Name = r.Name.Trim(), Mode = (CommissionMode)r.Mode,
            Tier1ThresholdPct = r.Tier1ThresholdPct, Tier1RatePct = r.Tier1RatePct,
            Tier2ThresholdPct = r.Tier2ThresholdPct, Tier2RatePct = r.Tier2RatePct,
            Tier3ThresholdPct = r.Tier3ThresholdPct, Tier3RatePct = r.Tier3RatePct,
            DefaultSkillHourlyRate = r.DefaultSkillHourlyRate,
            QualityBonusMultiplier = r.QualityBonusMultiplier,
            ComebackPenaltyPerRo = r.ComebackPenaltyPerRo,
            IsActive = r.IsActive
        });
        return Ok(new { id });
    }

    [HttpPost("commissions/simulate")]
    public async Task<IActionResult> SimulateCommission([FromBody] CommissionSimReq r)
    {
        var policy = r.PolicyId.HasValue
            ? await db.CommissionPolicies.AsNoTracking().FirstOrDefaultAsync(p => p.Id == r.PolicyId.Value)
            : await db.CommissionPolicies.AsNoTracking().FirstOrDefaultAsync(p => p.Mode == (CommissionMode)r.Mode && p.IsActive);
        var res = HrService.SimulateCommission((CommissionMode)r.Mode, policy, r.GrossOrHours, r.ReturnsOrRate, r.TargetOrQuality, r.Comebacks, r.Adjustment);
        return Ok(res);
    }

    [HttpGet("commissions")]
    public async Task<IActionResult> Commissions([FromQuery] string? period, [FromQuery] CommissionMode? mode, [FromQuery] CommissionStatus? status, [FromQuery] string? q, [FromQuery] int? page, [FromQuery] int? pageSize)
    {
        var list = await svc.CommissionsAsync(period, mode, status, q);
        var rows = list.Select(c => new
        {
            c.Id, c.EmployeeId, employeeCode = c.Employee?.Code, employee = c.Employee?.FullName,
            dept = c.Employee?.Department?.Name ?? "—", c.PolicyId, c.Period,
            mode = (int)c.Mode, modeName = c.Mode == CommissionMode.Sales ? "Sales / TMĐT" : "KTV Xưởng",
            c.GrossSales, c.CodReturns, c.NetRevenue, c.SalesTarget, c.AttainmentPct, c.AppliedRatePct,
            c.StandardBillableHours, c.SkillHourlyRate, c.QualityMultiplier, c.ComebackCount, c.ComebackPenalty,
            c.CalculatedAmount, c.AdjustmentAmount, c.FinalAmount,
            c.ApprovedBy, c.ApprovedAt, c.Note, c.CreatedAt,
            status = (int)c.Status, statusText = Ui.CommSt(c.Status).t, statusCss = Ui.CommSt(c.Status).css
        }).ToList();
        return Ok(PaginateOrAll(rows, page, pageSize));
    }

    [HttpPost("commissions")]
    public async Task<IActionResult> CreateCommission([FromBody] CommissionReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B") is { } deny) return deny;
        var (ok, msg, id, rec) = await svc.CreateCommissionAsync(r.EmployeeId, r.Period ?? VnTime.CurrentPeriod, (CommissionMode)r.Mode,
            r.PolicyId, r.GrossOrHours, r.ReturnsOrRate, r.TargetOrQuality, r.Comebacks, r.Adjustment, r.Note);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg, id, finalAmount = rec?.FinalAmount }) : BadRequest(new { error = msg });
    }

    [HttpPut("commissions/{id:int}")]
    public async Task<IActionResult> UpdateCommission(int id, [FromBody] CommissionReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B") is { } deny) return deny;
        var (ok, msg, rec) = await svc.UpdateCommissionAsync(id, r.GrossOrHours, r.ReturnsOrRate, r.TargetOrQuality, r.Comebacks, r.Adjustment, r.Note);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg, finalAmount = rec?.FinalAmount }) : BadRequest(new { error = msg });
    }

    [HttpPost("commissions/{id:int}/approve")]
    public async Task<IActionResult> ApproveCommission(int id, [FromBody] ApproveReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B") is { } deny) return deny;
        var (ok, msg) = await svc.ApproveCommissionAsync(id, r.Approve, User?.Identity?.Name ?? r.ApproverName, r.Note);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("commissions/{id:int}")]
    public async Task<IActionResult> DeleteCommission(int id)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B") is { } deny) return deny;
        var (ok, msg) = await svc.DeleteCommissionAsync(id);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    // ── Payrolls & Simulator ──
    [HttpPost("payroll-simulate")]
    public IActionResult SimulatePayroll([FromBody] PayrollSimReq r)
    {
        var res = PayrollCalculator.Calculate(new PayrollCalcInput(
            BaseSalary: r.BaseSalary,
            InsuranceSalary: r.InsuranceSalary,
            WageRegion: r.WageRegion,
            DependentsCount: r.DependentsCount,
            StandardDays: r.StandardDays <= 0 ? 26m : r.StandardDays,
            UnpaidDays: r.UnpaidDays,
            OtHours150: r.OtHours150,
            OtHours200: r.OtHours200,
            OtHours300: r.OtHours300,
            CommissionAmount: r.CommissionAmount,
            MealAllowance: r.MealAllowance,
            TaxableAllowances: r.TaxableAllowances,
            OtherDeduction: r.OtherDeduction
        ));
        return Ok(res);
    }

    [HttpGet("payrolls")]
    public async Task<IActionResult> Payrolls([FromQuery] int? page, [FromQuery] int? pageSize)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var lockMap = await db.PayrollLockApprovals.AsNoTracking().ToDictionaryAsync(x => x.PayrollRunId);
        var list = (await svc.PayrollsAsync()).Select(p =>
        {
            lockMap.TryGetValue(p.Id, out var lk);
            var stage = lk?.Stage ?? (p.Closed ? "CfoLocked" : "Draft");
            return new
            {
                p.Id, p.Period, p.Closed, p.ClosedAt, p.ReopenReason,
                lockStage = stage,
                isImmutableLocked = lk?.IsImmutableLocked ?? false,
                lockHash = lk?.LockHash,
                lines = p.Lines.Count,
                totalGross = p.TotalGross > 0 ? p.TotalGross : p.Lines.Sum(l => l.BaseSalary + l.Allowance),
                totalEmployerCost = p.TotalEmployerCost > 0 ? p.TotalEmployerCost : p.Lines.Sum(l => l.TotalEmployerCost > 0 ? l.TotalEmployerCost : l.BaseSalary + l.Allowance),
                total = p.Total,
                p.CreatedAt
            };
        }).ToList();
        return Ok(PaginateOrAll(list, page, pageSize));
    }

    [HttpGet("payrolls/{id:int}")]
    public async Task<IActionResult> Payroll(int id)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var p = await svc.GetPayrollAsync(id);
        if (p == null) return NotFound(new { error = "Không tìm thấy bảng lương." });
        var empIds = p.Lines.Select(l => l.EmployeeId).Distinct().ToList();
        var empMap = await db.Employees.AsNoTracking()
            .Include(e => e.Department)
            .Where(e => empIds.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id);
        var idStr = id.ToString();
        var auditLogs = await db.AuditLogs.AsNoTracking()
            .Where(a => (a.EntityName == "PayrollRun" && a.EntityId == idStr) || a.Summary.Contains(p.Period))
            .OrderByDescending(a => a.CreatedAt)
            .Take(50)
            .ToListAsync();
        var lockRow = await db.PayrollLockApprovals.AsNoTracking().FirstOrDefaultAsync(x => x.PayrollRunId == id);
        var lockSteps = await db.ApprovalStepRecords.AsNoTracking()
            .Where(a => a.EntityType == "PayrollRun" && a.EntityId == id)
            .OrderBy(a => a.StepOrder)
            .ThenBy(a => a.CreatedAt)
            .ToListAsync();

        return Ok(new
        {
            p.Id, p.Period, p.Closed, p.ClosedAt, p.ReopenReason, p.ReopenedAt, p.CreatedAt,
            lockApproval = new
            {
                stage = lockRow?.Stage ?? (p.Closed ? "CfoLocked" : "Draft"),
                isImmutableLocked = lockRow?.IsImmutableLocked ?? false,
                lockHash = lockRow?.LockHash,
                submittedBy = lockRow?.SubmittedBy,
                submittedAt = lockRow?.SubmittedAt,
                hrApprovedBy = lockRow?.HrApprovedBy,
                hrApprovedAt = lockRow?.HrApprovedAt,
                cfoApprovedBy = lockRow?.CfoApprovedBy,
                cfoApprovedAt = lockRow?.CfoApprovedAt,
                disbursedAt = lockRow?.DisbursedAt,
                notes = lockRow?.Notes,
                approvalSteps = lockSteps
            },
            totalGross = p.TotalGross > 0 ? p.TotalGross : p.Lines.Sum(l => l.BaseSalary + l.Allowance),
            totalEmployerCost = p.TotalEmployerCost > 0 ? p.TotalEmployerCost : p.Lines.Sum(l => l.TotalEmployerCost > 0 ? l.TotalEmployerCost : l.BaseSalary + l.Allowance),
            total = p.Total,
            lines = p.Lines.OrderBy(l => l.EmployeeName).Select(l =>
            {
                empMap.TryGetValue(l.EmployeeId, out var emp);
                return new
                {
                    l.Id,
                    l.EmployeeId,
                    employeeCode = emp?.Code ?? $"NV{l.EmployeeId:D4}",
                    deptName = emp?.Department?.Name ?? "—",
                    taxCode = emp?.TaxCode ?? "—",
                    socialInsNo = emp?.SocialInsNo ?? "—",
                    bankName = emp?.BankName ?? "—",
                    bankAccountNo = emp?.BankAccountNo ?? "—",
                    l.EmployeeName,
                    contractBaseSalary = l.ContractBaseSalary > 0 ? l.ContractBaseSalary : l.BaseSalary,
                    l.BaseSalary, l.Allowance, l.Deduction, net = l.Net,
                    l.StandardDays, l.PaidDays, l.UnpaidDays,
                    l.OvertimeHours, l.OvertimePay, l.ExemptOtAmount, l.CommissionAmount,
                    l.MealAllowance, l.TaxableAllowances, l.ExemptAllowances,
                    grossPay = l.GrossPay > 0 ? l.GrossPay : l.BaseSalary + l.Allowance,
                    l.InsEligible, l.BhxhBhytBase, l.BhtnBase,
                    l.BhxhEmp, l.BhytEmp, l.BhtnEmp,
                    totalEmpIns = l.BhxhEmp + l.BhytEmp + l.BhtnEmp,
                    l.DependentsCount, l.WageRegion,
                    l.PersonalDeduction, l.DependentDeduction, l.TaxableIncome, l.AssessableIncome, l.PitTax,
                    l.BhxhEr, l.BhytEr, l.BhtnEr, l.TradeUnionEr,
                    totalErIns = l.BhxhEr + l.BhytEr + l.BhtnEr + l.TradeUnionEr,
                    totalEmployerCost = l.TotalEmployerCost > 0 ? l.TotalEmployerCost : (l.GrossPay > 0 ? l.GrossPay : l.BaseSalary + l.Allowance)
                };
            }),
            auditLogs = auditLogs.Select(a => new
            {
                a.Id, a.Actor, a.Action, a.EntityName, a.EntityId, a.Summary, a.CreatedAt
            })
        });
    }

    [HttpPost("payrolls")]
    public async Task<IActionResult> RunPayroll([FromBody] PayrollReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "C&B", "Manager") is { } deny) return deny;
        var (ok, msg, id) = await svc.RunPayrollAsync(r.Period ?? VnTime.CurrentPeriod);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { id, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("payrolls/{id:int}/recalculate")]
    public async Task<IActionResult> RecalculatePayroll(int id)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "C&B", "Manager") is { } deny) return deny;
        var (ok, msg, runId) = await svc.RecalculatePayrollAsync(id);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        if (!ok && msg.Contains("bất biến", StringComparison.OrdinalIgnoreCase))
            return Conflict(new { error = "PAYROLL_IMMUTABLE_LOCKED", message = msg });
        return ok ? Ok(new { ok, id = runId, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("payrolls/{id:int}/close")]
    public async Task<IActionResult> ClosePayroll(int id)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "C&B", "Manager") is { } deny) return deny;
        try
        {
            await svc.ClosePayrollAsync(id);
            await cache.RemoveByPrefixAsync("hr:");
            return Ok(new { ok = true, msg = "Đã chốt bảng lương." });
        }
        catch (KeyNotFoundException) { return NotFound(new { error = "Không tìm thấy bảng lương." }); }
    }

    [HttpPost("payrolls/{id:int}/reopen")]
    public async Task<IActionResult> ReopenPayroll(int id, [FromBody] ReopenReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "C&B") is { } deny) return deny;
        var (ok, msg) = await svc.ReopenPayrollAsync(id, r.Reason ?? "");
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        if (!ok && msg.Contains("bất biến", StringComparison.OrdinalIgnoreCase))
            return Conflict(new { error = "PAYROLL_IMMUTABLE_LOCKED", message = msg });
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpGet("payrolls/{id:int}/export")]
    public async Task<IActionResult> ExportPayrollCsv(int id)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") is { } deny) return deny;
        var p = await svc.GetPayrollAsync(id);
        if (p == null) return NotFound(new { error = "Không tìm thấy bảng lương." });
        var sb = new StringBuilder();
        sb.AppendLine("KyLuong,MaNV,HoTen,LuongProRata,OT,HoaHong,PhuCap,TongGross,BH_NLD,ThueTNCN,TongKhauTru,ThucNhan,NSDLD_23_5Pct,TotalCTC,TrangThai");
        foreach (var l in p.Lines)
        {
            decimal empIns = l.BhxhEmp + l.BhytEmp + l.BhtnEmp;
            decimal erIns = l.BhxhEr + l.BhytEr + l.BhtnEr + l.TradeUnionEr;
            decimal gross = l.GrossPay > 0 ? l.GrossPay : l.BaseSalary + l.Allowance;
            decimal ctc = l.TotalEmployerCost > 0 ? l.TotalEmployerCost : gross + erIns;
            sb.AppendLine(string.Join(",",
                SafeCsvCell(p.Period),
                SafeCsvCell(l.EmployeeId.ToString()),
                SafeCsvCell(l.EmployeeName),
                SafeCsvCell(l.BaseSalary.ToString("0")),
                SafeCsvCell(l.OvertimePay.ToString("0")),
                SafeCsvCell(l.CommissionAmount.ToString("0")),
                SafeCsvCell((l.MealAllowance + l.TaxableAllowances).ToString("0")),
                SafeCsvCell(gross.ToString("0")),
                SafeCsvCell(empIns.ToString("0")),
                SafeCsvCell(l.PitTax.ToString("0")),
                SafeCsvCell(l.Deduction.ToString("0")),
                SafeCsvCell(l.Net.ToString("0")),
                SafeCsvCell(erIns.ToString("0")),
                SafeCsvCell(ctc.ToString("0")),
                SafeCsvCell(p.Closed ? "Đã chốt" : "Mở")));
        }
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"payroll-{p.Period}.csv");
    }

    // ── Chấm công ──
    [HttpGet("attendances")]
    public async Task<IActionResult> Attendances([FromQuery] string? period, [FromQuery] int? page, [FromQuery] int? pageSize)
    {
        var list = (await svc.AttendancesAsync(period)).Select(a => new
        {
            a.Id, a.EmployeeId, a.EmployeeName, workDate = a.WorkDate.ToString("yyyy-MM-dd"),
            checkIn = a.CheckIn, checkOut = a.CheckOut, status = (int)a.Status, workHours = a.WorkHours,
            a.ShiftId, a.LateMinutes, a.EarlyMinutes, a.Note
        }).ToList();
        return Ok(PaginateOrAll(list, page, pageSize));
    }

    [HttpGet("attendance-summary")]
    public async Task<IActionResult> AttendanceSummary([FromQuery] string? period)
    {
        var (p, l, ab) = await svc.AttendanceSummaryAsync(period ?? VnTime.CurrentPeriod);
        return Ok(new { present = p, late = l, absent = ab });
    }

    [HttpPost("attendances/{employeeId:int}/checkin")]
    public async Task<IActionResult> CheckIn(int employeeId)
    {
        var (ok, msg) = await svc.CheckInAsync(employeeId);
        await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("attendances/{employeeId:int}/checkout")]
    public async Task<IActionResult> CheckOut(int employeeId)
    {
        var (ok, msg) = await svc.CheckOutAsync(employeeId);
        await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    // ── BI Reports ──
    [HttpGet("reports/payroll-cost")]
    public async Task<IActionResult> PayrollCostReport([FromQuery] string? period)
        => EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") ?? Ok(await svc.GetPayrollCostReportAsync(period));

    [HttpGet("reports/bhxh-pit")]
    public async Task<IActionResult> BhxhPitReport([FromQuery] string? period)
        => EnforcePrivilegedRole("Admin", "HR", "Manager", "C&B", "CFO") ?? Ok(await svc.GetBhxhPitSummaryAsync(period));

    [HttpGet("reports/audit-logs")]
    public async Task<IActionResult> AuditLogs([FromQuery] int take = 100, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var list = await svc.AuditLogsAsync(take);
        return Ok(PaginateOrAll(list, page, pageSize));
    }

    // ── Shifts, Schedules & OT Calculator ──
    [HttpGet("shifts")]
    public async Task<IActionResult> WorkShifts() => Ok(await svc.WorkShiftsAsync());

    [HttpPost("shifts")]
    public async Task<IActionResult> SaveWorkShift([FromBody] WorkShiftReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        try
        {
            var s = await svc.SaveWorkShiftAsync(new WorkShift
            {
                Id = r.Id, Code = r.Code ?? "", Name = r.Name, StartTime = r.StartTime, EndTime = r.EndTime,
                BreakMinutes = r.BreakMinutes, StandardHours = r.StandardHours, GraceLateMinutes = r.GraceLateMinutes,
                IsOvernight = r.IsOvernight, IsActive = r.IsActive
            });
            return Ok(s);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpDelete("shifts/{id:int}")]
    public async Task<IActionResult> DeleteWorkShift(int id)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        var (ok, msg) = await svc.DeleteWorkShiftAsync(id);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpGet("shift-schedules")]
    public async Task<IActionResult> ShiftSchedules([FromQuery] string? period, [FromQuery] int? deptId, [FromQuery] int? page, [FromQuery] int? pageSize)
    {
        var list = (await svc.ShiftSchedulesAsync(period, deptId)).Select(s => new
        {
            s.Id, s.EmployeeId, employeeCode = s.Employee?.Code, employeeName = s.Employee?.FullName,
            dept = s.Employee?.Department?.Name ?? "—", s.ShiftId, shiftCode = s.Shift?.Code, shiftName = s.Shift?.Name,
            shiftTime = s.Shift != null ? $"{s.Shift.StartTime}–{s.Shift.EndTime}" : "—",
            workDate = s.WorkDate.ToString("yyyy-MM-dd"), s.IsDayOff, s.Note
        }).ToList();
        return Ok(PaginateOrAll(list, page, pageSize));
    }

    [HttpPost("shift-schedules/bulk")]
    public async Task<IActionResult> BulkAssignShift([FromBody] BulkShiftReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        if (r.EmployeeIds == null || r.EmployeeIds.Count == 0) return BadRequest(new { error = "Chọn ít nhất 1 nhân viên." });
        try
        {
            var count = await svc.BulkAssignShiftAsync(r.ShiftId, r.EmployeeIds,
                r.FromDate == default ? VnTime.Today : r.FromDate,
                r.ToDate == default ? VnTime.Today.AddDays(6) : r.ToDate);
            return Ok(new { ok = true, assigned = count, msg = $"Đã phân ca cho {count} lượt ngày công." });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("overtimes/calculate")]
    public IActionResult CalculateOvertime([FromBody] OtCalcReq r)
        => Ok(svc.CalculateOvertimePay(r.BaseSalary, r.StandardDays, r.Ot150, r.Ot200, r.Ot300, r.NightHours));

    // ── ATS Recruitment Pipeline ──
    [HttpGet("recruitment/requisitions")]
    public async Task<IActionResult> Requisitions([FromQuery] RequisitionStatus? status, [FromQuery] string? q, [FromQuery] int? page, [FromQuery] int? pageSize)
    {
        var allCands = await db.Candidates.AsNoTracking().ToListAsync();
        var list = (await svc.RequisitionsAsync(status, q)).Select(r => new
        {
            r.Id, r.Code, r.Title, r.DepartmentId, deptName = r.Department?.Name ?? "—",
            r.HeadcountTarget, r.HiredCount, r.SalaryMin, r.SalaryMax, r.EmploymentType, r.Priority,
            targetDate = r.TargetDate?.ToString("yyyy-MM-dd"), r.HiringManagerName, r.Description,
            status = (int)r.Status, statusText = Ui.ReqSt(r.Status).t, statusCss = Ui.ReqSt(r.Status).css,
            candidatesCount = allCands.Count(c => c.RequisitionId == r.Id),
            offerCount = allCands.Count(c => c.RequisitionId == r.Id && c.Stage == CandidateStage.OfferSent),
            r.CreatedAt
        }).ToList();
        return Ok(PaginateOrAll(list, page, pageSize));
    }

    [HttpPost("recruitment/requisitions")]
    public async Task<IActionResult> SaveRequisition([FromBody] JobReqDto r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        try
        {
            var saved = await svc.SaveRequisitionAsync(new JobRequisition
            {
                Id = r.Id, Code = r.Code ?? "", Title = r.Title, DepartmentId = r.DepartmentId,
                HeadcountTarget = r.HeadcountTarget, SalaryMin = r.SalaryMin, SalaryMax = r.SalaryMax,
                EmploymentType = r.EmploymentType ?? "Toàn thời gian", Priority = r.Priority ?? "Normal",
                TargetDate = r.TargetDate, Status = (RequisitionStatus)r.Status,
                HiringManagerName = r.HiringManagerName, Description = r.Description
            });
            return Ok(saved);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpGet("recruitment/candidates")]
    public async Task<IActionResult> Candidates([FromQuery] int? requisitionId, [FromQuery] CandidateStage? stage, [FromQuery] string? q, [FromQuery] int? page, [FromQuery] int? pageSize)
    {
        var scores = await db.InterviewScorecards.AsNoTracking().ToListAsync();
        var list = (await svc.CandidatesAsync(requisitionId, stage, q)).Select(c =>
        {
            var cs = scores.Where(s => s.CandidateId == c.Id).ToList();
            return new
            {
                c.Id, c.Code, c.RequisitionId, reqCode = c.Requisition?.Code, reqTitle = c.Requisition?.Title,
                deptName = c.Requisition?.Department?.Name ?? "—",
                c.FullName, c.Email, c.Phone, c.Source,
                stage = (int)c.Stage, stageText = Ui.CandStage(c.Stage).t, stageCss = Ui.CandStage(c.Stage).css,
                c.ExpectedSalary, c.OfferedSalary,
                offerValidUntil = c.OfferValidUntil?.ToString("yyyy-MM-dd"),
                c.OfferAcceptedAt, c.HiredEmployeeId, c.ResumeNote, c.CreatedAt,
                scorecardCount = cs.Count,
                avgScore = cs.Count > 0 ? Math.Round(cs.Average(x => x.OverallScore), 1) : 0m
            };
        }).ToList();
        return Ok(PaginateOrAll(list, page, pageSize));
    }

    [HttpPost("recruitment/candidates")]
    public async Task<IActionResult> CreateCandidate([FromBody] CandidateReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        try
        {
            var c = await svc.CreateCandidateAsync(new Candidate
            {
                RequisitionId = r.RequisitionId, FullName = r.FullName, Email = r.Email, Phone = r.Phone,
                Source = r.Source ?? "TopCV", ExpectedSalary = r.ExpectedSalary, OfferedSalary = r.OfferedSalary,
                ResumeNote = r.ResumeNote
            });
            return Ok(c);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("recruitment/candidates/{id:int}/stage")]
    public async Task<IActionResult> AdvanceCandidateStage(int id, [FromBody] CandidateStageReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        var (ok, msg, cand, empId) = await svc.AdvanceCandidateStageAsync(
            id, (CandidateStage)r.Stage, r.OfferedSalary, r.OfferValidUntil, r.Note, r.ConvertToEmployee);
        if (!ok) return BadRequest(new { error = msg });
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { ok, msg, stage = (int)cand!.Stage, createdEmployeeId = empId });
    }

    [HttpGet("recruitment/scorecards")]
    public async Task<IActionResult> Scorecards([FromQuery] int? candidateId)
    {
        var list = (await svc.ScorecardsAsync(candidateId)).Select(s => new
        {
            s.Id, s.CandidateId, candidateName = s.Candidate?.FullName, candidateCode = s.Candidate?.Code,
            s.RoundName, s.InterviewerName, s.ScheduledAt,
            s.TechnicalScore, s.CultureScore, s.CommunicationScore, s.OverallScore,
            recommendation = (int)s.Recommendation, recText = Ui.RecText(s.Recommendation).t, recCss = Ui.RecText(s.Recommendation).css,
            s.Notes
        }).ToList();
        return Ok(list);
    }

    [HttpPost("recruitment/scorecards")]
    public async Task<IActionResult> CreateScorecard([FromBody] ScorecardReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        try
        {
            var s = await svc.CreateScorecardAsync(new InterviewScorecard
            {
                CandidateId = r.CandidateId, RoundName = r.RoundName ?? "Vòng 1: Chuyên môn",
                InterviewerName = r.InterviewerName ?? "HR / Trưởng BP",
                ScheduledAt = r.ScheduledAt ?? VnTime.Now,
                TechnicalScore = r.TechnicalScore, CultureScore = r.CultureScore, CommunicationScore = r.CommunicationScore,
                Recommendation = (InterviewRecommendation)r.Recommendation, Notes = r.Notes
            });
            return Ok(s);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    // ── Onboarding & Offboarding Checklists ──
    [HttpGet("checklists")]
    public async Task<IActionResult> Checklists([FromQuery] ChecklistFlowType? flowType, [FromQuery] ChecklistStatus? status, [FromQuery] string? q, [FromQuery] int? page, [FromQuery] int? pageSize)
    {
        var list = (await svc.ChecklistsAsync(flowType, status, q)).Select(cl =>
        {
            int done = cl.Items.Count(i => i.IsCompleted);
            int total = cl.Items.Count;
            return new
            {
                cl.Id, cl.EmployeeId, employeeCode = cl.Employee?.Code, employeeName = cl.Employee?.FullName,
                dept = cl.Employee?.Department?.Name ?? "—",
                flowType = (int)cl.FlowType, flowTypeName = cl.FlowType == ChecklistFlowType.Onboarding ? "Onboarding" : "Offboarding",
                cl.Title, targetDate = cl.TargetDate.ToString("yyyy-MM-dd"),
                status = (int)cl.Status, statusText = Ui.CheckSt(cl.Status).t, statusCss = Ui.CheckSt(cl.Status).css,
                cl.Notes, cl.CompletedAt, cl.CreatedAt,
                doneCount = done, totalCount = total,
                progressPct = total > 0 ? Math.Round(done * 100.0 / total, 0) : 0,
                items = cl.Items.OrderBy(i => i.SortOrder).Select(i => new
                {
                    i.Id, i.Category, i.Title, i.AssigneeRole, i.IsCompleted, i.CompletedBy, i.CompletedAt, i.SortOrder
                }).ToList()
            };
        }).ToList();
        return Ok(PaginateOrAll(list, page, pageSize));
    }

    [HttpPost("checklists")]
    public async Task<IActionResult> CreateChecklist([FromBody] ChecklistReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        try
        {
            var cl = await svc.CreateChecklistAsync(r.EmployeeId, (ChecklistFlowType)r.FlowType, r.Title, r.TargetDate, r.Notes);
            return Ok(new { cl.Id, cl.Title });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("checklists/{id:int}/items")]
    public async Task<IActionResult> AddChecklistItem(int id, [FromBody] ChecklistItemReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        var (ok, msg, item) = await svc.AddChecklistItemAsync(id, r.Category ?? "HR", r.Title, r.AssigneeRole ?? "HR");
        return ok ? Ok(new { ok, msg, itemId = item!.Id }) : BadRequest(new { error = msg });
    }

    [HttpPost("checklist-tasks/{itemId:int}/toggle")]
    public async Task<IActionResult> ToggleChecklistItem(int itemId)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        var (ok, msg, cl) = await svc.ToggleChecklistItemAsync(itemId);
        return ok ? Ok(new { ok, msg, status = (int)cl!.Status }) : BadRequest(new { error = msg });
    }

    [HttpDelete("checklists/{id:int}")]
    public async Task<IActionResult> DeleteChecklist(int id)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        var (ok, msg) = await svc.DeleteChecklistAsync(id);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    // ── OKR / KPI Performance Review Cycles ──
    [HttpGet("performance/cycles")]
    public async Task<IActionResult> PerformanceCycles()
    {
        var reviews = await db.PerformanceReviews.AsNoTracking().ToListAsync();
        var cycles = (await svc.PerformanceCyclesAsync()).Select(c => new
        {
            c.Id, c.Code, c.Name, c.PeriodType,
            startDate = c.StartDate.ToString("yyyy-MM-dd"),
            endDate = c.EndDate.ToString("yyyy-MM-dd"),
            status = (int)c.Status,
            statusText = c.Status.ToString(),
            reviewCount = reviews.Count(r => r.CycleId == c.Id),
            avgScore = reviews.Where(r => r.CycleId == c.Id && r.FinalScore > 0).Select(r => (double?)r.FinalScore).DefaultIfEmpty(0).Average() ?? 0
        }).ToList();
        return Ok(cycles);
    }

    [HttpPost("performance/cycles")]
    public async Task<IActionResult> SavePerformanceCycle([FromBody] PerfCycleReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        try
        {
            var c = await svc.SavePerformanceCycleAsync(new PerformanceCycle
            {
                Id = r.Id, Code = r.Code ?? "", Name = r.Name, PeriodType = r.PeriodType ?? "Quarterly",
                StartDate = r.StartDate == default ? VnTime.Today : r.StartDate,
                EndDate = r.EndDate == default ? VnTime.Today.AddMonths(3) : r.EndDate,
                Status = (PerformanceCycleStatus)r.Status
            });
            return Ok(c);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpGet("performance/reviews")]
    public async Task<IActionResult> PerformanceReviews([FromQuery] int? cycleId, [FromQuery] int? employeeId, [FromQuery] PerformanceReviewStatus? status, [FromQuery] string? q, [FromQuery] int? page, [FromQuery] int? pageSize)
    {
        var list = (await svc.PerformanceReviewsAsync(cycleId, employeeId, status, q)).Select(r => new
        {
            r.Id, r.CycleId, cycleCode = r.Cycle?.Code, cycleName = r.Cycle?.Name,
            r.EmployeeId, employeeCode = r.Employee?.Code, employeeName = r.Employee?.FullName,
            dept = r.Employee?.Department?.Name ?? "—",
            r.ReviewerName, r.ObjectiveTitle, r.KeyResultsText, r.WeightPct,
            r.SelfScore, r.ManagerScore, r.FinalScore, r.RatingGrade,
            status = (int)r.Status, statusText = Ui.PerfRevSt(r.Status).t, statusCss = Ui.PerfRevSt(r.Status).css,
            r.Feedback, r.UpdatedAt
        }).ToList();
        return Ok(PaginateOrAll(list, page, pageSize));
    }

    [HttpPost("performance/reviews")]
    public async Task<IActionResult> SavePerformanceReview([FromBody] PerfReviewReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        try
        {
            var saved = await svc.SavePerformanceReviewAsync(new PerformanceReview
            {
                Id = r.Id, CycleId = r.CycleId, EmployeeId = r.EmployeeId, ReviewerName = r.ReviewerName ?? "Quản lý trực tiếp",
                ObjectiveTitle = r.ObjectiveTitle, KeyResultsText = r.KeyResultsText ?? "",
                WeightPct = r.WeightPct > 0 ? r.WeightPct : 100m, SelfScore = r.SelfScore, ManagerScore = r.ManagerScore,
                Feedback = r.Feedback
            });
            return Ok(saved);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("performance/reviews/{id:int}/advance")]
    public async Task<IActionResult> AdvancePerformanceReview(int id, [FromBody] PerfAdvanceReq r)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "Manager") is { } deny) return deny;
        var (ok, msg, rev) = await svc.AdvancePerformanceReviewAsync(id, r.SelfScore, r.ManagerScore, r.Feedback, r.TargetStatus.HasValue ? (PerformanceReviewStatus)r.TargetStatus.Value : null);
        return ok ? Ok(new { ok, msg, finalScore = rev!.FinalScore, ratingGrade = rev.RatingGrade, status = (int)rev.Status }) : BadRequest(new { error = msg });
    }

    // ── Statutory Policies ──
    [HttpGet("statutory-policies")]
    public async Task<IActionResult> StatutoryPolicies() => Ok(await svc.StatutoryPoliciesAsync());

    [HttpPost("statutory-policies")]
    public async Task<IActionResult> SaveStatutoryPolicy([FromBody] StatutoryPolicyConfig cfg)
    {
        if (EnforcePrivilegedRole("Admin", "HR", "C&B") is { } deny) return deny;
        try { return Ok(await svc.SaveStatutoryPolicyAsync(cfg)); }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }
}

public record DashDto(int Headcount, int OnLeave, int PendingLeaves, decimal PayrollMonth, List<ByDeptDto> ByDept, int PendingOvertimes = 0, decimal CurrentMonthCommission = 0m);
public record ByDeptDto(string Dept, int Count, string? Code = null);

public class OrgReq
{
    public string Name { get; set; } = ""; public bool SwitchTo { get; set; }
    public string? TaxCode { get; set; } public string? BusinessRegNo { get; set; } public string? Address { get; set; }
    public string? LegalRepresentative { get; set; } public string? EntityType { get; set; } public string? LogoUrl { get; set; }
    public Guid? ParentOrgId { get; set; }
}
public class OrgSwitchReq { public Guid? OrgId { get; set; } public string? ApiKey { get; set; } }

public class DeptReq
{
    public string Name { get; set; } = "";
    public string? Code { get; set; }
    public int? ParentDepartmentId { get; set; }
    public int? ManagerEmployeeId { get; set; }
    public string? CostCenterCode { get; set; }
    public int BudgetHeadcount { get; set; }
}

public class EmpReq
{
    public string FullName { get; set; } = ""; public string? Code { get; set; } public string? Position { get; set; }
    public int? DepartmentId { get; set; } public string? Phone { get; set; } public string? Email { get; set; }
    public decimal BaseSalary { get; set; } public decimal InsuranceSalary { get; set; }
    public int WageRegion { get; set; } = 1; public int DependentsCount { get; set; }
    public decimal MealAllowance { get; set; } public decimal TransportAllowance { get; set; }
    public decimal PhoneAllowance { get; set; } public decimal ResponsibilityAllowance { get; set; }
    public string? BankName { get; set; } public string? BankAccountNo { get; set; }
    public string? TaxCode { get; set; } public string? SocialInsNo { get; set; }
    public int AnnualLeaveDays { get; set; } public DateTime JoinDate { get; set; }
}

public class EmpUpdateReq
{
    public string? FullName { get; set; } public string? Position { get; set; }
    public int? DepartmentId { get; set; } public string? Phone { get; set; } public string? Email { get; set; }
    public decimal? BaseSalary { get; set; } public decimal? InsuranceSalary { get; set; }
    public int? WageRegion { get; set; } public int? DependentsCount { get; set; }
    public decimal? MealAllowance { get; set; } public decimal? TransportAllowance { get; set; }
    public decimal? PhoneAllowance { get; set; } public decimal? ResponsibilityAllowance { get; set; }
    public string? BankName { get; set; } public string? BankAccountNo { get; set; }
    public string? TaxCode { get; set; } public string? SocialInsNo { get; set; }
    public int? AnnualLeaveDays { get; set; } public int? Status { get; set; }
}

public class LeaveReq { public int EmployeeId { get; set; } public int Type { get; set; } public int Session { get; set; } public DateTime? FromDate { get; set; } public DateTime? ToDate { get; set; } public string? Reason { get; set; } }
public class ApproveReq { public bool Approve { get; set; } public int? Level { get; set; } public string? ApproverName { get; set; } public string? Note { get; set; } }
public class CancelReq { public string? Reason { get; set; } }
public class ReopenReq { public string? Reason { get; set; } }
public class OvertimeReq { public int EmployeeId { get; set; } public DateTime WorkDate { get; set; } public decimal Hours { get; set; } public int OtType { get; set; } public string? Reason { get; set; } public bool? SubmitImmediately { get; set; } }

public class CommissionPolicyReq
{
    public int Id { get; set; }
    public string? Code { get; set; }
    public string Name { get; set; } = "";
    public int Mode { get; set; }
    public decimal Tier1ThresholdPct { get; set; } = 80m;
    public decimal Tier1RatePct { get; set; } = 2.0m;
    public decimal Tier2ThresholdPct { get; set; } = 100m;
    public decimal Tier2RatePct { get; set; } = 3.0m;
    public decimal Tier3ThresholdPct { get; set; } = 120m;
    public decimal Tier3RatePct { get; set; } = 4.5m;
    public decimal DefaultSkillHourlyRate { get; set; } = 120_000m;
    public decimal QualityBonusMultiplier { get; set; } = 1.10m;
    public decimal ComebackPenaltyPerRo { get; set; } = 150_000m;
    public bool IsActive { get; set; } = true;
}

public class CommissionSimReq
{
    public int Mode { get; set; }
    public int? PolicyId { get; set; }
    public decimal GrossOrHours { get; set; }
    public decimal ReturnsOrRate { get; set; }
    public decimal TargetOrQuality { get; set; }
    public int Comebacks { get; set; }
    public decimal Adjustment { get; set; }
}

public class CommissionReq : CommissionSimReq
{
    public int EmployeeId { get; set; }
    public string? Period { get; set; }
    public string? Note { get; set; }
}

public class PayrollReq { public string? Period { get; set; } }

public class PayrollSimReq
{
    public decimal BaseSalary { get; set; } = 20_000_000m;
    public decimal InsuranceSalary { get; set; }
    public int WageRegion { get; set; } = 1;
    public int DependentsCount { get; set; }
    public decimal StandardDays { get; set; } = 26m;
    public decimal UnpaidDays { get; set; }
    public decimal OtHours150 { get; set; }
    public decimal OtHours200 { get; set; }
    public decimal OtHours300 { get; set; }
    public decimal CommissionAmount { get; set; }
    public decimal MealAllowance { get; set; } = 730_000m;
    public decimal TaxableAllowances { get; set; }
    public decimal OtherDeduction { get; set; }
}

public class WorkShiftReq { public int Id { get; set; } public string? Code { get; set; } public string Name { get; set; } = ""; public string StartTime { get; set; } = "08:00"; public string EndTime { get; set; } = "17:30"; public int BreakMinutes { get; set; } = 90; public decimal StandardHours { get; set; } = 8m; public int GraceLateMinutes { get; set; } = 15; public bool IsOvernight { get; set; } public bool IsActive { get; set; } = true; }
public class BulkShiftReq { public int ShiftId { get; set; } public List<int> EmployeeIds { get; set; } = []; public DateTime FromDate { get; set; } public DateTime ToDate { get; set; } }
public class OtCalcReq { public decimal BaseSalary { get; set; } = 20_800_000m; public decimal StandardDays { get; set; } = 26m; public decimal Ot150 { get; set; } public decimal Ot200 { get; set; } public decimal Ot300 { get; set; } public decimal NightHours { get; set; } }
public class JobReqDto { public int Id { get; set; } public string? Code { get; set; } public string Title { get; set; } = ""; public int? DepartmentId { get; set; } public int HeadcountTarget { get; set; } = 1; public decimal SalaryMin { get; set; } public decimal SalaryMax { get; set; } public string? EmploymentType { get; set; } public string? Priority { get; set; } public DateTime? TargetDate { get; set; } public int Status { get; set; } = 1; public string? HiringManagerName { get; set; } public string? Description { get; set; } }
public class CandidateReq { public int RequisitionId { get; set; } public string FullName { get; set; } = ""; public string? Email { get; set; } public string? Phone { get; set; } public string? Source { get; set; } public decimal ExpectedSalary { get; set; } public decimal OfferedSalary { get; set; } public string? ResumeNote { get; set; } }
public class CandidateStageReq { public int Stage { get; set; } public decimal? OfferedSalary { get; set; } public DateTime? OfferValidUntil { get; set; } public string? Note { get; set; } public bool ConvertToEmployee { get; set; } }
public class ScorecardReq { public int CandidateId { get; set; } public string? RoundName { get; set; } public string? InterviewerName { get; set; } public DateTime? ScheduledAt { get; set; } public decimal TechnicalScore { get; set; } = 8m; public decimal CultureScore { get; set; } = 8m; public decimal CommunicationScore { get; set; } = 8m; public int Recommendation { get; set; } = 1; public string? Notes { get; set; } }
public class ChecklistReq { public int EmployeeId { get; set; } public int FlowType { get; set; } public string? Title { get; set; } public DateTime? TargetDate { get; set; } public string? Notes { get; set; } }
public class ChecklistItemReq { public string? Category { get; set; } public string Title { get; set; } = ""; public string? AssigneeRole { get; set; } }
public class PerfCycleReq { public int Id { get; set; } public string? Code { get; set; } public string Name { get; set; } = ""; public string? PeriodType { get; set; } public DateTime StartDate { get; set; } public DateTime EndDate { get; set; } public int Status { get; set; } = 1; }
public class PerfReviewReq { public int Id { get; set; } public int CycleId { get; set; } public int EmployeeId { get; set; } public string? ReviewerName { get; set; } public string ObjectiveTitle { get; set; } = ""; public string? KeyResultsText { get; set; } public decimal WeightPct { get; set; } = 100m; public decimal SelfScore { get; set; } public decimal ManagerScore { get; set; } public string? Feedback { get; set; } }
public class PerfAdvanceReq { public decimal? SelfScore { get; set; } public decimal? ManagerScore { get; set; } public string? Feedback { get; set; } public int? TargetStatus { get; set; } }
