using Microsoft.EntityFrameworkCore;
using MiniHR.Data;
using MiniHR.Models;

namespace MiniHR.Services;

public record HrDash(int Headcount, int OnLeave, int PendingLeaves, decimal PayrollMonth, List<(string Dept, int Count, string Code)> ByDept, int PendingOvertimes = 0, decimal CurrentMonthCommission = 0m);

public record DeptTreeNodeDto(
    int Id, string Code, string Name, int? ParentDepartmentId, int? ManagerEmployeeId,
    string? ManagerName, string? CostCenterCode, int BudgetHeadcount,
    int Headcount, decimal PayrollCost, List<DeptTreeNodeDto> Children
);

public record OvertimeCapInfo(decimal MonthHours, decimal YtdHours, decimal MonthlyCap, decimal YtdCap, bool ExceedsMonthlyCap, bool ExceedsYtdCap);

public record CommissionSlabStep(string Label, decimal RevenueSlice, decimal RatePct, decimal Amount);

public record CommissionSimResult(
    CommissionMode Mode, decimal NetRevenue, decimal AttainmentPct, decimal AppliedRatePct,
    decimal ComebackPenalty, decimal CalculatedAmount, decimal FinalAmount, List<CommissionSlabStep> Slabs
);

public record PayrollCostDeptDto(
    int? DeptId, string DeptCode, string DeptName, string CostCenterCode,
    int Headcount, int BudgetHeadcount, decimal BaseProRata, decimal OvertimePay,
    decimal Commission, decimal Allowances, decimal GrossPay, decimal EmployerIns,
    decimal TotalCtc, decimal TotalPit, decimal TotalNet
);

public record OtCeilingWatchDto(
    int EmployeeId, string EmployeeCode, string FullName, string DeptName,
    decimal MonthHours, decimal YtdHours, decimal MonthlyCap, decimal YtdCap, string Status
);

public record CommissionLeaderboardDto(
    int EmployeeId, string EmployeeCode, string FullName, string DeptName,
    CommissionMode Mode, decimal MetricValue, decimal FinalAmount, CommissionStatus Status
);

public record PayrollCostLineDto(
    int EmployeeId, string EmployeeCode, string EmployeeName, string DeptName,
    decimal ContractBaseSalary, decimal PaidDays, decimal StandardDays,
    decimal BaseSalary, decimal OvertimeHours, decimal OvertimePay, decimal ExemptOtAmount,
    decimal CommissionAmount, decimal MealAllowance, decimal TaxableAllowances,
    decimal GrossPay, decimal BhxhEmp, decimal BhytEmp, decimal BhtnEmp,
    decimal PitTax, decimal Deduction, decimal Net,
    decimal BhxhEr, decimal BhytEr, decimal BhtnEr, decimal TradeUnionEr, decimal TotalEmployerCost
);

public record PayrollCostReportDto(
    string Period, bool Closed, int EmployeeCount,
    decimal TotalBaseProRata, decimal TotalOvertimePay, decimal TotalCommission,
    decimal TotalAllowances, decimal TotalGross,
    decimal TotalBhxhEmp, decimal TotalBhytEmp, decimal TotalBhtnEmp, decimal TotalEmpIns,
    decimal TotalPit, decimal TotalNet,
    decimal TotalBhxhEr, decimal TotalBhytEr, decimal TotalBhtnEr, decimal TotalTradeUnionEr, decimal TotalEmployerIns,
    decimal TotalCtc, decimal AvgCostPerHead,
    int PresentCount, int LateCount, int AbsentCount, int LeaveCount,
    List<PayrollCostDeptDto> ByDepartment,
    List<OtCeilingWatchDto> OtCeilingWatch,
    List<CommissionLeaderboardDto> CommissionLeaderboard,
    List<PayrollCostLineDto> Lines
);

public interface IHrService
{
    Task<List<Department>> DepartmentsAsync(string? q = null);
    Task<Dictionary<int, int>> HeadcountByDeptAsync();
    Task<int> CreateDepartmentAsync(Department d);
    Task<(bool ok, string msg, Department? dept)> UpdateDepartmentAsync(int id, string code, string name, int? parentDepartmentId, int? managerEmployeeId, string? costCenterCode, int budgetHeadcount);
    Task<(bool ok, string msg)> DeleteDepartmentAsync(int id);
    Task<List<DeptTreeNodeDto>> DepartmentTreeAsync();

    Task<List<Employee>> EmployeesAsync(string? q, int? deptId, bool includeDeleted = false);
    Task<Employee?> GetEmployeeAsync(int id);
    Task<int> CreateEmployeeAsync(Employee e);
    Task<Employee?> UpdateEmployeeAsync(int id, string? fullName, string? position, int? departmentId, string? phone, string? email, decimal? baseSalary, int? annualLeaveDays, EmpStatus? status);
    Task<Employee?> UpdateEmployeeFullAsync(int id, string? fullName, string? position, int? departmentId, string? phone, string? email, decimal? baseSalary, decimal? insuranceSalary, int? wageRegion, int? dependentsCount, decimal? mealAllowance, decimal? transportAllowance, decimal? phoneAllowance, decimal? responsibilityAllowance, string? bankName, string? bankAccountNo, string? taxCode, string? socialInsNo, int? annualLeaveDays, EmpStatus? status);
    Task<(bool ok, bool archived, string msg)> DeleteOrArchiveEmployeeAsync(int id);

    Task<List<LeaveRequest>> LeavesAsync(LeaveStatus? status);
    Task<int> FileLeaveAsync(LeaveRequest l);
    Task<(bool ok, string msg)> ApproveLeaveAsync(int id, bool approve, int? level = null, string? approverName = null, string? note = null);
    Task<(bool ok, string msg)> CancelLeaveAsync(int id, string? reason = null);
    Task<(bool ok, string msg)> UpdateLeaveAsync(int id, LeaveType type, DateTime fromDate, DateTime toDate, LeaveSession session, string? reason);
    Task<(bool ok, string msg)> DeleteLeaveAsync(int id);

    Task<List<OvertimeRequest>> OvertimesAsync(OvertimeStatus? status = null, string? period = null, int? employeeId = null);
    Task<(bool ok, string msg, int id, OvertimeCapInfo? caps)> CreateOvertimeAsync(OvertimeRequest req, bool submitImmediately = true);
    Task<(bool ok, string msg)> UpdateOvertimeAsync(int id, DateTime workDate, decimal hours, OtType otType, string? reason);
    Task<(bool ok, string msg)> SubmitOvertimeAsync(int id);
    Task<(bool ok, string msg)> ApproveOvertimeAsync(int id, bool approve, int? level = null, string? approverName = null, string? note = null);
    Task<(bool ok, string msg)> CancelOvertimeAsync(int id, string? reason = null);
    Task<(bool ok, string msg)> DeleteOvertimeAsync(int id);
    Task<OvertimeCapInfo> GetOvertimeCapsAsync(int employeeId, DateTime workDate);

    Task<List<CommissionPolicy>> CommissionPoliciesAsync();
    Task<int> SaveCommissionPolicyAsync(CommissionPolicy policy);
    Task<List<CommissionRecord>> CommissionsAsync(string? period = null, CommissionMode? mode = null, CommissionStatus? status = null, string? q = null);
    Task<(bool ok, string msg, int id, CommissionRecord? record)> CreateCommissionAsync(int employeeId, string period, CommissionMode mode, int? policyId, decimal grossOrHours, decimal returnsOrRate, decimal targetOrQuality, int comebacks, decimal adjustment, string? note);
    Task<(bool ok, string msg, CommissionRecord? record)> UpdateCommissionAsync(int id, decimal grossOrHours, decimal returnsOrRate, decimal targetOrQuality, int comebacks, decimal adjustment, string? note);
    Task<(bool ok, string msg)> ApproveCommissionAsync(int id, bool approve, string? approverName = null, string? note = null);
    Task<(bool ok, string msg)> DeleteCommissionAsync(int id);

    Task<List<PayrollRun>> PayrollsAsync();
    Task<PayrollRun?> GetPayrollAsync(int id);
    Task<(bool ok, string msg, int id)> RunPayrollAsync(string period);
    Task ClosePayrollAsync(int id);
    Task<(bool ok, string msg)> ReopenPayrollAsync(int id, string reason);

    Task<HrDash> DashboardAsync();
    Task<List<Attendance>> AttendancesAsync(string? period);
    Task<(bool ok, string msg)> CheckInAsync(int employeeId);
    Task<(bool ok, string msg)> CheckOutAsync(int employeeId);
    Task<(int present, int late, int absent)> AttendanceSummaryAsync(string period);
    Task<PayrollCostReportDto> GetPayrollCostReportAsync(string? period = null);
}

public class HrService(AppDbContext db, ITenantContext tenant) : IHrService
{
    public HrService(AppDbContext db) : this(db, new TenantContext()) { }

    // ── Departments & Org Chart ──
    public async Task<List<Department>> DepartmentsAsync(string? q = null)
    {
        var query = db.Departments.AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(d => EF.Functions.Like(d.Name, pat) || EF.Functions.Like(d.Code, pat) || (d.CostCenterCode != null && EF.Functions.Like(d.CostCenterCode, pat)));
        }
        return await query.OrderBy(d => d.Name).ToListAsync();
    }

    public async Task<Dictionary<int, int>> HeadcountByDeptAsync() =>
        await db.Employees.Where(e => !e.IsDeleted && e.DepartmentId != null && e.Status == EmpStatus.Active)
            .GroupBy(e => e.DepartmentId!.Value).Select(g => new { g.Key, C = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.C);

    public async Task<int> CreateDepartmentAsync(Department d)
    {
        if (string.IsNullOrWhiteSpace(d.Code)) d.Code = await NextDeptCodeAsync();
        else d.Code = d.Code.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(d.CostCenterCode)) d.CostCenterCode = $"CC-{d.Code}";
        db.Departments.Add(d);
        await db.SaveChangesAsync();
        return d.Id;
    }

    public async Task<(bool ok, string msg, Department? dept)> UpdateDepartmentAsync(
        int id, string code, string name, int? parentDepartmentId, int? managerEmployeeId, string? costCenterCode, int budgetHeadcount)
    {
        var d = await db.Departments.FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return (false, "Không tìm thấy phòng ban.", null);
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên phòng ban.", null);

        var normCode = string.IsNullOrWhiteSpace(code) ? d.Code : code.Trim().ToUpperInvariant();
        if (!string.Equals(normCode, d.Code, StringComparison.OrdinalIgnoreCase) &&
            await db.Departments.AnyAsync(x => x.Id != id && x.Code == normCode))
            return (false, $"Mã phòng ban '{normCode}' đã tồn tại.", null);

        if (parentDepartmentId == id) return (false, "Phòng ban không thể trực thuộc chính nó.", null);
        if (parentDepartmentId.HasValue)
        {
            var allDepts = await db.Departments.AsNoTracking().ToDictionaryAsync(x => x.Id);
            if (!allDepts.ContainsKey(parentDepartmentId.Value)) return (false, "Phòng ban cha không tồn tại.", null);
            int? cur = parentDepartmentId;
            while (cur.HasValue)
            {
                if (cur.Value == id) return (false, "Không thể tạo vòng lặp cây phòng ban.", null);
                cur = allDepts.TryGetValue(cur.Value, out var node) ? node.ParentDepartmentId : null;
            }
        }

        d.Code = normCode;
        d.Name = name.Trim();
        d.ParentDepartmentId = parentDepartmentId;
        d.ManagerEmployeeId = managerEmployeeId;
        d.CostCenterCode = string.IsNullOrWhiteSpace(costCenterCode) ? $"CC-{normCode}" : costCenterCode.Trim();
        d.BudgetHeadcount = Math.Max(0, budgetHeadcount);
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật phòng ban.", d);
    }

    public async Task<(bool ok, string msg)> DeleteDepartmentAsync(int id)
    {
        var d = await db.Departments.FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return (false, "Không tìm thấy phòng ban.");
        if (await db.Employees.AnyAsync(e => !e.IsDeleted && e.DepartmentId == id))
            return (false, "Không thể xóa phòng ban đang có nhân viên trực thuộc.");
        if (await db.Departments.AnyAsync(x => x.ParentDepartmentId == id))
            return (false, "Không thể xóa phòng ban đang có phòng ban con.");
        db.Departments.Remove(d);
        await db.SaveChangesAsync();
        return (true, "Đã xóa phòng ban.");
    }

    public async Task<List<DeptTreeNodeDto>> DepartmentTreeAsync()
    {
        var depts = await db.Departments.AsNoTracking().OrderBy(d => d.Code).ToListAsync();
        var emps = await db.Employees.AsNoTracking().Where(e => !e.IsDeleted).ToListAsync();
        var latestRun = await db.PayrollRuns.AsNoTracking().Include(r => r.Lines).OrderByDescending(r => r.Period).FirstOrDefaultAsync();
        var costByEmp = latestRun?.Lines.ToDictionary(l => l.EmployeeId, l => l.TotalEmployerCost > 0 ? l.TotalEmployerCost : l.GrossPay > 0 ? l.GrossPay : l.BaseSalary + l.Allowance)
            ?? new Dictionary<int, decimal>();

        var empById = emps.ToDictionary(e => e.Id);
        var activeByDept = emps.Where(e => e.Status == EmpStatus.Active && e.DepartmentId.HasValue)
            .GroupBy(e => e.DepartmentId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        var nodeMap = depts.ToDictionary(d => d.Id, d =>
        {
            activeByDept.TryGetValue(d.Id, out var deptEmps);
            deptEmps ??= [];
            decimal cost = deptEmps.Sum(e => costByEmp.TryGetValue(e.Id, out var c) ? c : e.BaseSalary);
            string? mgrName = d.ManagerEmployeeId.HasValue && empById.TryGetValue(d.ManagerEmployeeId.Value, out var mgr) ? mgr.FullName : null;
            return new DeptTreeNodeDto(d.Id, d.Code, d.Name, d.ParentDepartmentId, d.ManagerEmployeeId, mgrName, d.CostCenterCode, d.BudgetHeadcount, deptEmps.Count, Math.Round(cost, 0), []);
        });

        var roots = new List<DeptTreeNodeDto>();
        foreach (var d in depts)
        {
            var node = nodeMap[d.Id];
            if (d.ParentDepartmentId.HasValue && nodeMap.TryGetValue(d.ParentDepartmentId.Value, out var parent))
                parent.Children.Add(node);
            else
                roots.Add(node);
        }
        return roots;
    }

    // ── Employees ──
    public async Task<List<Employee>> EmployeesAsync(string? q, int? deptId, bool includeDeleted = false)
    {
        var query = db.Employees.Include(e => e.Department).AsQueryable();
        if (!includeDeleted) query = query.Where(e => !e.IsDeleted);
        if (deptId.HasValue) query = query.Where(e => e.DepartmentId == deptId.Value);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(e =>
                EF.Functions.Like(e.FullName, pat) ||
                EF.Functions.Like(e.Code, pat) ||
                (e.Phone != null && EF.Functions.Like(e.Phone, pat)) ||
                (e.Email != null && EF.Functions.Like(e.Email, pat)));
        }
        return await query.OrderBy(e => e.Code).ToListAsync();
    }

    public Task<Employee?> GetEmployeeAsync(int id) =>
        db.Employees.Include(e => e.Department).Include(e => e.Leaves).FirstOrDefaultAsync(e => e.Id == id);

    public async Task<int> CreateEmployeeAsync(Employee e)
    {
        if (string.IsNullOrWhiteSpace(e.Code)) e.Code = await NextEmpCodeAsync();
        else e.Code = e.Code.Trim().ToUpperInvariant();
        if (e.InsuranceSalary <= 0m) e.InsuranceSalary = e.BaseSalary;
        if (e.WageRegion is < 1 or > 4) e.WageRegion = 1;
        if (e.AnnualLeaveDays <= 0) e.AnnualLeaveDays = 12;
        if (e.LeaveBalanceDays <= 0m) e.LeaveBalanceDays = e.AnnualLeaveDays;
        db.Employees.Add(e);
        await db.SaveChangesAsync();
        return e.Id;
    }

    public Task<Employee?> UpdateEmployeeAsync(int id, string? fullName, string? position, int? departmentId, string? phone, string? email, decimal? baseSalary, int? annualLeaveDays, EmpStatus? status)
        => UpdateEmployeeFullAsync(id, fullName, position, departmentId, phone, email, baseSalary, null, null, null, null, null, null, null, null, null, null, null, annualLeaveDays, status);

    public async Task<Employee?> UpdateEmployeeFullAsync(
        int id, string? fullName, string? position, int? departmentId, string? phone, string? email,
        decimal? baseSalary, decimal? insuranceSalary, int? wageRegion, int? dependentsCount,
        decimal? mealAllowance, decimal? transportAllowance, decimal? phoneAllowance, decimal? responsibilityAllowance,
        string? bankName, string? bankAccountNo, string? taxCode, string? socialInsNo,
        int? annualLeaveDays, EmpStatus? status)
    {
        var e = await db.Employees.Include(x => x.Department).FirstOrDefaultAsync(x => x.Id == id);
        if (e == null) return null;
        if (!string.IsNullOrWhiteSpace(fullName)) e.FullName = fullName.Trim();
        if (position != null) e.Position = string.IsNullOrWhiteSpace(position) ? null : position.Trim();
        if (departmentId.HasValue) e.DepartmentId = departmentId.Value > 0 ? departmentId.Value : null;
        if (phone != null) e.Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        if (email != null) e.Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        if (baseSalary.HasValue && baseSalary.Value >= 0) e.BaseSalary = baseSalary.Value;
        if (insuranceSalary.HasValue && insuranceSalary.Value >= 0) e.InsuranceSalary = insuranceSalary.Value;
        if (wageRegion.HasValue && wageRegion.Value is >= 1 and <= 4) e.WageRegion = wageRegion.Value;
        if (dependentsCount.HasValue && dependentsCount.Value >= 0) e.DependentsCount = dependentsCount.Value;
        if (mealAllowance.HasValue && mealAllowance.Value >= 0) e.MealAllowance = mealAllowance.Value;
        if (transportAllowance.HasValue && transportAllowance.Value >= 0) e.TransportAllowance = transportAllowance.Value;
        if (phoneAllowance.HasValue && phoneAllowance.Value >= 0) e.PhoneAllowance = phoneAllowance.Value;
        if (responsibilityAllowance.HasValue && responsibilityAllowance.Value >= 0) e.ResponsibilityAllowance = responsibilityAllowance.Value;
        if (bankName != null) e.BankName = string.IsNullOrWhiteSpace(bankName) ? null : bankName.Trim();
        if (bankAccountNo != null) e.BankAccountNo = string.IsNullOrWhiteSpace(bankAccountNo) ? null : bankAccountNo.Trim();
        if (taxCode != null) e.TaxCode = string.IsNullOrWhiteSpace(taxCode) ? null : taxCode.Trim();
        if (socialInsNo != null) e.SocialInsNo = string.IsNullOrWhiteSpace(socialInsNo) ? null : socialInsNo.Trim();
        if (annualLeaveDays.HasValue && annualLeaveDays.Value >= 0)
        {
            e.AnnualLeaveDays = annualLeaveDays.Value;
            e.LeaveBalanceDays = annualLeaveDays.Value;
        }
        if (status.HasValue) e.Status = status.Value;
        await db.SaveChangesAsync();
        return e;
    }

    public async Task<(bool ok, bool archived, string msg)> DeleteOrArchiveEmployeeAsync(int id)
    {
        var e = await db.Employees.FirstOrDefaultAsync(x => x.Id == id);
        if (e == null) return (false, false, "Không tìm thấy nhân viên.");

        bool hasHistory = await db.Leaves.AnyAsync(l => l.EmployeeId == id)
            || await db.Attendances.AnyAsync(a => a.EmployeeId == id)
            || await db.PayrollLines.AnyAsync(p => p.EmployeeId == id)
            || await db.OvertimeRequests.AnyAsync(o => o.EmployeeId == id)
            || await db.CommissionRecords.AnyAsync(c => c.EmployeeId == id);

        if (hasHistory)
        {
            e.IsDeleted = true;
            e.Status = EmpStatus.Resigned;
            await db.SaveChangesAsync();
            return (true, true, $"Đã lưu trữ (ngừng hoạt động) nhân viên {e.Code} do đã phát sinh dữ liệu công/lương.");
        }

        var managedDepts = await db.Departments.Where(d => d.ManagerEmployeeId == id).ToListAsync();
        foreach (var md in managedDepts) md.ManagerEmployeeId = null;
        db.Employees.Remove(e);
        await db.SaveChangesAsync();
        return (true, false, $"Đã xóa hoàn toàn nhân viên {e.Code}.");
    }

    // ── Leaves (0.5 day, weekend exclusion, overlap guard, L1->L2, cancel/revoke) ──
    public async Task<List<LeaveRequest>> LeavesAsync(LeaveStatus? status)
    {
        var q = db.Leaves.Include(l => l.Employee).AsQueryable();
        if (status.HasValue) q = q.Where(l => l.Status == status.Value);
        var list = await q.ToListAsync();
        foreach (var l in list)
        {
            if (l.EffectiveDays <= 0m) l.EffectiveDays = LeaveRequest.ComputeWorkingDays(l.FromDate, l.ToDate, l.Session);
        }
        return list.OrderByDescending(l => l.CreatedAt).ToList();
    }

    public async Task<int> FileLeaveAsync(LeaveRequest l)
    {
        var from = l.FromDate.Date;
        var to = l.ToDate.Date;
        if (to < from) throw new InvalidOperationException("Ngày kết thúc phải sau ngày bắt đầu.");
        if (l.Session != LeaveSession.FullDay && to != from)
            throw new InvalidOperationException("Nghỉ nửa ngày (Sáng/Chiều) chỉ áp dụng trong cùng một ngày.");

        var emp = await db.Employees.FirstOrDefaultAsync(x => x.Id == l.EmployeeId);
        if (emp == null) throw new InvalidOperationException("Không tìm thấy nhân viên.");

        var activeLeaves = await db.Leaves
            .Where(x => x.EmployeeId == l.EmployeeId && (x.Status == LeaveStatus.Pending || x.Status == LeaveStatus.PendingL2 || x.Status == LeaveStatus.Approved))
            .ToListAsync();

        foreach (var ex in activeLeaves)
        {
            if (ex.FromDate.Date <= to && ex.ToDate.Date >= from)
            {
                bool sameSingleDayDistinctHalves = from == to && ex.FromDate.Date == ex.ToDate.Date
                    && l.Session != LeaveSession.FullDay && ex.Session != LeaveSession.FullDay && l.Session != ex.Session;
                if (!sameSingleDayDistinctHalves)
                    throw new InvalidOperationException($"Khoảng ngày {from:dd/MM/yyyy}–{to:dd/MM/yyyy} bị trùng với đơn #{ex.Id} đang chờ hoặc đã duyệt.");
            }
        }

        decimal effDays = LeaveRequest.ComputeWorkingDays(from, to, l.Session);
        l.EffectiveDays = effDays;

        if (l.Type == LeaveType.Annual && effDays > emp.LeaveBalanceDays)
            throw new InvalidOperationException($"Số phép năm còn lại ({emp.LeaveBalanceDays:0.#} ngày) không đủ cho {effDays:0.#} ngày làm việc.");

        db.Leaves.Add(l);
        await db.SaveChangesAsync();
        return l.Id;
    }

    public async Task<(bool ok, string msg)> ApproveLeaveAsync(int id, bool approve, int? level = null, string? approverName = null, string? note = null)
    {
        var l = await db.Leaves.Include(x => x.Employee).FirstOrDefaultAsync(x => x.Id == id);
        if (l == null) return (false, "Không tìm thấy đơn.");
        if (l.Status is not (LeaveStatus.Pending or LeaveStatus.PendingL2))
            return (false, "Đơn đã xử lý.");

        if (l.EffectiveDays <= 0m)
            l.EffectiveDays = LeaveRequest.ComputeWorkingDays(l.FromDate, l.ToDate, l.Session);

        if (!approve)
        {
            l.Status = LeaveStatus.Rejected;
            l.RejectReason = string.IsNullOrWhiteSpace(note) ? "Từ chối đơn nghỉ phép" : note.Trim();
            if (l.Status == LeaveStatus.Pending) { l.ApproverL1 = approverName ?? "Quản lý C1"; l.ApprovedL1At = VnTime.Now; }
            else { l.ApproverL2 = approverName ?? "HR / Giám đốc"; l.ApprovedL2At = VnTime.Now; }
            await db.SaveChangesAsync();
            return (true, "Đã từ chối đơn nghỉ phép.");
        }

        bool needsL2 = l.EffectiveDays > 3m || l.Type is LeaveType.Unpaid or LeaveType.Maternity;
        if (l.Status == LeaveStatus.Pending && level == 1 && needsL2)
        {
            l.Status = LeaveStatus.PendingL2;
            l.ApproverL1 = approverName ?? "Quản lý C1";
            l.ApprovedL1At = VnTime.Now;
            await db.SaveChangesAsync();
            return (true, "Đã duyệt Cấp 1 — chuyển HR/Giám đốc duyệt Cấp 2.");
        }

        if (l.Status == LeaveStatus.Pending)
        {
            l.ApproverL1 = approverName ?? "Quản lý C1";
            l.ApprovedL1At = VnTime.Now;
            if (level == 2 || !needsL2 || level == null)
            {
                l.ApproverL2 = approverName ?? "HR / Giám đốc";
                l.ApprovedL2At = VnTime.Now;
            }
        }
        else // PendingL2
        {
            l.ApproverL2 = approverName ?? "HR / Giám đốc";
            l.ApprovedL2At = VnTime.Now;
        }

        l.Status = LeaveStatus.Approved;
        if (l.Type == LeaveType.Annual)
        {
            decimal deduct = l.EffectiveDays > 0m ? l.EffectiveDays : l.Days;
            if (l.Employee.LeaveBalanceDays <= 0m && l.Employee.AnnualLeaveDays > 0)
                l.Employee.LeaveBalanceDays = l.Employee.AnnualLeaveDays;
            l.Employee.LeaveBalanceDays = Math.Max(0m, l.Employee.LeaveBalanceDays - deduct);
            l.Employee.AnnualLeaveDays = Math.Max(0, (int)Math.Floor(l.Employee.LeaveBalanceDays));
        }
        await db.SaveChangesAsync();
        return (true, "Đã duyệt nghỉ phép.");
    }

    public async Task<(bool ok, string msg)> CancelLeaveAsync(int id, string? reason = null)
    {
        var l = await db.Leaves.Include(x => x.Employee).FirstOrDefaultAsync(x => x.Id == id);
        if (l == null) return (false, "Không tìm thấy đơn.");
        if (l.Status is LeaveStatus.Rejected or LeaveStatus.Cancelled)
            return (false, "Đơn đã bị từ chối hoặc đã hủy trước đó.");

        bool wasApproved = l.Status == LeaveStatus.Approved;
        if (wasApproved && l.Type == LeaveType.Annual)
        {
            decimal restore = l.EffectiveDays > 0m ? l.EffectiveDays : LeaveRequest.ComputeWorkingDays(l.FromDate, l.ToDate, l.Session);
            if (restore <= 0m) restore = l.Days;
            l.Employee.LeaveBalanceDays += restore;
            l.Employee.AnnualLeaveDays = (int)Math.Floor(l.Employee.LeaveBalanceDays);
        }

        l.Status = LeaveStatus.Cancelled;
        l.CancelledAt = VnTime.Now;
        if (!string.IsNullOrWhiteSpace(reason)) l.RejectReason = reason.Trim();
        await db.SaveChangesAsync();
        return (true, wasApproved ? "Đã thu hồi đơn và hoàn trả ngày phép vào quỹ." : "Đã hủy đơn nghỉ phép.");
    }

    public async Task<(bool ok, string msg)> UpdateLeaveAsync(int id, LeaveType type, DateTime fromDate, DateTime toDate, LeaveSession session, string? reason)
    {
        var l = await db.Leaves.Include(x => x.Employee).FirstOrDefaultAsync(x => x.Id == id);
        if (l == null) return (false, "Không tìm thấy đơn.");
        if (l.Status != LeaveStatus.Pending) return (false, "Chỉ được sửa đơn đang ở trạng thái Chờ duyệt C1.");
        if (toDate.Date < fromDate.Date) return (false, "Ngày kết thúc phải sau ngày bắt đầu.");
        if (session != LeaveSession.FullDay && toDate.Date != fromDate.Date)
            return (false, "Nghỉ nửa ngày chỉ áp dụng trong cùng một ngày.");

        decimal eff = LeaveRequest.ComputeWorkingDays(fromDate, toDate, session);
        if (type == LeaveType.Annual && eff > l.Employee.LeaveBalanceDays)
            return (false, $"Quỹ phép còn {l.Employee.LeaveBalanceDays:0.#} ngày, không đủ {eff:0.#} ngày.");

        l.Type = type;
        l.FromDate = fromDate.Date;
        l.ToDate = toDate.Date;
        l.Session = session;
        l.EffectiveDays = eff;
        l.Reason = reason;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật đơn nghỉ phép.");
    }

    public async Task<(bool ok, string msg)> DeleteLeaveAsync(int id)
    {
        var l = await db.Leaves.FirstOrDefaultAsync(x => x.Id == id);
        if (l == null) return (false, "Không tìm thấy đơn.");
        if (l.Status == LeaveStatus.Approved) return (false, "Đơn đã duyệt cần thực hiện Thu hồi/Hủy để hoàn phép.");
        db.Leaves.Remove(l);
        await db.SaveChangesAsync();
        return (true, "Đã xóa đơn nghỉ phép.");
    }

    // ── Overtime Multi-Level Workflow & Caps ──
    public async Task<List<OvertimeRequest>> OvertimesAsync(OvertimeStatus? status = null, string? period = null, int? employeeId = null)
    {
        var q = db.OvertimeRequests.Include(o => o.Employee).AsQueryable();
        if (status.HasValue) q = q.Where(o => o.Status == status.Value);
        if (employeeId.HasValue) q = q.Where(o => o.EmployeeId == employeeId.Value);
        if (!string.IsNullOrWhiteSpace(period) && DateTime.TryParseExact(period + "-01", "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var m))
            q = q.Where(o => o.WorkDate >= m && o.WorkDate < m.AddMonths(1));
        return (await q.ToListAsync()).OrderByDescending(o => o.WorkDate).ThenByDescending(o => o.Id).ToList();
    }

    public async Task<OvertimeCapInfo> GetOvertimeCapsAsync(int employeeId, DateTime workDate)
    {
        var mStart = new DateTime(workDate.Year, workDate.Month, 1);
        var mEnd = mStart.AddMonths(1);
        var yStart = new DateTime(workDate.Year, 1, 1);
        var yEnd = yStart.AddYears(1);

        var items = await db.OvertimeRequests
            .Where(o => o.EmployeeId == employeeId && o.WorkDate >= yStart && o.WorkDate < yEnd
                && (o.Status == OvertimeStatus.Approved || o.Status == OvertimeStatus.PendingL1 || o.Status == OvertimeStatus.PendingL2))
            .ToListAsync();

        decimal monthHours = items.Where(o => o.WorkDate >= mStart && o.WorkDate < mEnd).Sum(o => o.Hours);
        decimal ytdHours = items.Sum(o => o.Hours);
        return new OvertimeCapInfo(monthHours, ytdHours, 40m, 200m, monthHours > 40m, ytdHours > 200m);
    }

    public async Task<(bool ok, string msg, int id, OvertimeCapInfo? caps)> CreateOvertimeAsync(OvertimeRequest req, bool submitImmediately = true)
    {
        if (req.Hours <= 0m || req.Hours > 24m) return (false, "Số giờ OT phải từ 0.5 đến 24 giờ.", 0, null);
        var emp = await db.Employees.FirstOrDefaultAsync(e => e.Id == req.EmployeeId && !e.IsDeleted);
        if (emp == null) return (false, "Không tìm thấy nhân viên.", 0, null);

        req.Multiplier = req.OtType switch
        {
            OtType.Weekend200 => 2.0m,
            OtType.Holiday300 => 3.0m,
            _ => 1.5m
        };
        req.WorkDate = req.WorkDate == default ? VnTime.Today : req.WorkDate.Date;
        req.Status = submitImmediately ? OvertimeStatus.PendingL1 : OvertimeStatus.Draft;
        req.CreatedAt = VnTime.Now;

        var preCaps = await GetOvertimeCapsAsync(req.EmployeeId, req.WorkDate);
        db.OvertimeRequests.Add(req);
        await db.SaveChangesAsync();

        var afterCaps = new OvertimeCapInfo(
            preCaps.MonthHours + req.Hours,
            preCaps.YtdHours + req.Hours,
            40m, 200m,
            preCaps.MonthHours + req.Hours > 40m,
            preCaps.YtdHours + req.Hours > 200m);

        string msg = afterCaps.ExceedsMonthlyCap || afterCaps.ExceedsYtdCap
            ? $"Đã ghi nhận đơn OT (Cảnh báo vượt trần: {afterCaps.MonthHours:0.#}/40h tháng, {afterCaps.YtdHours:0.#}/200h năm)."
            : "Đã tạo đơn đăng ký làm thêm giờ (OT).";
        return (true, msg, req.Id, afterCaps);
    }

    public async Task<(bool ok, string msg)> UpdateOvertimeAsync(int id, DateTime workDate, decimal hours, OtType otType, string? reason)
    {
        var o = await db.OvertimeRequests.FirstOrDefaultAsync(x => x.Id == id);
        if (o == null) return (false, "Không tìm thấy đơn OT.");
        if (o.Status is not (OvertimeStatus.Draft or OvertimeStatus.PendingL1))
            return (false, "Chỉ được chỉnh sửa đơn OT ở trạng thái Nháp hoặc Chờ duyệt C1.");
        if (hours <= 0m || hours > 24m) return (false, "Số giờ OT không hợp lệ.");

        o.WorkDate = workDate.Date;
        o.Hours = hours;
        o.OtType = otType;
        o.Multiplier = otType switch { OtType.Weekend200 => 2.0m, OtType.Holiday300 => 3.0m, _ => 1.5m };
        o.Reason = reason;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật đơn OT.");
    }

    public async Task<(bool ok, string msg)> SubmitOvertimeAsync(int id)
    {
        var o = await db.OvertimeRequests.FirstOrDefaultAsync(x => x.Id == id);
        if (o == null) return (false, "Không tìm thấy đơn OT.");
        if (o.Status != OvertimeStatus.Draft) return (false, "Chỉ gửi duyệt được đơn ở trạng thái Nháp.");
        o.Status = OvertimeStatus.PendingL1;
        await db.SaveChangesAsync();
        return (true, "Đã gửi duyệt Cấp 1.");
    }

    public async Task<(bool ok, string msg)> ApproveOvertimeAsync(int id, bool approve, int? level = null, string? approverName = null, string? note = null)
    {
        var o = await db.OvertimeRequests.FirstOrDefaultAsync(x => x.Id == id);
        if (o == null) return (false, "Không tìm thấy đơn OT.");
        if (o.Status is not (OvertimeStatus.PendingL1 or OvertimeStatus.PendingL2))
            return (false, "Đơn OT không ở trạng thái chờ duyệt.");

        if (!approve)
        {
            o.Status = OvertimeStatus.Rejected;
            o.RejectReason = string.IsNullOrWhiteSpace(note) ? "Từ chối đơn OT" : note.Trim();
            if (o.Status == OvertimeStatus.PendingL1) { o.ApproverL1 = approverName ?? "Quản lý C1"; o.ApprovedL1At = VnTime.Now; }
            else { o.ApproverL2 = approverName ?? "HR / Giám đốc"; o.ApprovedL2At = VnTime.Now; }
            await db.SaveChangesAsync();
            return (true, "Đã từ chối đơn OT.");
        }

        if (o.Status == OvertimeStatus.PendingL1)
        {
            o.ApproverL1 = approverName ?? "Quản lý C1";
            o.ApprovedL1At = VnTime.Now;
            if (level == 2)
            {
                o.ApproverL2 = approverName ?? "HR / Giám đốc";
                o.ApprovedL2At = VnTime.Now;
                o.Status = OvertimeStatus.Approved;
            }
            else
            {
                o.Status = OvertimeStatus.PendingL2;
            }
            await db.SaveChangesAsync();
            return (true, o.Status == OvertimeStatus.Approved ? "Đã duyệt hoàn tất đơn OT." : "Đã duyệt Cấp 1 — chuyển HR/Giám đốc duyệt Cấp 2.");
        }

        o.ApproverL2 = approverName ?? "HR / Giám đốc";
        o.ApprovedL2At = VnTime.Now;
        o.Status = OvertimeStatus.Approved;
        await db.SaveChangesAsync();
        return (true, "Đã duyệt Cấp 2 — đơn OT sẽ tự động cộng vào kỳ tính lương.");
    }

    public async Task<(bool ok, string msg)> CancelOvertimeAsync(int id, string? reason = null)
    {
        var o = await db.OvertimeRequests.FirstOrDefaultAsync(x => x.Id == id);
        if (o == null) return (false, "Không tìm thấy đơn OT.");
        if (o.Status is OvertimeStatus.Rejected or OvertimeStatus.Cancelled) return (false, "Đơn đã bị hủy hoặc từ chối.");
        o.Status = OvertimeStatus.Cancelled;
        if (!string.IsNullOrWhiteSpace(reason)) o.RejectReason = reason.Trim();
        await db.SaveChangesAsync();
        return (true, "Đã hủy đơn OT.");
    }

    public async Task<(bool ok, string msg)> DeleteOvertimeAsync(int id)
    {
        var o = await db.OvertimeRequests.FirstOrDefaultAsync(x => x.Id == id);
        if (o == null) return (false, "Không tìm thấy đơn OT.");
        if (o.Status == OvertimeStatus.Approved) return (false, "Không xóa đơn OT đã duyệt; hãy Hủy nếu cần.");
        db.OvertimeRequests.Remove(o);
        await db.SaveChangesAsync();
        return (true, "Đã xóa đơn OT.");
    }

    // ── Commission Policies & Calculator ──
    public Task<List<CommissionPolicy>> CommissionPoliciesAsync() =>
        db.CommissionPolicies.OrderBy(p => p.Mode).ThenBy(p => p.Code).ToListAsync();

    public async Task<int> SaveCommissionPolicyAsync(CommissionPolicy policy)
    {
        if (policy.Id == 0)
        {
            if (string.IsNullOrWhiteSpace(policy.Code)) policy.Code = $"POL-{await db.CommissionPolicies.CountAsync() + 1:D2}";
            db.CommissionPolicies.Add(policy);
        }
        else
        {
            var ex = await db.CommissionPolicies.FirstOrDefaultAsync(x => x.Id == policy.Id)
                ?? throw new KeyNotFoundException("Không tìm thấy chính sách hoa hồng.");
            ex.Name = policy.Name;
            ex.Mode = policy.Mode;
            ex.Tier1ThresholdPct = policy.Tier1ThresholdPct;
            ex.Tier1RatePct = policy.Tier1RatePct;
            ex.Tier2ThresholdPct = policy.Tier2ThresholdPct;
            ex.Tier2RatePct = policy.Tier2RatePct;
            ex.Tier3ThresholdPct = policy.Tier3ThresholdPct;
            ex.Tier3RatePct = policy.Tier3RatePct;
            ex.DefaultSkillHourlyRate = policy.DefaultSkillHourlyRate;
            ex.QualityBonusMultiplier = policy.QualityBonusMultiplier;
            ex.ComebackPenaltyPerRo = policy.ComebackPenaltyPerRo;
            ex.IsActive = policy.IsActive;
        }
        await db.SaveChangesAsync();
        return policy.Id;
    }

    public static CommissionSimResult SimulateCommission(
        CommissionMode mode, CommissionPolicy? policy,
        decimal grossSalesOrHours, decimal codReturnsOrHourlyRate,
        decimal salesTargetOrQualityMult, int comebacks, decimal adjustment = 0m)
    {
        var p = policy ?? new CommissionPolicy();
        var slabs = new List<CommissionSlabStep>();

        if (mode == CommissionMode.Sales)
        {
            decimal gross = Math.Max(0m, grossSalesOrHours);
            decimal returns = Math.Max(0m, codReturnsOrHourlyRate);
            decimal netRev = Math.Max(0m, gross - returns);
            decimal target = Math.Max(0m, salesTargetOrQualityMult);
            decimal attainment = target > 0m ? Math.Round(netRev / target * 100m, 2) : 100m;

            decimal total = 0m;
            if (target <= 0m)
            {
                decimal amt = Math.Round(netRev * p.Tier1RatePct / 100m, 0);
                total = amt;
                slabs.Add(new CommissionSlabStep($"Toàn bộ doanh số thuần ({p.Tier1RatePct:0.##}%)", netRev, p.Tier1RatePct, amt));
            }
            else
            {
                decimal cap1 = target * (p.Tier1ThresholdPct / 100m);
                decimal cap2 = target * (p.Tier2ThresholdPct / 100m);
                decimal cap3 = target * (p.Tier3ThresholdPct / 100m);
                decimal baseRate = Math.Max(0.5m, p.Tier1RatePct * 0.5m);

                var bands = new (string Label, decimal Low, decimal High, decimal Rate)[]
                {
                    ($"Bậc 1 (0 – {p.Tier1ThresholdPct:0}% Target)", 0m, cap1, baseRate),
                    ($"Bậc 2 ({p.Tier1ThresholdPct:0}% – {p.Tier2ThresholdPct:0}% Target)", cap1, cap2, p.Tier1RatePct),
                    ($"Bậc 3 ({p.Tier2ThresholdPct:0}% – {p.Tier3ThresholdPct:0}% Target)", cap2, cap3, p.Tier2RatePct),
                    ($"Bậc 4 (Vượt {p.Tier3ThresholdPct:0}% Target)", cap3, decimal.MaxValue, p.Tier3RatePct)
                };

                foreach (var b in bands)
                {
                    if (netRev <= b.Low) break;
                    decimal slice = Math.Min(netRev, b.High) - b.Low;
                    decimal amt = Math.Round(slice * b.Rate / 100m, 0);
                    total += amt;
                    slabs.Add(new CommissionSlabStep(b.Label, Math.Round(slice, 0), b.Rate, amt));
                }
            }
            decimal effRate = netRev > 0m ? Math.Round(total / netRev * 100m, 2) : 0m;
            decimal finalAmt = Math.Max(0m, total + adjustment);
            return new CommissionSimResult(mode, netRev, attainment, effRate, 0m, total, finalAmt, slabs);
        }
        else
        {
            decimal hours = Math.Max(0m, grossSalesOrHours);
            decimal rate = codReturnsOrHourlyRate > 0m ? codReturnsOrHourlyRate : p.DefaultSkillHourlyRate;
            decimal qual = salesTargetOrQualityMult > 0m ? salesTargetOrQualityMult : 1.0m;
            decimal penalty = Math.Max(0, comebacks) * p.ComebackPenaltyPerRo;
            decimal raw = Math.Round(hours * rate * qual, 0);
            decimal calc = Math.Max(0m, raw - penalty);
            decimal finalAmt = Math.Max(0m, calc + adjustment);
            slabs.Add(new CommissionSlabStep($"Giờ công chuẩn ({hours:0.#}h × {rate:N0}đ × HS {qual:0.##})", raw, qual * 100m, raw));
            if (penalty > 0m)
                slabs.Add(new CommissionSlabStep($"Phạt bảo hành quay lại ({comebacks} ca)", penalty, 0m, -penalty));
            return new CommissionSimResult(mode, raw, Math.Round(qual * 100m, 2), qual, penalty, calc, finalAmt, slabs);
        }
    }

    public static CommissionRecord BuildCommissionRecord(
        Guid orgId, int employeeId, CommissionPolicy? policy, string period, CommissionMode mode,
        decimal grossOrHours, decimal returnsOrRate, decimal targetOrQuality, int comebacks, decimal adjustment, string? note)
    {
        var sim = SimulateCommission(mode, policy, grossOrHours, returnsOrRate, targetOrQuality, comebacks, adjustment);
        return new CommissionRecord
        {
            OrgId = orgId,
            EmployeeId = employeeId,
            PolicyId = policy?.Id,
            Period = period,
            Mode = mode,
            GrossSales = mode == CommissionMode.Sales ? Math.Max(0m, grossOrHours) : 0m,
            CodReturns = mode == CommissionMode.Sales ? Math.Max(0m, returnsOrRate) : 0m,
            NetRevenue = mode == CommissionMode.Sales ? sim.NetRevenue : 0m,
            SalesTarget = mode == CommissionMode.Sales ? Math.Max(0m, targetOrQuality) : 0m,
            AttainmentPct = sim.AttainmentPct,
            AppliedRatePct = sim.AppliedRatePct,
            StandardBillableHours = mode == CommissionMode.Technician ? Math.Max(0m, grossOrHours) : 0m,
            SkillHourlyRate = mode == CommissionMode.Technician ? (returnsOrRate > 0 ? returnsOrRate : policy?.DefaultSkillHourlyRate ?? 120_000m) : 0m,
            QualityMultiplier = mode == CommissionMode.Technician ? (targetOrQuality > 0 ? targetOrQuality : 1.0m) : 1.0m,
            ComebackCount = mode == CommissionMode.Technician ? Math.Max(0, comebacks) : 0,
            ComebackPenalty = sim.ComebackPenalty,
            CalculatedAmount = sim.CalculatedAmount,
            AdjustmentAmount = adjustment,
            FinalAmount = sim.FinalAmount,
            Status = CommissionStatus.Pending,
            Note = note
        };
    }

    public async Task<List<CommissionRecord>> CommissionsAsync(string? period = null, CommissionMode? mode = null, CommissionStatus? status = null, string? q = null)
    {
        var query = db.CommissionRecords.Include(c => c.Employee).ThenInclude(e => e.Department).AsQueryable();
        if (!string.IsNullOrWhiteSpace(period)) query = query.Where(c => c.Period == period);
        if (mode.HasValue) query = query.Where(c => c.Mode == mode.Value);
        if (status.HasValue) query = query.Where(c => c.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(c => EF.Functions.Like(c.Employee.FullName, pat) || EF.Functions.Like(c.Employee.Code, pat));
        }
        return (await query.ToListAsync()).OrderByDescending(c => c.Period).ThenByDescending(c => c.FinalAmount).ToList();
    }

    public async Task<(bool ok, string msg, int id, CommissionRecord? record)> CreateCommissionAsync(
        int employeeId, string period, CommissionMode mode, int? policyId,
        decimal grossOrHours, decimal returnsOrRate, decimal targetOrQuality, int comebacks, decimal adjustment, string? note)
    {
        var emp = await db.Employees.FirstOrDefaultAsync(e => e.Id == employeeId && !e.IsDeleted);
        if (emp == null) return (false, "Không tìm thấy nhân viên.", 0, null);
        if (string.IsNullOrWhiteSpace(period)) period = VnTime.CurrentPeriod;

        var policy = policyId.HasValue
            ? await db.CommissionPolicies.FirstOrDefaultAsync(p => p.Id == policyId.Value)
            : await db.CommissionPolicies.FirstOrDefaultAsync(p => p.Mode == mode && p.IsActive);

        var rec = BuildCommissionRecord(tenant.OrgId, employeeId, policy, period, mode, grossOrHours, returnsOrRate, targetOrQuality, comebacks, adjustment, note);
        db.CommissionRecords.Add(rec);
        await db.SaveChangesAsync();
        rec.Employee = emp;
        return (true, "Đã tính và lưu phiếu hoa hồng.", rec.Id, rec);
    }

    public async Task<(bool ok, string msg, CommissionRecord? record)> UpdateCommissionAsync(
        int id, decimal grossOrHours, decimal returnsOrRate, decimal targetOrQuality, int comebacks, decimal adjustment, string? note)
    {
        var rec = await db.CommissionRecords.Include(c => c.Employee).FirstOrDefaultAsync(x => x.Id == id);
        if (rec == null) return (false, "Không tìm thấy phiếu hoa hồng.", null);
        if (rec.Status is CommissionStatus.Approved or CommissionStatus.Paid)
            return (false, "Phiếu hoa hồng đã duyệt không thể sửa trực tiếp.", null);

        var policy = rec.PolicyId.HasValue
            ? await db.CommissionPolicies.FirstOrDefaultAsync(p => p.Id == rec.PolicyId.Value)
            : await db.CommissionPolicies.FirstOrDefaultAsync(p => p.Mode == rec.Mode && p.IsActive);

        var rebuilt = BuildCommissionRecord(rec.OrgId, rec.EmployeeId, policy, rec.Period, rec.Mode, grossOrHours, returnsOrRate, targetOrQuality, comebacks, adjustment, note);
        rec.GrossSales = rebuilt.GrossSales;
        rec.CodReturns = rebuilt.CodReturns;
        rec.NetRevenue = rebuilt.NetRevenue;
        rec.SalesTarget = rebuilt.SalesTarget;
        rec.AttainmentPct = rebuilt.AttainmentPct;
        rec.AppliedRatePct = rebuilt.AppliedRatePct;
        rec.StandardBillableHours = rebuilt.StandardBillableHours;
        rec.SkillHourlyRate = rebuilt.SkillHourlyRate;
        rec.QualityMultiplier = rebuilt.QualityMultiplier;
        rec.ComebackCount = rebuilt.ComebackCount;
        rec.ComebackPenalty = rebuilt.ComebackPenalty;
        rec.CalculatedAmount = rebuilt.CalculatedAmount;
        rec.AdjustmentAmount = rebuilt.AdjustmentAmount;
        rec.FinalAmount = rebuilt.FinalAmount;
        rec.Note = note;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật phiếu hoa hồng.", rec);
    }

    public async Task<(bool ok, string msg)> ApproveCommissionAsync(int id, bool approve, string? approverName = null, string? note = null)
    {
        var rec = await db.CommissionRecords.FirstOrDefaultAsync(x => x.Id == id);
        if (rec == null) return (false, "Không tìm thấy phiếu hoa hồng.");
        if (rec.Status == CommissionStatus.Paid) return (false, "Phiếu hoa hồng đã chi trả.");
        rec.Status = approve ? CommissionStatus.Approved : CommissionStatus.Rejected;
        rec.ApprovedBy = approverName ?? "Kế toán trưởng";
        rec.ApprovedAt = VnTime.Now;
        if (!string.IsNullOrWhiteSpace(note)) rec.Note = note.Trim();
        await db.SaveChangesAsync();
        return (true, approve ? "Đã duyệt hoa hồng — sẵn sàng đưa vào bảng lương." : "Đã từ chối hoa hồng.");
    }

    public async Task<(bool ok, string msg)> DeleteCommissionAsync(int id)
    {
        var rec = await db.CommissionRecords.FirstOrDefaultAsync(x => x.Id == id);
        if (rec == null) return (false, "Không tìm thấy phiếu hoa hồng.");
        if (rec.Status is CommissionStatus.Approved or CommissionStatus.Paid)
            return (false, "Không thể xóa hoa hồng đã duyệt hoặc đã chi trả.");
        db.CommissionRecords.Remove(rec);
        await db.SaveChangesAsync();
        return (true, "Đã xóa phiếu hoa hồng.");
    }

    // ── Payrolls (VN 2024-2026 Engine) ──
    public async Task<List<PayrollRun>> PayrollsAsync() =>
        (await db.PayrollRuns.Include(p => p.Lines).ToListAsync()).OrderByDescending(p => p.Period).ToList();

    public Task<PayrollRun?> GetPayrollAsync(int id) => db.PayrollRuns.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id);

    public async Task<(bool ok, string msg, int id)> RunPayrollAsync(string period)
    {
        if (string.IsNullOrWhiteSpace(period)) return (false, "Cần kỳ (yyyy-MM).", 0);
        if (await db.PayrollRuns.AnyAsync(p => p.Period == period)) return (false, "Kỳ này đã có bảng lương.", 0);
        if (!DateTime.TryParseExact(period + "-01", "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var monthStart))
            return (false, "Kỳ không hợp lệ (yyyy-MM).", 0);
        var monthEnd = monthStart.AddMonths(1);
        var periodLastDay = monthEnd.AddDays(-1);

        var emps = await db.Employees.Where(e => !e.IsDeleted && e.Status != EmpStatus.Resigned).OrderBy(e => e.Code).ToListAsync();

        // Đơn nghỉ không lương / thai sản đã duyệt giao với kỳ [monthStart, periodLastDay]
        var unpaidOrMaternityLeaves = await db.Leaves
            .Where(l => l.Status == LeaveStatus.Approved
                && (l.Type == LeaveType.Unpaid || l.Type == LeaveType.Maternity)
                && l.FromDate <= periodLastDay && l.ToDate >= monthStart)
            .ToListAsync();

        var att = await db.Attendances.Where(a => a.WorkDate >= monthStart && a.WorkDate < monthEnd).ToListAsync();
        var approvedOts = await db.OvertimeRequests
            .Where(o => o.Status == OvertimeStatus.Approved && o.WorkDate >= monthStart && o.WorkDate < monthEnd)
            .ToListAsync();
        var approvedComms = await db.CommissionRecords
            .Where(c => c.Period == period && c.Status == CommissionStatus.Approved)
            .ToListAsync();

        var run = new PayrollRun { Period = period, CreatedAt = VnTime.Now };
        foreach (var e in emps)
        {
            decimal unpaidLeaveDays = 0m;
            foreach (var lv in unpaidOrMaternityLeaves.Where(x => x.EmployeeId == e.Id))
            {
                var overlapStart = lv.FromDate.Date < monthStart ? monthStart : lv.FromDate.Date;
                var overlapEnd = lv.ToDate.Date > periodLastDay ? periodLastDay : lv.ToDate.Date;
                if (overlapEnd >= overlapStart)
                {
                    if (lv.FromDate.Date == lv.ToDate.Date && lv.Session != LeaveSession.FullDay)
                        unpaidLeaveDays += 0.5m;
                    else
                        unpaidLeaveDays += LeaveRequest.ComputeWorkingDays(overlapStart, overlapEnd, LeaveSession.FullDay);
                }
            }
            var absentDays = (decimal)att.Count(a => a.EmployeeId == e.Id && a.Status == AttendanceStatus.Absent);

            var empOts = approvedOts.Where(o => o.EmployeeId == e.Id).ToList();
            decimal ot150 = empOts.Where(o => o.OtType == OtType.Weekday150).Sum(o => o.Hours);
            decimal ot200 = empOts.Where(o => o.OtType == OtType.Weekend200).Sum(o => o.Hours);
            decimal ot300 = empOts.Where(o => o.OtType == OtType.Holiday300).Sum(o => o.Hours);
            decimal commAmt = approvedComms.Where(c => c.EmployeeId == e.Id).Sum(c => c.FinalAmount);

            var calc = PayrollCalculator.Calculate(new PayrollCalcInput(
                BaseSalary: e.BaseSalary,
                InsuranceSalary: e.InsuranceSalary > 0 ? e.InsuranceSalary : e.BaseSalary,
                WageRegion: e.WageRegion,
                DependentsCount: e.DependentsCount,
                StandardDays: 26m,
                UnpaidDays: unpaidLeaveDays + absentDays,
                OtHours150: ot150,
                OtHours200: ot200,
                OtHours300: ot300,
                CommissionAmount: commAmt,
                MealAllowance: e.MealAllowance,
                TaxableAllowances: e.TransportAllowance + e.PhoneAllowance + e.ResponsibilityAllowance
            ));

            run.Lines.Add(Seeder.ToPayrollLine(e.OrgId != Guid.Empty ? e.OrgId : tenant.OrgId, e, calc));
        }

        run.TotalGross = run.Lines.Sum(l => l.GrossPay);
        run.TotalEmployerCost = run.Lines.Sum(l => l.TotalEmployerCost);

        db.PayrollRuns.Add(run);
        await db.SaveChangesAsync();
        return (true, $"Đã tính lương chuẩn VN 2024–2026 kỳ {period} ({emps.Count} NV).", run.Id);
    }

    public async Task ClosePayrollAsync(int id)
    {
        var p = await db.PayrollRuns.FirstOrDefaultAsync(x => x.Id == id) ?? throw new KeyNotFoundException();
        p.Closed = true;
        p.ClosedAt = VnTime.Now;
        await db.SaveChangesAsync();
    }

    public async Task<(bool ok, string msg)> ReopenPayrollAsync(int id, string reason)
    {
        var p = await db.PayrollRuns.FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return (false, "Không tìm thấy bảng lương.");
        if (!p.Closed) return (false, "Bảng lương đang mở.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 5)
            return (false, "Cần nhập lý do mở lại kỳ bảng lương (>= 5 ký tự).");
        p.Closed = false;
        p.ReopenReason = reason.Trim();
        p.ReopenedAt = VnTime.Now;
        await db.SaveChangesAsync();
        return (true, $"Đã mở lại kỳ bảng lương {p.Period}.");
    }

    // ── Chấm công (Chuẩn Múi giờ Việt Nam UTC+7) ──
    public async Task<List<Attendance>> AttendancesAsync(string? period)
    {
        var q = db.Attendances.AsQueryable();
        if (!string.IsNullOrWhiteSpace(period) && DateTime.TryParseExact(period + "-01", "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var m))
            q = q.Where(a => a.WorkDate >= m && a.WorkDate < m.AddMonths(1));
        return await q.OrderByDescending(a => a.WorkDate).ThenBy(a => a.EmployeeName).Take(500).ToListAsync();
    }

    public async Task<(bool ok, string msg)> CheckInAsync(int employeeId)
    {
        var e = await db.Employees.FirstOrDefaultAsync(x => x.Id == employeeId && !x.IsDeleted);
        if (e == null) return (false, "Không tìm thấy nhân viên.");
        if (e.Status == EmpStatus.Resigned) return (false, $"{e.FullName} đã nghỉ việc, không thể chấm công.");

        var today = VnTime.Today;
        var a = await db.Attendances.FirstOrDefaultAsync(x => x.EmployeeId == employeeId && x.WorkDate == today);
        if (a != null && a.CheckIn != null) return (false, $"{e.FullName} đã chấm vào lúc {a.CheckIn:HH:mm}.");

        var now = VnTime.Now;
        var late = now.TimeOfDay > new TimeSpan(8, 30, 0);
        if (a == null)
        {
            a = new Attendance { EmployeeId = employeeId, EmployeeName = e.FullName, WorkDate = today };
            db.Attendances.Add(a);
        }
        a.CheckIn = now;
        a.Status = late ? AttendanceStatus.Late : AttendanceStatus.Present;
        await db.SaveChangesAsync();
        return (true, $"{e.FullName} chấm vào {now:HH:mm}" + (late ? " (đi muộn)" : "") + ".");
    }

    public async Task<(bool ok, string msg)> CheckOutAsync(int employeeId)
    {
        var today = VnTime.Today;
        var a = await db.Attendances.FirstOrDefaultAsync(x => x.EmployeeId == employeeId && x.WorkDate == today);
        if (a?.CheckIn == null) return (false, "Chưa chấm vào.");
        a.CheckOut = VnTime.Now;
        await db.SaveChangesAsync();
        return (true, $"Chấm ra {a.CheckOut:HH:mm} — {a.WorkHours}h.");
    }

    public async Task<(int present, int late, int absent)> AttendanceSummaryAsync(string period)
    {
        var list = await AttendancesAsync(period);
        return (list.Count(a => a.Status == AttendanceStatus.Present), list.Count(a => a.Status == AttendanceStatus.Late), list.Count(a => a.Status == AttendanceStatus.Absent));
    }

    // ── Dashboard & BI Report ──
    public async Task<HrDash> DashboardAsync()
    {
        var emps = await db.Employees.Include(e => e.Department).Where(e => !e.IsDeleted).ToListAsync();
        var lastRun = await db.PayrollRuns.Include(p => p.Lines).OrderByDescending(p => p.Period).FirstOrDefaultAsync();
        var byDept = emps.Where(e => e.Status == EmpStatus.Active)
            .GroupBy(e => new { Name = e.Department?.Name ?? "(chưa PB)", Code = e.Department?.Code ?? "—" })
            .Select(g => (g.Key.Name, g.Count(), g.Key.Code))
            .OrderByDescending(x => x.Item2)
            .ToList();

        var curPeriod = VnTime.CurrentPeriod;
        int pendingOts = await db.OvertimeRequests.CountAsync(o => o.Status == OvertimeStatus.PendingL1 || o.Status == OvertimeStatus.PendingL2);
        decimal curComm = (await db.CommissionRecords.Where(c => c.Period == curPeriod && c.Status == CommissionStatus.Approved).Select(c => c.FinalAmount).ToListAsync()).Sum();

        return new HrDash(
            emps.Count(e => e.Status == EmpStatus.Active),
            emps.Count(e => e.Status == EmpStatus.OnLeave),
            await db.Leaves.CountAsync(l => l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.PendingL2),
            lastRun?.Total ?? 0,
            byDept,
            pendingOts,
            curComm);
    }

    public async Task<PayrollCostReportDto> GetPayrollCostReportAsync(string? period = null)
    {
        var run = !string.IsNullOrWhiteSpace(period)
            ? await db.PayrollRuns.AsNoTracking().Include(r => r.Lines).FirstOrDefaultAsync(r => r.Period == period)
            : await db.PayrollRuns.AsNoTracking().Include(r => r.Lines).OrderByDescending(r => r.Period).FirstOrDefaultAsync();

        string targetPeriod = run?.Period ?? (string.IsNullOrWhiteSpace(period) ? VnTime.CurrentPeriod : period);
        var depts = await db.Departments.AsNoTracking().OrderBy(d => d.Code).ToListAsync();
        var emps = await db.Employees.AsNoTracking().Include(e => e.Department).Where(e => !e.IsDeleted).ToListAsync();
        var empMap = emps.ToDictionary(e => e.Id);
        var deptMap = depts.ToDictionary(d => d.Id);

        var lineDtos = new List<PayrollCostLineDto>();
        decimal tBase = 0, tOt = 0, tComm = 0, tAllow = 0, tGross = 0;
        decimal tBhxhEmp = 0, tBhytEmp = 0, tBhtnEmp = 0, tPit = 0, tNet = 0;
        decimal tBhxhEr = 0, tBhytEr = 0, tBhtnEr = 0, tUnionEr = 0, tCtc = 0;

        var deptAccum = depts.ToDictionary(d => d.Id, d => new
        {
            Dept = d,
            Emps = new HashSet<int>(),
            Base = 0m, Ot = 0m, Comm = 0m, Allow = 0m, Gross = 0m, ErIns = 0m, Ctc = 0m, Pit = 0m, Net = 0m
        });
        var deptStats = depts.ToDictionary(d => d.Id, _ => new decimal[9]); // [Base, Ot, Comm, Allow, Gross, ErIns, Ctc, Pit, Net]
        var deptHeadcount = depts.ToDictionary(d => d.Id, _ => 0);

        if (run != null)
        {
            foreach (var l in run.Lines.OrderBy(x => x.EmployeeName))
            {
                empMap.TryGetValue(l.EmployeeId, out var emp);
                decimal gross = l.GrossPay > 0 ? l.GrossPay : l.BaseSalary + l.Allowance;
                decimal erIns = l.BhxhEr + l.BhytEr + l.BhtnEr + l.TradeUnionEr;
                decimal ctc = l.TotalEmployerCost > 0 ? l.TotalEmployerCost : gross + erIns;
                decimal allowances = l.MealAllowance + l.TaxableAllowances;
                if (allowances == 0 && l.Allowance > 0 && l.OvertimePay == 0 && l.CommissionAmount == 0)
                    allowances = l.Allowance;

                tBase += l.BaseSalary;
                tOt += l.OvertimePay;
                tComm += l.CommissionAmount;
                tAllow += allowances;
                tGross += gross;
                tBhxhEmp += l.BhxhEmp;
                tBhytEmp += l.BhytEmp;
                tBhtnEmp += l.BhtnEmp;
                tPit += l.PitTax;
                tNet += l.Net;
                tBhxhEr += l.BhxhEr;
                tBhytEr += l.BhytEr;
                tBhtnEr += l.BhtnEr;
                tUnionEr += l.TradeUnionEr;
                tCtc += ctc;

                lineDtos.Add(new PayrollCostLineDto(
                    l.EmployeeId, emp?.Code ?? $"NV{l.EmployeeId:D4}", l.EmployeeName, emp?.Department?.Name ?? "—",
                    l.ContractBaseSalary > 0 ? l.ContractBaseSalary : l.BaseSalary,
                    l.PaidDays, l.StandardDays, l.BaseSalary, l.OvertimeHours, l.OvertimePay, l.ExemptOtAmount,
                    l.CommissionAmount, l.MealAllowance, l.TaxableAllowances, gross,
                    l.BhxhEmp, l.BhytEmp, l.BhtnEmp, l.PitTax, l.Deduction, l.Net,
                    l.BhxhEr, l.BhytEr, l.BhtnEr, l.TradeUnionEr, ctc));

                if (emp?.DepartmentId is int did && deptStats.TryGetValue(did, out var arr))
                {
                    deptHeadcount[did]++;
                    arr[0] += l.BaseSalary;
                    arr[1] += l.OvertimePay;
                    arr[2] += l.CommissionAmount;
                    arr[3] += allowances;
                    arr[4] += gross;
                    arr[5] += erIns;
                    arr[6] += ctc;
                    arr[7] += l.PitTax;
                    arr[8] += l.Net;
                }
            }
        }

        var byDept = depts.Select(d =>
        {
            var arr = deptStats[d.Id];
            return new PayrollCostDeptDto(d.Id, d.Code, d.Name, d.CostCenterCode ?? $"CC-{d.Code}",
                deptHeadcount[d.Id], d.BudgetHeadcount, arr[0], arr[1], arr[2], arr[3], arr[4], arr[5], arr[6], arr[7], arr[8]);
        }).OrderByDescending(x => x.TotalCtc).ToList();

        // Attendance summary for targetPeriod
        var attList = await AttendancesAsync(targetPeriod);
        int present = attList.Count(a => a.Status == AttendanceStatus.Present);
        int late = attList.Count(a => a.Status == AttendanceStatus.Late);
        int absent = attList.Count(a => a.Status == AttendanceStatus.Absent);
        int leaveAtt = attList.Count(a => a.Status == AttendanceStatus.Leave);

        // OT Ceiling Watch
        DateTime refDate = DateTime.TryParseExact(targetPeriod + "-01", "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var pDate)
            ? pDate : VnTime.Today;
        var mStart = new DateTime(refDate.Year, refDate.Month, 1);
        var mEnd = mStart.AddMonths(1);
        var yStart = new DateTime(refDate.Year, 1, 1);
        var yEnd = yStart.AddYears(1);

        var yearOts = await db.OvertimeRequests.AsNoTracking()
            .Where(o => o.WorkDate >= yStart && o.WorkDate < yEnd && o.Status == OvertimeStatus.Approved)
            .ToListAsync();

        var otWatch = yearOts.GroupBy(o => o.EmployeeId).Select(g =>
        {
            empMap.TryGetValue(g.Key, out var emp);
            decimal mH = g.Where(o => o.WorkDate >= mStart && o.WorkDate < mEnd).Sum(o => o.Hours);
            decimal yH = g.Sum(o => o.Hours);
            string st = (mH > 40m || yH > 200m) ? "Vượt trần" : (mH >= 32m || yH >= 160m) ? "Cảnh báo" : "An toàn";
            return new OtCeilingWatchDto(g.Key, emp?.Code ?? $"NV{g.Key:D4}", emp?.FullName ?? "—", emp?.Department?.Name ?? "—", mH, yH, 40m, 200m, st);
        }).OrderByDescending(x => x.MonthHours).ThenByDescending(x => x.YtdHours).ToList();

        // Commission Leaderboard (use targetPeriod or current period if empty)
        var commList = await db.CommissionRecords.AsNoTracking()
            .Include(c => c.Employee).ThenInclude(e => e.Department)
            .Where(c => c.Period == targetPeriod)
            .ToListAsync();
        if (commList.Count == 0)
        {
            commList = await db.CommissionRecords.AsNoTracking()
                .Include(c => c.Employee).ThenInclude(e => e.Department)
                .OrderByDescending(c => c.Period)
                .Take(20)
                .ToListAsync();
        }
        var leaderboard = commList
            .OrderByDescending(c => c.FinalAmount)
            .Take(15)
            .Select(c => new CommissionLeaderboardDto(
                c.EmployeeId, c.Employee?.Code ?? $"NV{c.EmployeeId:D4}", c.Employee?.FullName ?? "—",
                c.Employee?.Department?.Name ?? "—", c.Mode,
                c.Mode == CommissionMode.Sales ? c.NetRevenue : c.StandardBillableHours,
                c.FinalAmount, c.Status))
            .ToList();

        decimal empInsTotal = tBhxhEmp + tBhytEmp + tBhtnEmp;
        decimal erInsTotal = tBhxhEr + tBhytEr + tBhtnEr + tUnionEr;
        int cnt = lineDtos.Count;
        decimal avg = cnt > 0 ? Math.Round(tCtc / cnt, 0) : 0m;

        return new PayrollCostReportDto(
            targetPeriod, run?.Closed ?? false, cnt,
            tBase, tOt, tComm, tAllow, tGross,
            tBhxhEmp, tBhytEmp, tBhtnEmp, empInsTotal, tPit, tNet,
            tBhxhEr, tBhytEr, tBhtnEr, tUnionEr, erInsTotal,
            tCtc, avg,
            present, late, absent, leaveAtt,
            byDept, otWatch, leaderboard, lineDtos);
    }

    private async Task<string> NextDeptCodeAsync()
    {
        var existing = await db.Departments.IgnoreQueryFilters().Where(d => d.OrgId == tenant.OrgId).Select(d => d.Code).ToListAsync();
        int n = existing.Count + 1;
        while (existing.Contains($"PB{n:D2}", StringComparer.OrdinalIgnoreCase)) n++;
        return $"PB{n:D2}";
    }

    private async Task<string> NextEmpCodeAsync()
    {
        var existing = await db.Employees.IgnoreQueryFilters().Where(e => e.OrgId == tenant.OrgId).Select(e => e.Code).ToListAsync();
        int n = existing.Count + 1;
        while (existing.Contains($"NV{n:D4}", StringComparer.OrdinalIgnoreCase)) n++;
        return $"NV{n:D4}";
    }
}
