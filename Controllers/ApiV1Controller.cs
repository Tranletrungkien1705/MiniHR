using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniHR.Data;
using MiniHR.Models;
using MiniHR.Services;

namespace MiniHR.Controllers;

/// <summary>
/// API JSON cho SPA React. DTO phẳng. Dashboard cache Redis 30s theo tenant (X-Cache).
/// Nhân sự: phòng ban, nhân viên, nghỉ phép (Pending→Approved/Rejected), bảng lương theo kỳ (Net = lương + phụ cấp − khấu trừ).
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

    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard()
    {
        var key = $"hr:dash:{tenant.OrgId}";
        var hit = await cache.GetAsync<DashDto>(key);
        if (hit != null) { Response.Headers["X-Cache"] = "HIT"; return Ok(hit); }
        var d = await svc.DashboardAsync();
        var dto = new DashDto(d.Headcount, d.OnLeave, d.PendingLeaves, d.PayrollMonth,
            d.ByDept.Select(x => new ByDeptDto(x.Item1, x.Item2)).ToList());
        await cache.SetAsync(key, dto, TimeSpan.FromSeconds(30));
        Response.Headers["X-Cache"] = "MISS";
        return Ok(dto);
    }

    [HttpGet("orgs")]
    public async Task<IActionResult> Orgs()
    {
        var orgs = await db.Orgs.OrderBy(o => o.CreatedAt)
            .Select(o => new { o.Id, o.Name, o.ApiKey, o.CreatedAt, current = o.Id == tenant.OrgId }).ToListAsync();
        return Ok(new { currentOrgId = tenant.OrgId, items = orgs });
    }

    [HttpGet("departments")]
    public async Task<IActionResult> Departments()
    {
        var depts = await svc.DepartmentsAsync();
        var hc = await svc.HeadcountByDeptAsync();
        return Ok(depts.Select(d => new { d.Id, d.Code, d.Name, headcount = hc.GetValueOrDefault(d.Id) }));
    }

    [HttpPost("departments")]
    public async Task<IActionResult> CreateDept([FromBody] DeptReq r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) return BadRequest(new { error = "Cần tên phòng ban." });
        var id = await svc.CreateDepartmentAsync(new Department { Name = r.Name.Trim(), Code = r.Code ?? "" });
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { id });
    }

    [HttpGet("employees")]
    public async Task<IActionResult> Employees([FromQuery] string? q, [FromQuery] int? deptId)
        => Ok((await svc.EmployeesAsync(q, deptId)).Select(e => new
        {
            e.Id, e.Code, e.FullName, e.Position, departmentId = e.DepartmentId, dept = e.Department?.Name,
            e.Phone, e.Email, e.JoinDate, e.BaseSalary, e.AnnualLeaveDays,
            status = (int)e.Status, statusText = Ui.Emp(e.Status).t, statusCss = Ui.Emp(e.Status).css
        }));

    [HttpGet("employees/{id:int}")]
    public async Task<IActionResult> Employee(int id)
    {
        var e = await svc.GetEmployeeAsync(id);
        if (e == null) return NotFound(new { error = "Không tìm thấy nhân viên." });
        return Ok(new
        {
            e.Id, e.Code, e.FullName, e.Position, deptId = e.DepartmentId, dept = e.Department?.Name, e.Phone, e.Email, e.JoinDate, e.BaseSalary, e.AnnualLeaveDays,
            status = (int)e.Status, statusText = Ui.Emp(e.Status).t, statusCss = Ui.Emp(e.Status).css,
            leaves = e.Leaves.OrderByDescending(l => l.FromDate).Select(l => new { l.Id, type = Ui.Leave(l.Type), l.FromDate, l.ToDate, days = l.Days, l.Reason, status = Ui.LeaveSt(l.Status).t, statusCss = Ui.LeaveSt(l.Status).css })
        });
    }

    [HttpPost("employees")]
    public async Task<IActionResult> CreateEmployee([FromBody] EmpReq r)
    {
        if (string.IsNullOrWhiteSpace(r.FullName)) return BadRequest(new { error = "Cần họ tên." });
        var id = await svc.CreateEmployeeAsync(new Employee
        {
            FullName = r.FullName.Trim(), Code = r.Code ?? "", Position = r.Position, DepartmentId = r.DepartmentId,
            Phone = r.Phone, Email = r.Email, BaseSalary = r.BaseSalary, AnnualLeaveDays = r.AnnualLeaveDays <= 0 ? 12 : r.AnnualLeaveDays,
            JoinDate = r.JoinDate == default ? DateTime.Today : r.JoinDate
        });
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { id });
    }

    [HttpPut("employees/{id:int}")]
    public async Task<IActionResult> UpdateEmployee(int id, [FromBody] EmpUpdateReq r)
    {
        var e = await svc.UpdateEmployeeAsync(id, r.FullName, r.Position, r.DepartmentId, r.Phone, r.Email, r.BaseSalary, r.AnnualLeaveDays, r.Status.HasValue ? (EmpStatus)r.Status.Value : null);
        if (e == null) return NotFound(new { error = "Không tìm thấy nhân viên." });
        await cache.RemoveByPrefixAsync("hr:");
        return Ok(new { e.Id, e.Code, e.FullName, e.Position, e.DepartmentId, dept = e.Department?.Name, e.BaseSalary, e.AnnualLeaveDays, status = (int)e.Status, statusText = Ui.Emp(e.Status).t });
    }

    [HttpGet("leaves")]
    public async Task<IActionResult> Leaves([FromQuery] LeaveStatus? status)
        => Ok((await svc.LeavesAsync(status)).Select(l => new
        {
            l.Id, l.EmployeeId, employeeCode = l.Employee?.Code, employee = l.Employee?.FullName,
            annualLeaveDays = l.Employee?.AnnualLeaveDays ?? 0,
            type = Ui.Leave(l.Type), l.FromDate, l.ToDate, days = l.Days, l.Reason, l.CreatedAt,
            status = (int)l.Status, statusText = Ui.LeaveSt(l.Status).t, statusCss = Ui.LeaveSt(l.Status).css
        }));

    [HttpPost("leaves")]
    public async Task<IActionResult> FileLeave([FromBody] LeaveReq r)
    {
        int id;
        try
        {
            id = await svc.FileLeaveAsync(new LeaveRequest
            {
                EmployeeId = r.EmployeeId, Type = (LeaveType)r.Type,
                FromDate = r.FromDate == default ? DateTime.Today : r.FromDate,
                ToDate = r.ToDate == default ? DateTime.Today : r.ToDate, Reason = r.Reason
            });
            await cache.RemoveByPrefixAsync("hr:");
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
        return Ok(new { id });
    }

    [HttpPost("leaves/{id:int}/approve")]
    public async Task<IActionResult> Approve(int id, [FromBody] ApproveReq r)
    {
        var (ok, msg) = await svc.ApproveLeaveAsync(id, r.Approve);
        if (ok) await cache.RemoveByPrefixAsync("hr:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpGet("payrolls")]
    public async Task<IActionResult> Payrolls()
        => Ok((await svc.PayrollsAsync()).Select(p => new { p.Id, p.Period, p.Closed, lines = p.Lines.Count, total = p.Total, p.CreatedAt }));

    [HttpGet("payrolls/{id:int}")]
    public async Task<IActionResult> Payroll(int id)
    {
        var p = await svc.GetPayrollAsync(id);
        if (p == null) return NotFound(new { error = "Không tìm thấy bảng lương." });
        return Ok(new
        {
            p.Id, p.Period, p.Closed, p.CreatedAt, total = p.Total,
            lines = p.Lines.Select(l => new { l.EmployeeId, l.EmployeeName, l.BaseSalary, l.Allowance, l.Deduction, net = l.Net })
        });
    }

    [HttpPost("payrolls")]
    public async Task<IActionResult> RunPayroll([FromBody] PayrollReq r)
    {
        var (ok, msg, id) = await svc.RunPayrollAsync(r.Period ?? DateTime.Today.ToString("yyyy-MM"));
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
        catch (KeyNotFoundException)
        {
            return NotFound(new { error = "Không tìm thấy bảng lương." });
        }
    }

    [HttpGet("payrolls/{id:int}/export")]
    public async Task<IActionResult> ExportPayrollCsv(int id)
    {
        var p = await svc.GetPayrollAsync(id);
        if (p == null) return NotFound(new { error = "Không tìm thấy bảng lương." });
        var sb = new StringBuilder();
        sb.AppendLine("KyLuong,MaNV,HoTen,LuongCoBan,PhuCap,KhauTru,ThucNhan,TrangThai");
        foreach (var l in p.Lines)
        {
            sb.AppendLine(string.Join(",",
                SafeCsvCell(p.Period),
                SafeCsvCell(l.EmployeeId.ToString()),
                SafeCsvCell(l.EmployeeName),
                SafeCsvCell(l.BaseSalary.ToString("0")),
                SafeCsvCell(l.Allowance.ToString("0")),
                SafeCsvCell(l.Deduction.ToString("0")),
                SafeCsvCell(l.Net.ToString("0")),
                SafeCsvCell(p.Closed ? "Đã chốt" : "Mở")));
        }
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"payroll-{p.Period}.csv");
    }

    // ── Chấm công ──
    [HttpGet("attendances")]
    public async Task<IActionResult> Attendances([FromQuery] string? period)
        => Ok((await svc.AttendancesAsync(period)).Select(a => new { a.Id, a.EmployeeId, a.EmployeeName, workDate = a.WorkDate.ToString("yyyy-MM-dd"), checkIn = a.CheckIn, checkOut = a.CheckOut, status = (int)a.Status, workHours = a.WorkHours, a.Note }));

    [HttpGet("attendance-summary")]
    public async Task<IActionResult> AttendanceSummary([FromQuery] string? period)
    { var (p, l, ab) = await svc.AttendanceSummaryAsync(period ?? DateTime.Today.ToString("yyyy-MM")); return Ok(new { present = p, late = l, absent = ab }); }

    [HttpPost("attendances/{employeeId:int}/checkin")]
    public async Task<IActionResult> CheckIn(int employeeId)
    { var (ok, msg) = await svc.CheckInAsync(employeeId); await cache.RemoveByPrefixAsync("hr:"); return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg }); }

    [HttpPost("attendances/{employeeId:int}/checkout")]
    public async Task<IActionResult> CheckOut(int employeeId)
    { var (ok, msg) = await svc.CheckOutAsync(employeeId); await cache.RemoveByPrefixAsync("hr:"); return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg }); }
}

public record DashDto(int Headcount, int OnLeave, int PendingLeaves, decimal PayrollMonth, List<ByDeptDto> ByDept);
public record ByDeptDto(string Dept, int Count);

public class DeptReq { public string Name { get; set; } = ""; public string? Code { get; set; } }
public class EmpReq
{
    public string FullName { get; set; } = ""; public string? Code { get; set; } public string? Position { get; set; }
    public int? DepartmentId { get; set; } public string? Phone { get; set; } public string? Email { get; set; }
    public decimal BaseSalary { get; set; } public int AnnualLeaveDays { get; set; } public DateTime JoinDate { get; set; }
}
public class EmpUpdateReq
{
    public string? FullName { get; set; } public string? Position { get; set; }
    public int? DepartmentId { get; set; } public string? Phone { get; set; } public string? Email { get; set; }
    public decimal? BaseSalary { get; set; } public int? AnnualLeaveDays { get; set; } public int? Status { get; set; }
}
public class LeaveReq { public int EmployeeId { get; set; } public int Type { get; set; } public DateTime FromDate { get; set; } public DateTime ToDate { get; set; } public string? Reason { get; set; } }
public class ApproveReq { public bool Approve { get; set; } }
public class PayrollReq { public string? Period { get; set; } }
