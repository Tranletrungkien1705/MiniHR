using System.Text;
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
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Controller(IHrService svc, ICache cache, ITenantContext tenant, AppDbContext db) : ControllerBase
{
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
        var orgs = await db.Orgs.IgnoreQueryFilters().OrderBy(o => o.CreatedAt)
            .Select(o => new { o.Id, o.Name, o.ApiKey, o.CreatedAt, current = o.Id == tenant.OrgId }).ToListAsync();
        return Ok(new { currentOrgId = tenant.OrgId, items = orgs });
    }

    [HttpPost("orgs")]
    public async Task<IActionResult> CreateOrg([FromBody] OrgReq r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) return BadRequest(new { error = "Cần tên đơn vị." });
        var org = new Org { Name = r.Name.Trim(), ApiKey = "hr_" + Guid.NewGuid().ToString("N")[..16], CreatedAt = VnTime.Now };
        db.Orgs.Add(org);
        await db.SaveChangesAsync();
        if (r.SwitchTo) SetOrgCookie(org.ApiKey);
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { org.Id, org.Name, org.ApiKey, org.CreatedAt, switched = r.SwitchTo });
    }

    [HttpPut("orgs/{id:guid}")]
    public async Task<IActionResult> UpdateOrg(Guid id, [FromBody] OrgReq r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) return BadRequest(new { error = "Cần tên đơn vị." });
        var org = await db.Orgs.IgnoreQueryFilters().FirstOrDefaultAsync(o => o.Id == id);
        if (org == null) return NotFound(new { error = "Không tìm thấy đơn vị." });
        org.Name = r.Name.Trim();
        await db.SaveChangesAsync();
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { org.Id, org.Name, org.ApiKey });
    }

    [HttpPost("orgs/switch")]
    public async Task<IActionResult> SwitchOrg([FromBody] OrgSwitchReq r)
    {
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
        var (ok, msg, d) = await svc.UpdateDepartmentAsync(id, r.Code ?? "", r.Name, r.ParentDepartmentId, r.ManagerEmployeeId, r.CostCenterCode, r.BudgetHeadcount);
        if (!ok) return BadRequest(new { error = msg });
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { ok, msg, dept = d });
    }

    [HttpDelete("departments/{id:int}")]
    public async Task<IActionResult> DeleteDept(int id)
    {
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
        var e = await svc.GetEmployeeAsync(id);
        if (e == null) return NotFound(new { error = "Không tìm thấy nhân viên." });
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
                l.Id, type = Ui.Leave(l.Type), session = (int)l.Session, sessionText = Ui.LeaveSessionName(l.Session),
                l.FromDate, l.ToDate, days = l.EffectiveDays > 0 ? l.EffectiveDays : l.Days, l.Reason,
                statusCode = (int)l.Status, status = Ui.LeaveSt(l.Status).t, statusCss = Ui.LeaveSt(l.Status).css
            })
        });
    }

    [HttpPost("employees")]
    public async Task<IActionResult> CreateEmployee([FromBody] EmpReq r)
    {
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
            status = (int)l.Status, statusText = Ui.LeaveSt(l.Status).t, statusCss = Ui.LeaveSt(l.Status).css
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
                FromDate = r.FromDate == default ? VnTime.Today : r.FromDate.Date,
                ToDate = r.ToDate == default ? VnTime.Today : r.ToDate.Date,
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
        var (ok, msg) = await svc.UpdateLeaveAsync(id, (LeaveType)r.Type, r.FromDate, r.ToDate, (LeaveSession)r.Session, r.Reason);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("leaves/{id:int}/approve")]
    public async Task<IActionResult> Approve(int id, [FromBody] ApproveReq r)
    {
        var (ok, msg) = await svc.ApproveLeaveAsync(id, r.Approve, r.Level, r.ApproverName, r.Note);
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

        var rows = list.Select(o =>
        {
            decimal mHours = allYearOts.Where(x => x.EmployeeId == o.EmployeeId && x.WorkDate.Year == o.WorkDate.Year && x.WorkDate.Month == o.WorkDate.Month).Sum(x => x.Hours);
            decimal yHours = allYearOts.Where(x => x.EmployeeId == o.EmployeeId && x.WorkDate.Year == o.WorkDate.Year).Sum(x => x.Hours);
            decimal estPay = o.Employee != null ? Math.Round((o.Employee.BaseSalary / 208m) * o.Hours * o.Multiplier, 0) : 0m;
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
        var (ok, msg) = await svc.ApproveOvertimeAsync(id, r.Approve, r.Level, r.ApproverName, r.Note);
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
        var (ok, msg, id, rec) = await svc.CreateCommissionAsync(r.EmployeeId, r.Period ?? VnTime.CurrentPeriod, (CommissionMode)r.Mode,
            r.PolicyId, r.GrossOrHours, r.ReturnsOrRate, r.TargetOrQuality, r.Comebacks, r.Adjustment, r.Note);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg, id, finalAmount = rec?.FinalAmount }) : BadRequest(new { error = msg });
    }

    [HttpPut("commissions/{id:int}")]
    public async Task<IActionResult> UpdateCommission(int id, [FromBody] CommissionReq r)
    {
        var (ok, msg, rec) = await svc.UpdateCommissionAsync(id, r.GrossOrHours, r.ReturnsOrRate, r.TargetOrQuality, r.Comebacks, r.Adjustment, r.Note);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg, finalAmount = rec?.FinalAmount }) : BadRequest(new { error = msg });
    }

    [HttpPost("commissions/{id:int}/approve")]
    public async Task<IActionResult> ApproveCommission(int id, [FromBody] ApproveReq r)
    {
        var (ok, msg) = await svc.ApproveCommissionAsync(id, r.Approve, r.ApproverName, r.Note);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("commissions/{id:int}")]
    public async Task<IActionResult> DeleteCommission(int id)
    {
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
        var list = (await svc.PayrollsAsync()).Select(p => new
        {
            p.Id, p.Period, p.Closed, p.ClosedAt, p.ReopenReason,
            lines = p.Lines.Count,
            totalGross = p.TotalGross > 0 ? p.TotalGross : p.Lines.Sum(l => l.BaseSalary + l.Allowance),
            totalEmployerCost = p.TotalEmployerCost > 0 ? p.TotalEmployerCost : p.Lines.Sum(l => l.TotalEmployerCost > 0 ? l.TotalEmployerCost : l.BaseSalary + l.Allowance),
            total = p.Total,
            p.CreatedAt
        }).ToList();
        return Ok(PaginateOrAll(list, page, pageSize));
    }

    [HttpGet("payrolls/{id:int}")]
    public async Task<IActionResult> Payroll(int id)
    {
        var p = await svc.GetPayrollAsync(id);
        if (p == null) return NotFound(new { error = "Không tìm thấy bảng lương." });
        return Ok(new
        {
            p.Id, p.Period, p.Closed, p.ClosedAt, p.ReopenReason, p.CreatedAt,
            totalGross = p.TotalGross > 0 ? p.TotalGross : p.Lines.Sum(l => l.BaseSalary + l.Allowance),
            totalEmployerCost = p.TotalEmployerCost > 0 ? p.TotalEmployerCost : p.Lines.Sum(l => l.TotalEmployerCost > 0 ? l.TotalEmployerCost : l.BaseSalary + l.Allowance),
            total = p.Total,
            lines = p.Lines.OrderBy(l => l.EmployeeName).Select(l => new
            {
                l.EmployeeId, l.EmployeeName,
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
            })
        });
    }

    [HttpPost("payrolls")]
    public async Task<IActionResult> RunPayroll([FromBody] PayrollReq r)
    {
        var (ok, msg, id) = await svc.RunPayrollAsync(r.Period ?? VnTime.CurrentPeriod);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { id, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("payrolls/{id:int}/close")]
    public async Task<IActionResult> ClosePayroll(int id)
    {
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
        var (ok, msg) = await svc.ReopenPayrollAsync(id, r.Reason ?? "");
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpGet("payrolls/{id:int}/export")]
    public async Task<IActionResult> ExportPayrollCsv(int id)
    {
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
            checkIn = a.CheckIn, checkOut = a.CheckOut, status = (int)a.Status, workHours = a.WorkHours, a.Note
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
        => Ok(await svc.GetPayrollCostReportAsync(period));
}

public record DashDto(int Headcount, int OnLeave, int PendingLeaves, decimal PayrollMonth, List<ByDeptDto> ByDept, int PendingOvertimes = 0, decimal CurrentMonthCommission = 0m);
public record ByDeptDto(string Dept, int Count, string? Code = null);

public class OrgReq { public string Name { get; set; } = ""; public bool SwitchTo { get; set; } }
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

public class LeaveReq { public int EmployeeId { get; set; } public int Type { get; set; } public int Session { get; set; } public DateTime FromDate { get; set; } public DateTime ToDate { get; set; } public string? Reason { get; set; } }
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
