using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MiniHR.Data;
using MiniHR.Models;
using VinaCore.Core.Excel;
using VinaCore.Core.Pdf;

namespace MiniHR.Services;

public sealed record HrExportTableRequest(string? Title, List<string>? Columns, List<List<JsonElement>>? Rows, string? SheetName = null);

public interface IHrExportService
{
    Task<byte[]> ExportExcelAsync();
    Task<byte[]> ExportSummaryPdfAsync();
    Task<byte[]?> ExportEmployeeProfilePdfAsync(int employeeId);
    Task<byte[]?> ExportEmployeePayslipPdfAsync(int employeeId, string? period = null);
    Task<byte[]> ExportPayrollCostExcelAsync(string? period = null);
    Task<byte[]> ExportPayrollCostPdfAsync(string? period = null);
    Task<byte[]?> ExportOfferLetterPdfAsync(int candidateId);
    Task<byte[]> ExportComplianceSummaryExcelAsync(string? period = null);
    Task<byte[]> ExportComplianceSummaryPdfAsync(string? period = null);
    byte[] ExportTableExcel(HrExportTableRequest req);
    byte[] ExportTablePdf(HrExportTableRequest req);
}

public sealed class HrExportService(AppDbContext db, ITenantContext tenant, IHrService hrSvc) : IHrExportService
{
    public HrExportService(AppDbContext db, ITenantContext tenant) : this(db, tenant, new HrService(db, tenant)) { }

    private const string TealHex = "#00703C";

    static HrExportService()
    {
        MiniHrPdfWriter.EnsureFontResolver();
    }

    public async Task<byte[]> ExportExcelAsync()
    {
        var org = await db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var depts = await db.Departments.AsNoTracking().OrderBy(d => d.Code).ToListAsync();
        var emps = await db.Employees.AsNoTracking().Include(e => e.Department).Where(e => !e.IsDeleted).OrderBy(e => e.Code).ToListAsync();
        var leaves = await db.Leaves.AsNoTracking().Include(l => l.Employee).OrderByDescending(l => l.CreatedAt).ToListAsync();
        var runs = await db.PayrollRuns.AsNoTracking().Include(r => r.Lines).OrderByDescending(r => r.Period).ToListAsync();
        var attendances = await db.Attendances.AsNoTracking().OrderByDescending(a => a.WorkDate).ThenBy(a => a.EmployeeName).Take(500).ToListAsync();
        var overtimes = await db.OvertimeRequests.AsNoTracking().Include(o => o.Employee).OrderByDescending(o => o.WorkDate).Take(500).ToListAsync();
        var commissions = (await db.CommissionRecords.AsNoTracking().Include(c => c.Employee).OrderByDescending(c => c.Period).Take(500).ToListAsync())
            .OrderByDescending(c => c.Period).ThenByDescending(c => c.FinalAmount).ToList();
        var candidates = await db.Candidates.AsNoTracking().Include(c => c.Requisition).OrderByDescending(c => c.CreatedAt).ToListAsync();
        var checklists = await db.EmployeeChecklists.AsNoTracking().Include(c => c.Employee).Include(c => c.Items).OrderByDescending(c => c.CreatedAt).ToListAsync();
        var reviews = await db.PerformanceReviews.AsNoTracking().Include(r => r.Cycle).Include(r => r.Employee).OrderByDescending(r => r.UpdatedAt).ToListAsync();

        var empMap = emps.ToDictionary(e => e.Id);
        using var wb = new XLWorkbook();

        // 1. Nhân viên
        var wsEmp = wb.Worksheets.Add("Nhân viên");
        WriteHeader(wsEmp, ["STT", "Mã NV", "Họ và tên", "Chức vụ", "Phòng ban", "Điện thoại", "Email", "Ngày vào làm", "Lương cơ bản", "Lương đóng BH", "Vùng", "NPT", "Phép năm còn", "Trạng thái"],
            [6, 12, 24, 24, 24, 15, 26, 14, 18, 18, 8, 8, 14, 15]);
        for (int i = 0; i < emps.Count; i++)
        {
            var e = emps[i];
            var r = i + 2;
            wsEmp.Cell(r, 1).Value = i + 1;
            wsEmp.Cell(r, 2).Value = e.Code;
            wsEmp.Cell(r, 3).Value = e.FullName;
            wsEmp.Cell(r, 4).Value = e.Position ?? "";
            wsEmp.Cell(r, 5).Value = e.Department?.Name ?? "(Chưa phân PB)";
            wsEmp.Cell(r, 6).Value = e.Phone ?? "";
            wsEmp.Cell(r, 7).Value = e.Email ?? "";
            wsEmp.Cell(r, 8).Value = e.JoinDate.ToString("dd/MM/yyyy");
            wsEmp.Cell(r, 9).Value = e.BaseSalary;
            wsEmp.Cell(r, 9).Style.NumberFormat.Format = "#,##0";
            wsEmp.Cell(r, 10).Value = e.InsuranceSalary > 0 ? e.InsuranceSalary : e.BaseSalary;
            wsEmp.Cell(r, 10).Style.NumberFormat.Format = "#,##0";
            wsEmp.Cell(r, 11).Value = $"Vùng {e.WageRegion}";
            wsEmp.Cell(r, 12).Value = e.DependentsCount;
            wsEmp.Cell(r, 13).Value = e.LeaveBalanceDays > 0 ? e.LeaveBalanceDays : e.AnnualLeaveDays;
            wsEmp.Cell(r, 14).Value = Ui.Emp(e.Status).t;
        }

        // 2. Phòng ban
        var wsDept = wb.Worksheets.Add("Phòng ban");
        WriteHeader(wsDept, ["STT", "Mã PB", "Tên phòng ban", "Mã Cost Center", "Đơn vị", "Định biên", "Quân số đang làm", "Tổng nhân sự", "Quỹ lương cơ bản"],
            [6, 12, 28, 16, 24, 12, 18, 15, 20]);
        for (int i = 0; i < depts.Count; i++)
        {
            var d = depts[i];
            var deptEmps = emps.Where(e => e.DepartmentId == d.Id).ToList();
            var activeCount = deptEmps.Count(e => e.Status == EmpStatus.Active);
            var salarySum = deptEmps.Where(e => e.Status == EmpStatus.Active).Sum(e => e.BaseSalary);
            var r = i + 2;
            wsDept.Cell(r, 1).Value = i + 1;
            wsDept.Cell(r, 2).Value = d.Code;
            wsDept.Cell(r, 3).Value = d.Name;
            wsDept.Cell(r, 4).Value = d.CostCenterCode ?? $"CC-{d.Code}";
            wsDept.Cell(r, 5).Value = org?.Name ?? "MiniHR";
            wsDept.Cell(r, 6).Value = d.BudgetHeadcount;
            wsDept.Cell(r, 7).Value = activeCount;
            wsDept.Cell(r, 8).Value = deptEmps.Count;
            wsDept.Cell(r, 9).Value = salarySum;
            wsDept.Cell(r, 9).Style.NumberFormat.Format = "#,##0";
        }

        // 3. Nghỉ phép
        var wsLeave = wb.Worksheets.Add("Nghỉ phép");
        WriteHeader(wsLeave, ["STT", "Mã NV", "Nhân viên", "Loại phép", "Ca nghỉ", "Từ ngày", "Đến ngày", "Số ngày công", "Lý do", "Trạng thái", "Ngày gửi"],
            [6, 12, 24, 15, 16, 14, 14, 14, 30, 18, 16]);
        for (int i = 0; i < leaves.Count; i++)
        {
            var l = leaves[i];
            var r = i + 2;
            var eff = l.EffectiveDays > 0 ? l.EffectiveDays : l.Days;
            wsLeave.Cell(r, 1).Value = i + 1;
            wsLeave.Cell(r, 2).Value = l.Employee?.Code ?? "";
            wsLeave.Cell(r, 3).Value = l.Employee?.FullName ?? "";
            wsLeave.Cell(r, 4).Value = Ui.Leave(l.Type);
            wsLeave.Cell(r, 5).Value = Ui.LeaveSessionName(l.Session);
            wsLeave.Cell(r, 6).Value = l.FromDate.ToString("dd/MM/yyyy");
            wsLeave.Cell(r, 7).Value = l.ToDate.ToString("dd/MM/yyyy");
            wsLeave.Cell(r, 8).Value = eff;
            wsLeave.Cell(r, 9).Value = l.Reason ?? "";
            wsLeave.Cell(r, 10).Value = Ui.LeaveSt(l.Status).t;
            wsLeave.Cell(r, 11).Value = l.CreatedAt.ToString("dd/MM/yyyy HH:mm");
        }

        // 4. Bảng lương
        var wsPay = wb.Worksheets.Add("Bảng lương");
        WriteHeader(wsPay, ["Kỳ lương", "Trạng thái kỳ", "Mã NV", "Nhân viên", "Lương CB (Pro-rata)", "OT", "Hoa hồng", "Phụ cấp", "Tổng Gross", "BH NLĐ (10.5%)", "Thuế TNCN", "Tổng khấu trừ", "Thực nhận", "NSDLĐ (23.5%)", "Tổng CTC"],
            [12, 14, 12, 24, 18, 15, 16, 16, 18, 16, 16, 16, 18, 16, 18]);
        int pr = 2;
        foreach (var run in runs)
        {
            foreach (var line in run.Lines.OrderBy(l => l.EmployeeName))
            {
                empMap.TryGetValue(line.EmployeeId, out var emp);
                decimal empIns = line.BhxhEmp + line.BhytEmp + line.BhtnEmp;
                decimal erIns = line.BhxhEr + line.BhytEr + line.BhtnEr + line.TradeUnionEr;
                decimal gross = line.GrossPay > 0 ? line.GrossPay : line.BaseSalary + line.Allowance;
                decimal ctc = line.TotalEmployerCost > 0 ? line.TotalEmployerCost : gross + erIns;
                decimal mealAndOtherAllow = line.MealAllowance + line.TaxableAllowances;
                if (mealAndOtherAllow == 0 && line.Allowance > 0 && line.OvertimePay == 0 && line.CommissionAmount == 0)
                    mealAndOtherAllow = line.Allowance;

                wsPay.Cell(pr, 1).Value = run.Period;
                wsPay.Cell(pr, 2).Value = run.Closed ? "Đã chốt" : "Đang mở";
                wsPay.Cell(pr, 3).Value = emp?.Code ?? $"NV{line.EmployeeId:D4}";
                wsPay.Cell(pr, 4).Value = line.EmployeeName;
                wsPay.Cell(pr, 5).Value = line.BaseSalary;
                wsPay.Cell(pr, 6).Value = line.OvertimePay;
                wsPay.Cell(pr, 7).Value = line.CommissionAmount;
                wsPay.Cell(pr, 8).Value = mealAndOtherAllow;
                wsPay.Cell(pr, 9).Value = gross;
                wsPay.Cell(pr, 10).Value = empIns;
                wsPay.Cell(pr, 11).Value = line.PitTax;
                wsPay.Cell(pr, 12).Value = line.Deduction;
                wsPay.Cell(pr, 13).Value = line.Net;
                wsPay.Cell(pr, 14).Value = erIns;
                wsPay.Cell(pr, 15).Value = ctc;
                for (int c = 5; c <= 15; c++) wsPay.Cell(pr, c).Style.NumberFormat.Format = "#,##0";
                wsPay.Cell(pr, 13).Style.Font.Bold = true;
                wsPay.Cell(pr, 15).Style.Font.Bold = true;
                pr++;
            }
        }

        // 5. Chấm công
        var wsAtt = wb.Worksheets.Add("Chấm công");
        WriteHeader(wsAtt, ["Ngày công", "Mã NV", "Nhân viên", "Giờ vào", "Giờ ra", "Giờ công", "Muộn (phút)", "Trạng thái", "Ghi chú"],
            [14, 12, 24, 12, 12, 12, 12, 14, 24]);
        for (int i = 0; i < attendances.Count; i++)
        {
            var a = attendances[i];
            empMap.TryGetValue(a.EmployeeId, out var emp);
            var r = i + 2;
            wsAtt.Cell(r, 1).Value = a.WorkDate.ToString("dd/MM/yyyy");
            wsAtt.Cell(r, 2).Value = emp?.Code ?? $"NV{a.EmployeeId:D4}";
            wsAtt.Cell(r, 3).Value = a.EmployeeName;
            wsAtt.Cell(r, 4).Value = a.CheckIn?.ToString("HH:mm") ?? "—";
            wsAtt.Cell(r, 5).Value = a.CheckOut?.ToString("HH:mm") ?? "—";
            wsAtt.Cell(r, 6).Value = a.WorkHours;
            wsAtt.Cell(r, 7).Value = a.LateMinutes;
            wsAtt.Cell(r, 8).Value = a.Status switch
            {
                AttendanceStatus.Present => "Đúng giờ",
                AttendanceStatus.Late => "Đi muộn",
                AttendanceStatus.Absent => "Vắng mặt",
                _ => "Nghỉ phép"
            };
            wsAtt.Cell(r, 9).Value = a.Note ?? "";
        }

        // 6. Làm thêm giờ (OT)
        var wsOt = wb.Worksheets.Add("Làm thêm giờ");
        WriteHeader(wsOt, ["Ngày OT", "Mã NV", "Nhân viên", "Loại OT", "Hệ số", "Số giờ", "Lý do", "Trạng thái"],
            [14, 12, 24, 20, 10, 10, 28, 18]);
        for (int i = 0; i < overtimes.Count; i++)
        {
            var o = overtimes[i];
            var r = i + 2;
            wsOt.Cell(r, 1).Value = o.WorkDate.ToString("dd/MM/yyyy");
            wsOt.Cell(r, 2).Value = o.Employee?.Code ?? "";
            wsOt.Cell(r, 3).Value = o.Employee?.FullName ?? "";
            wsOt.Cell(r, 4).Value = Ui.OtTypeName(o.OtType);
            wsOt.Cell(r, 5).Value = o.Multiplier;
            wsOt.Cell(r, 6).Value = o.Hours;
            wsOt.Cell(r, 7).Value = o.Reason ?? "";
            wsOt.Cell(r, 8).Value = Ui.OtSt(o.Status).t;
        }

        // 7. Hoa hồng
        var wsComm = wb.Worksheets.Add("Hoa hồng");
        WriteHeader(wsComm, ["Kỳ", "Mã NV", "Nhân viên", "Mô hình", "Doanh số thuần / Giờ chuẩn", "Tỷ lệ / HS", "Hoa hồng tính", "Điều chỉnh", "Thực chi", "Trạng thái"],
            [12, 12, 24, 14, 24, 14, 18, 15, 18, 16]);
        for (int i = 0; i < commissions.Count; i++)
        {
            var c = commissions[i];
            var r = i + 2;
            wsComm.Cell(r, 1).Value = c.Period;
            wsComm.Cell(r, 2).Value = c.Employee?.Code ?? "";
            wsComm.Cell(r, 3).Value = c.Employee?.FullName ?? "";
            wsComm.Cell(r, 4).Value = c.Mode == CommissionMode.Sales ? "Sales / TMĐT" : "KTV Xưởng";
            wsComm.Cell(r, 5).Value = c.Mode == CommissionMode.Sales ? c.NetRevenue : c.StandardBillableHours;
            wsComm.Cell(r, 5).Style.NumberFormat.Format = "#,##0.##";
            wsComm.Cell(r, 6).Value = c.Mode == CommissionMode.Sales ? $"{c.AppliedRatePct:0.##}%" : $"×{c.QualityMultiplier:0.##}";
            wsComm.Cell(r, 7).Value = c.CalculatedAmount;
            wsComm.Cell(r, 8).Value = c.AdjustmentAmount;
            wsComm.Cell(r, 9).Value = c.FinalAmount;
            for (int col = 7; col <= 9; col++) wsComm.Cell(r, col).Style.NumberFormat.Format = "#,##0";
            wsComm.Cell(r, 9).Style.Font.Bold = true;
            wsComm.Cell(r, 10).Value = Ui.CommSt(c.Status).t;
        }

        // 8. Tuyển dụng ATS
        var wsAts = wb.Worksheets.Add("Tuyển dụng ATS");
        WriteHeader(wsAts, ["Mã UV", "Họ và tên", "Vị trí ứng tuyển", "Nguồn", "Lương kỳ vọng", "Lương Offer", "Giai đoạn", "Email / SĐT"],
            [12, 22, 26, 14, 16, 16, 18, 24]);
        for (int i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            var r = i + 2;
            wsAts.Cell(r, 1).Value = c.Code;
            wsAts.Cell(r, 2).Value = c.FullName;
            wsAts.Cell(r, 3).Value = c.Requisition?.Title ?? "—";
            wsAts.Cell(r, 4).Value = c.Source;
            wsAts.Cell(r, 5).Value = c.ExpectedSalary;
            wsAts.Cell(r, 6).Value = c.OfferedSalary;
            wsAts.Cell(r, 5).Style.NumberFormat.Format = "#,##0";
            wsAts.Cell(r, 6).Style.NumberFormat.Format = "#,##0";
            wsAts.Cell(r, 7).Value = Ui.CandStage(c.Stage).t;
            wsAts.Cell(r, 8).Value = $"{c.Email ?? ""} {c.Phone ?? ""}".Trim();
        }

        // 9. Onboarding & Checklists
        var wsCl = wb.Worksheets.Add("Onboarding Checklists");
        WriteHeader(wsCl, ["Nhân viên", "Luồng", "Tiêu đề", "Tiến độ", "Hạn hoàn tất", "Trạng thái"],
            [24, 14, 34, 14, 14, 16]);
        for (int i = 0; i < checklists.Count; i++)
        {
            var cl = checklists[i];
            var r = i + 2;
            int done = cl.Items.Count(x => x.IsCompleted);
            wsCl.Cell(r, 1).Value = cl.Employee?.FullName ?? $"NV#{cl.EmployeeId}";
            wsCl.Cell(r, 2).Value = cl.FlowType == ChecklistFlowType.Onboarding ? "Onboarding" : "Offboarding";
            wsCl.Cell(r, 3).Value = cl.Title;
            wsCl.Cell(r, 4).Value = $"{done}/{cl.Items.Count}";
            wsCl.Cell(r, 5).Value = cl.TargetDate.ToString("dd/MM/yyyy");
            wsCl.Cell(r, 6).Value = Ui.CheckSt(cl.Status).t;
        }

        // 10. Đánh giá OKR/KPI
        var wsPerf = wb.Worksheets.Add("Đánh giá OKR KPI");
        WriteHeader(wsPerf, ["Chu kỳ", "Mã NV", "Nhân viên", "Mục tiêu OKR/KPI", "Tự chấm", "Quản lý chấm", "Tổng điểm", "Xếp hạng", "Trạng thái"],
            [16, 12, 22, 34, 11, 13, 12, 10, 18]);
        for (int i = 0; i < reviews.Count; i++)
        {
            var rv = reviews[i];
            var r = i + 2;
            wsPerf.Cell(r, 1).Value = rv.Cycle?.Name ?? "—";
            wsPerf.Cell(r, 2).Value = rv.Employee?.Code ?? "";
            wsPerf.Cell(r, 3).Value = rv.Employee?.FullName ?? "";
            wsPerf.Cell(r, 4).Value = rv.ObjectiveTitle;
            wsPerf.Cell(r, 5).Value = rv.SelfScore;
            wsPerf.Cell(r, 6).Value = rv.ManagerScore;
            wsPerf.Cell(r, 7).Value = rv.FinalScore;
            wsPerf.Cell(r, 8).Value = rv.RatingGrade;
            wsPerf.Cell(r, 9).Value = Ui.PerfRevSt(rv.Status).t;
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> ExportSummaryPdfAsync()
    {
        var org = await db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var depts = await db.Departments.AsNoTracking().OrderBy(d => d.Code).ToListAsync();
        var emps = await db.Employees.AsNoTracking().Include(e => e.Department).Where(e => !e.IsDeleted).OrderBy(e => e.Code).ToListAsync();
        var pendingLeaves = await db.Leaves.AsNoTracking().CountAsync(l => l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.PendingL2);
        var lastRun = await db.PayrollRuns.AsNoTracking().Include(r => r.Lines).OrderByDescending(r => r.Period).FirstOrDefaultAsync();

        var orgName = org?.Name ?? "Hệ thống Nhân sự MiniHR";
        var activeCount = emps.Count(e => e.Status == EmpStatus.Active);
        var onLeaveCount = emps.Count(e => e.Status == EmpStatus.OnLeave);
        var lastPayrollTotal = lastRun?.Total ?? 0m;
        var empMap = emps.ToDictionary(e => e.Id);
        var nowVn = VnTime.Now;

        using var pdf = new MiniHrPdfWriter(
            orgName.ToUpperInvariant(),
            "BÁO CÁO NHÂN SỰ & BẢNG LƯƠNG TỔNG HỢP",
            $"Tổng hợp quân số, phòng ban và bảng lương chuẩn VN 2024–2026",
            [
                $"Kỳ lương: {lastRun?.Period ?? VnTime.CurrentPeriod}",
                $"Ngày xuất: {nowVn:dd/MM/yyyy HH:mm}"
            ],
            $"MiniHR Enterprise VN · {orgName}");

        pdf.AddKpiRow([
            ("Tổng nhân sự", $"{emps.Count} NV", $"Đang làm: {activeCount}"),
            ("Đang nghỉ phép", $"{onLeaveCount} NV", $"Đơn chờ duyệt: {pendingLeaves}"),
            ("Số phòng ban", $"{depts.Count} PB", "Cơ cấu tổ chức"),
            ("Quỹ lương gần nhất", $"{lastPayrollTotal:N0} đ", lastRun?.Closed == true ? "Đã chốt sổ" : "Đang mở")
        ]);

        pdf.AddSectionHeading("1. Cơ cấu Quân số & Quỹ lương theo Phòng ban");
        var deptRows = depts.Select((d, i) =>
        {
            var deptEmps = emps.Where(e => e.DepartmentId == d.Id && e.Status == EmpStatus.Active).ToList();
            return (IReadOnlyList<string>)[
                (i + 1).ToString(), d.Code, d.Name,
                $"{deptEmps.Count}/{(d.BudgetHeadcount > 0 ? d.BudgetHeadcount : deptEmps.Count)}",
                $"{deptEmps.Sum(x => x.BaseSalary):N0} đ"
            ];
        }).ToList();
        pdf.AddTable(["STT", "Mã PB", "Tên phòng ban", "Quân số", "Quỹ lương CB"],
            [0.5f, 0.9f, 2.5f, 0.9f, 1.4f], deptRows, "Chưa có phòng ban.", [false, false, false, true, true]);

        pdf.AddSectionHeading($"2. Danh sách Nhân sự ({emps.Count} nhân viên)");
        var empRows = emps.Select(e => (IReadOnlyList<string>)[
            e.Code, e.FullName, e.Position ?? "—", e.Department?.Name ?? "—",
            $"{e.BaseSalary:N0} đ", Ui.Emp(e.Status).t
        ]).ToList();
        pdf.AddTable(["Mã NV", "Họ và tên", "Chức vụ", "Phòng ban", "Lương CB", "Trạng thái"],
            [0.8f, 1.8f, 1.6f, 1.5f, 1.2f, 1.0f], empRows, "Chưa có nhân viên.", [false, false, false, false, true, false]);

        if (lastRun != null && lastRun.Lines.Count > 0)
        {
            pdf.AddSectionHeading($"3. Chi tiết Bảng lương Kỳ {lastRun.Period} ({(lastRun.Closed ? "Đã chốt" : "Đang mở")})");
            var payRows = lastRun.Lines.OrderBy(l => l.EmployeeName).Select(l =>
            {
                empMap.TryGetValue(l.EmployeeId, out var emp);
                decimal empIns = l.BhxhEmp + l.BhytEmp + l.BhtnEmp;
                if (empIns == 0 && l.Deduction > 0) empIns = l.Deduction - l.PitTax;
                return (IReadOnlyList<string>)[
                    emp?.Code ?? $"NV{l.EmployeeId:D4}", l.EmployeeName,
                    $"{l.BaseSalary:N0}", $"{l.Allowance:N0}",
                    $"{empIns:N0}", $"{l.PitTax:N0}", $"{l.Net:N0} đ"
                ];
            }).ToList();
            pdf.AddTable(["Mã NV", "Nhân viên", "Lương CB", "OT+HH+PC", "BH 10.5%", "Thuế TNCN", "Thực nhận"],
                [0.8f, 1.8f, 1.1f, 1.0f, 1.0f, 1.0f, 1.2f], payRows, "Chưa có dòng lương.",
                [false, false, true, true, true, true, true]);
        }

        return pdf.Finish();
    }

    public async Task<byte[]?> ExportEmployeeProfilePdfAsync(int employeeId)
    {
        var emp = await db.Employees.AsNoTracking()
            .Include(e => e.Department)
            .Include(e => e.Leaves)
            .FirstOrDefaultAsync(e => e.Id == employeeId);
        if (emp == null) return null;

        var org = await db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var payslips = await db.PayrollLines.AsNoTracking()
            .Include(l => l.Run)
            .Where(l => l.EmployeeId == employeeId)
            .OrderByDescending(l => l.Run.Period)
            .Take(6)
            .ToListAsync();
        var reviews = await db.PerformanceReviews.AsNoTracking()
            .Include(r => r.Cycle)
            .Where(r => r.EmployeeId == employeeId)
            .OrderByDescending(r => r.UpdatedAt)
            .Take(4)
            .ToListAsync();
        var curPeriod = VnTime.CurrentPeriod;
        var attCount = 0;
        var lateCount = 0;
        if (DateTime.TryParseExact(curPeriod + "-01", "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var mStart))
        {
            var atts = await db.Attendances.AsNoTracking()
                .Where(a => a.EmployeeId == employeeId && a.WorkDate >= mStart && a.WorkDate < mStart.AddMonths(1))
                .ToListAsync();
            attCount = atts.Count(a => a.Status is AttendanceStatus.Present or AttendanceStatus.Late);
            lateCount = atts.Count(a => a.Status == AttendanceStatus.Late);
        }

        var orgName = org?.Name ?? "MiniHR";
        var nowVn = VnTime.Now;
        var totalAllow = emp.MealAllowance + emp.TransportAllowance + emp.PhoneAllowance + emp.ResponsibilityAllowance;
        var grossEst = emp.BaseSalary + totalAllow;
        var insSalary = emp.InsuranceSalary > 0 ? emp.InsuranceSalary : emp.BaseSalary;

        using var pdf = new MiniHrPdfWriter(
            orgName.ToUpperInvariant(),
            "HỒ SƠ NHÂN SỰ 360° (A4)",
            $"Lý lịch nhân sự, chính sách lương, BHXH/MST & lịch sử công tác",
            [
                $"Mã NV: {emp.Code}",
                $"Trạng thái: {Ui.Emp(emp.Status).t}",
                $"Ngày in: {nowVn:dd/MM/yyyy HH:mm}"
            ],
            $"Hồ sơ Nhân sự 360° · {orgName} · {emp.Code}");

        pdf.AddKpiRow([
            ("Lương gộp ước tính", $"{grossEst:N0} đ", $"Lương CB: {emp.BaseSalary:N0} đ"),
            ("Lương đóng BHXH", $"{insSalary:N0} đ", $"Vùng {emp.WageRegion} · {emp.DependentsCount} NPT"),
            ("Chấm công tháng", $"{attCount} ngày", $"Đi muộn: {lateCount} lượt"),
            ("Phép năm còn lại", $"{emp.LeaveBalanceDays:0.#} ngày", $"Định mức: {emp.AnnualLeaveDays} ngày/năm")
        ]);

        pdf.AddSectionHeading("I. Thông tin Hành chính, Thuế TNCN & BHXH");
        pdf.AddSummaryBox(
            $"Họ và tên: {emp.FullName}   |   Chức vụ: {emp.Position ?? "—"}   |   Phòng ban: {emp.Department?.Name ?? "—"}",
            $"Ngày vào làm: {emp.JoinDate:dd/MM/yyyy}   |   SĐT: {emp.Phone ?? "—"}   |   Email: {emp.Email ?? "—"}",
            $"Mã số thuế (MST): {emp.TaxCode ?? "Chưa cập nhật"}   |   Số sổ BHXH: {emp.SocialInsNo ?? "Chưa cập nhật"}",
            $"Ngân hàng: {emp.BankName ?? "—"}   |   Số tài khoản: {emp.BankAccountNo ?? "—"}");

        pdf.AddSectionHeading("II. Cơ cấu Lương & Phụ cấp");
        var salRows = new List<IReadOnlyList<string>>
        {
            new[] { "Lương cơ bản hợp đồng", $"{emp.BaseSalary:N0} đ", "Lương đóng BHXH/BHYT/BHTN", $"{insSalary:N0} đ" },
            new[] { "Phụ cấp ăn ca (miễn thuế ≤730k)", $"{emp.MealAllowance:N0} đ", "Phụ cấp xăng xe", $"{emp.TransportAllowance:N0} đ" },
            new[] { "Phụ cấp điện thoại", $"{emp.PhoneAllowance:N0} đ", "Phụ cấp trách nhiệm", $"{emp.ResponsibilityAllowance:N0} đ" }
        };
        pdf.AddTable(["Khoản mục", "Mức hưởng", "Khoản mục", "Mức hưởng"],
            [2.0f, 1.3f, 2.0f, 1.3f], salRows, "Chưa có dữ liệu.", [false, true, false, true]);

        pdf.AddSectionHeading($"III. Lịch sử Phiếu lương gần nhất ({payslips.Count} kỳ)");
        var payRows = payslips.Select(l => (IReadOnlyList<string>)[
            l.Run?.Period ?? "—",
            $"{l.PaidDays:0.#}/{l.StandardDays:0.#}",
            $"{(l.GrossPay > 0 ? l.GrossPay : l.BaseSalary + l.Allowance):N0} đ",
            $"{(l.BhxhEmp + l.BhytEmp + l.BhtnEmp):N0} đ",
            $"{l.PitTax:N0} đ",
            $"{l.Net:N0} đ"
        ]).ToList();
        pdf.AddTable(["Kỳ lương", "Công", "Tổng Gross", "BH NLĐ", "Thuế TNCN", "Thực nhận (Net)"],
            [1.0f, 0.9f, 1.3f, 1.1f, 1.1f, 1.3f], payRows, "Chưa phát sinh kỳ bảng lương.", [false, true, true, true, true, true]);

        if (reviews.Count > 0)
        {
            pdf.AddSectionHeading($"IV. Đánh giá Hiệu suất & OKR ({reviews.Count} kỳ)");
            var revRows = reviews.Select(r => (IReadOnlyList<string>)[
                r.Cycle?.Name ?? "—", r.ObjectiveTitle, $"{r.FinalScore:0.#}", r.RatingGrade, Ui.PerfRevSt(r.Status).t
            ]).ToList();
            pdf.AddTable(["Chu kỳ", "Mục tiêu OKR/KPI", "Điểm", "Hạng", "Trạng thái"],
                [1.2f, 2.6f, 0.7f, 0.6f, 1.2f], revRows, "Chưa có đánh giá.", [false, false, true, false, false]);
        }

        pdf.AddSignatureRow("NGƯỜI LẬP HỒ SƠ", "Phòng Nhân sự (HR)", "TRƯỞNG BỘ PHẬN", emp.Department?.Name ?? "Quản lý trực tiếp", "NHÂN VIÊN XÁC NHẬN", emp.FullName);
        return pdf.Finish();
    }

    public async Task<byte[]?> ExportEmployeePayslipPdfAsync(int employeeId, string? period = null)
    {
        var emp = await db.Employees.AsNoTracking()
            .Include(e => e.Department)
            .Include(e => e.Leaves)
            .FirstOrDefaultAsync(e => e.Id == employeeId);
        if (emp == null) return null;

        var org = await db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var lineQuery = db.PayrollLines.AsNoTracking().Include(l => l.Run).Where(l => l.EmployeeId == employeeId);
        PayrollLine? selectedLine = !string.IsNullOrWhiteSpace(period)
            ? await lineQuery.FirstOrDefaultAsync(l => l.Run.Period == period)
            : await lineQuery.OrderByDescending(l => l.Run.Period).FirstOrDefaultAsync();

        var targetPeriod = !string.IsNullOrWhiteSpace(period) ? period : (selectedLine?.Run?.Period ?? VnTime.CurrentPeriod);
        var isClosed = selectedLine?.Run?.Closed ?? false;
        var isEstimated = selectedLine == null;

        PayrollCalcResult est = PayrollCalculator.Calculate(new PayrollCalcInput(
            BaseSalary: emp.BaseSalary,
            InsuranceSalary: emp.InsuranceSalary > 0 ? emp.InsuranceSalary : emp.BaseSalary,
            WageRegion: emp.WageRegion,
            DependentsCount: emp.DependentsCount,
            StandardDays: 26m,
            MealAllowance: emp.MealAllowance,
            TaxableAllowances: emp.TransportAllowance + emp.PhoneAllowance + emp.ResponsibilityAllowance
        ));

        decimal baseProRata = selectedLine?.BaseSalary ?? est.BaseSalaryProRata;
        decimal otPay = selectedLine?.OvertimePay ?? 0m;
        decimal exemptOt = selectedLine?.ExemptOtAmount ?? 0m;
        decimal commission = selectedLine?.CommissionAmount ?? 0m;
        decimal mealAllow = selectedLine != null ? selectedLine.MealAllowance : est.MealAllowance;
        decimal otherAllow = selectedLine != null ? (selectedLine.TaxableAllowances > 0 ? selectedLine.TaxableAllowances : Math.Max(0, selectedLine.Allowance - otPay - commission - mealAllow)) : est.TaxableAllowances;
        decimal grossPay = selectedLine != null && selectedLine.GrossPay > 0 ? selectedLine.GrossPay : (baseProRata + (selectedLine?.Allowance ?? est.AllowanceTotal));

        decimal bhxhEmp = selectedLine?.BhxhEmp ?? est.BhxhEmp;
        decimal bhytEmp = selectedLine?.BhytEmp ?? est.BhytEmp;
        decimal bhtnEmp = selectedLine?.BhtnEmp ?? est.BhtnEmp;
        decimal pitTax = selectedLine?.PitTax ?? est.PitTax;
        decimal totalDed = selectedLine?.Deduction ?? est.Deduction;
        decimal netPay = selectedLine?.Net ?? est.Net;
        decimal paidDays = selectedLine?.PaidDays ?? 26m;
        decimal stdDays = selectedLine?.StandardDays ?? 26m;
        decimal assessable = selectedLine?.AssessableIncome ?? est.AssessableIncome;
        decimal personalDed = selectedLine?.PersonalDeduction ?? est.PersonalDeduction;
        decimal depDed = selectedLine?.DependentDeduction ?? est.DependentDeduction;
        decimal erIns = selectedLine != null ? (selectedLine.BhxhEr + selectedLine.BhytEr + selectedLine.BhtnEr + selectedLine.TradeUnionEr) : est.TotalEmployerIns;

        var attCount = 0;
        var lateCount = 0;
        if (DateTime.TryParseExact(targetPeriod + "-01", "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var mStart))
        {
            var mEnd = mStart.AddMonths(1);
            var atts = await db.Attendances.AsNoTracking()
                .Where(a => a.EmployeeId == employeeId && a.WorkDate >= mStart && a.WorkDate < mEnd)
                .ToListAsync();
            attCount = atts.Count(a => a.Status is AttendanceStatus.Present or AttendanceStatus.Late);
            lateCount = atts.Count(a => a.Status == AttendanceStatus.Late);
        }

        var orgName = org?.Name ?? "MiniHR";
        var nowVn = VnTime.Now;

        using var pdf = new MiniHrPdfWriter(
            orgName.ToUpperInvariant(),
            "PHIẾU LƯƠNG NHÂN VIÊN (CHUẨN VN 2024–2026)",
            $"Hồ sơ lương bảo mật · Kỳ chi trả {targetPeriod}",
            [
                $"Kỳ lương: {targetPeriod}",
                isEstimated ? "Trạng thái: Tạm tính" : (isClosed ? "Trạng thái: Đã chốt sổ" : "Trạng thái: Đang mở"),
                $"Ngày in: {nowVn:dd/MM/yyyy HH:mm}"
            ],
            $"Phiếu lương bảo mật · {orgName} · {emp.Code}");

        pdf.AddSectionHeading("I. Thông tin Nhân viên & Chính sách Bảo hiểm / Thuế");
        pdf.AddSummaryBox(
            $"Mã nhân viên: {emp.Code}   |   Họ và tên: {emp.FullName}   |   Chức vụ: {emp.Position ?? "Nhân viên"}",
            $"Phòng ban: {emp.Department?.Name ?? "—"}   |   MST: {emp.TaxCode ?? "—"}   |   Số sổ BHXH: {emp.SocialInsNo ?? "—"}",
            $"Công tính lương: {paidDays:0.#} / {stdDays:0.#} ngày   |   Vùng lương BHTN: Vùng {emp.WageRegion}   |   Người phụ thuộc: {emp.DependentsCount}",
            $"Tài khoản nhận lương: {emp.BankName ?? "—"} — STK: {emp.BankAccountNo ?? "—"}   |   Phép năm còn: {emp.LeaveBalanceDays:0.#} ngày");

        pdf.AddSectionHeading("II. Chi tiết Thu nhập, Bảo hiểm Bắt buộc & Thuế TNCN");
        var rows = new List<IReadOnlyList<string>>
        {
            new[] { "1", $"Lương cơ bản theo ngày công ({paidDays:0.#}/{stdDays:0.#})", "Thu nhập", $"{baseProRata:N0} đ" },
            new[] { "2", $"Lương làm thêm giờ OT (Miễn thuế phần vượt: {exemptOt:N0} đ)", "Thu nhập", $"{otPay:N0} đ" },
            new[] { "3", "Hoa hồng Kinh doanh / Hiệu suất KTV đã duyệt", "Thu nhập", $"{commission:N0} đ" },
            new[] { "4", "Phụ cấp ăn ca (miễn thuế <= 730k) & Phụ cấp khác", "Thu nhập", $"{mealAllow + otherAllow:N0} đ" },
            new[] { "5", "TỔNG THU NHẬP (GROSS PAY)", "Tổng Gross", $"{grossPay:N0} đ" },
            new[] { "6", "Khấu trừ BHXH (8%) + BHYT (1.5%) + BHTN (1%)", "Khấu trừ", $"-{(bhxhEmp + bhytEmp + bhtnEmp):N0} đ" },
            new[] { "7", $"Giảm trừ gia cảnh: {personalDed + depDed:N0}đ · TN tính thuế: {assessable:N0}đ", "Thuế TNCN", $"-{pitTax:N0} đ" },
            new[] { "8", "TỔNG KHẤU TRỪ (Bảo hiểm + Thuế TNCN + Khác)", "Tổng trừ", $"-{totalDed:N0} đ" }
        };
        pdf.AddTable(["STT", "Khoản mục lương", "Nhóm", "Số tiền (VNĐ)"],
            [0.45f, 3.2f, 1.1f, 1.35f], rows, "Chưa có chi tiết.", [false, false, false, true], boldLastRowIndex: 4);

        pdf.AddHighlightBanner(
            $"THỰC NHẬN KỲ NÀY (NET PAY) · Bằng chữ: {MiniHrPdfWriter.AmountToVietnameseWords(netPay)}",
            $"Chấm công kỳ: {attCount} ngày (Đi muộn: {lateCount}) · DN đóng thêm 23.5%: {erIns:N0} đ",
            $"{netPay:N0} đ");

        if (isEstimated)
        {
            pdf.AddParagraph("Lưu ý: Nhân viên chưa phát sinh dòng lương kỳ này; số liệu đang tạm tính theo Luật BHXH 41/2024 & Thuế TNCN 7 bậc.", italic: true);
        }

        pdf.AddSignatureRow("PHÒNG NHÂN SỰ", "Hoàng Lan Hương", "KẾ TOÁN TRƯỞNG", "Lê Hoàng Cường", "NGƯỜI LAO ĐỘNG", emp.FullName);

        return pdf.Finish();
    }

    public async Task<byte[]> ExportPayrollCostExcelAsync(string? period = null)
    {
        var org = await db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var rep = await hrSvc.GetPayrollCostReportAsync(period);
        using var wb = new XLWorkbook();

        // 1. Chi phí Nhân sự CTC
        var wsLines = wb.Worksheets.Add("Chi phí Nhân sự CTC");
        WriteHeader(wsLines, ["Kỳ", "Mã NV", "Họ tên", "Phòng ban", "Công TT/Chuẩn", "Lương Pro-rata", "OT", "Hoa hồng", "Phụ cấp", "Tổng Gross", "BHXH NLĐ", "BHYT NLĐ", "BHTN NLĐ", "Thuế TNCN", "Thực nhận", "NSDLĐ (23.5%)", "Total CTC"],
            [10, 12, 22, 22, 14, 17, 15, 15, 15, 17, 14, 14, 14, 15, 17, 16, 18]);
        for (int i = 0; i < rep.Lines.Count; i++)
        {
            var l = rep.Lines[i];
            int r = i + 2;
            decimal erIns = l.BhxhEr + l.BhytEr + l.BhtnEr + l.TradeUnionEr;
            wsLines.Cell(r, 1).Value = rep.Period;
            wsLines.Cell(r, 2).Value = l.EmployeeCode;
            wsLines.Cell(r, 3).Value = l.EmployeeName;
            wsLines.Cell(r, 4).Value = l.DeptName;
            wsLines.Cell(r, 5).Value = $"{l.PaidDays:0.#}/{l.StandardDays:0.#}";
            wsLines.Cell(r, 6).Value = l.BaseSalary;
            wsLines.Cell(r, 7).Value = l.OvertimePay;
            wsLines.Cell(r, 8).Value = l.CommissionAmount;
            wsLines.Cell(r, 9).Value = l.MealAllowance + l.TaxableAllowances;
            wsLines.Cell(r, 10).Value = l.GrossPay;
            wsLines.Cell(r, 11).Value = l.BhxhEmp;
            wsLines.Cell(r, 12).Value = l.BhytEmp;
            wsLines.Cell(r, 13).Value = l.BhtnEmp;
            wsLines.Cell(r, 14).Value = l.PitTax;
            wsLines.Cell(r, 15).Value = l.Net;
            wsLines.Cell(r, 16).Value = erIns;
            wsLines.Cell(r, 17).Value = l.TotalEmployerCost;
            for (int c = 6; c <= 17; c++) wsLines.Cell(r, c).Style.NumberFormat.Format = "#,##0";
            wsLines.Cell(r, 15).Style.Font.Bold = true;
            wsLines.Cell(r, 17).Style.Font.Bold = true;
        }

        // 2. Theo Phòng ban
        var wsDept = wb.Worksheets.Add("Theo Phòng ban");
        WriteHeader(wsDept, ["Mã PB", "Tên phòng ban", "Cost Center", "Nhân sự", "Định biên", "Lương Pro-rata", "OT", "Hoa hồng", "Tổng Gross", "DN đóng (23.5%)", "Total CTC", "Thuế TNCN", "Thực nhận"],
            [12, 26, 14, 10, 10, 17, 15, 15, 17, 17, 18, 15, 17]);
        for (int i = 0; i < rep.ByDepartment.Count; i++)
        {
            var d = rep.ByDepartment[i];
            int r = i + 2;
            wsDept.Cell(r, 1).Value = d.DeptCode;
            wsDept.Cell(r, 2).Value = d.DeptName;
            wsDept.Cell(r, 3).Value = d.CostCenterCode;
            wsDept.Cell(r, 4).Value = d.Headcount;
            wsDept.Cell(r, 5).Value = d.BudgetHeadcount;
            wsDept.Cell(r, 6).Value = d.BaseProRata;
            wsDept.Cell(r, 7).Value = d.OvertimePay;
            wsDept.Cell(r, 8).Value = d.Commission;
            wsDept.Cell(r, 9).Value = d.GrossPay;
            wsDept.Cell(r, 10).Value = d.EmployerIns;
            wsDept.Cell(r, 11).Value = d.TotalCtc;
            wsDept.Cell(r, 12).Value = d.TotalPit;
            wsDept.Cell(r, 13).Value = d.TotalNet;
            for (int c = 6; c <= 13; c++) wsDept.Cell(r, c).Style.NumberFormat.Format = "#,##0";
            wsDept.Cell(r, 11).Style.Font.Bold = true;
        }

        // 3. BHXH & Thuế TNCN
        var wsTax = wb.Worksheets.Add("BHXH & Thuế TNCN");
        WriteHeader(wsTax, ["Khoản nộp ngân sách / Bảo hiểm", "Tỷ lệ / Cơ sở", "Số tiền (VNĐ)", "Đơn vị"],
            [36, 26, 20, 20]);
        var taxRows = new (string Name, string Rate, decimal Amt)[]
        {
            ("BHXH người lao động đóng", "8.0% (trần 46.8M)", rep.TotalBhxhEmp),
            ("BHYT người lao động đóng", "1.5% (trần 46.8M)", rep.TotalBhytEmp),
            ("BHTN người lao động đóng", "1.0% (trần 20×LTTV)", rep.TotalBhtnEmp),
            ("BHXH doanh nghiệp đóng", "17.5% (trần 46.8M)", rep.TotalBhxhEr),
            ("BHYT doanh nghiệp đóng", "3.0% (trần 46.8M)", rep.TotalBhytEr),
            ("BHTN doanh nghiệp đóng", "1.0% (trần 20×LTTV)", rep.TotalBhtnEr),
            ("Kinh phí Công đoàn (KPCĐ)", "2.0% quỹ BHXH", rep.TotalTradeUnionEr),
            ("Thuế Thu nhập Cá nhân (TNCN)", "Lũy tiến 7 bậc", rep.TotalPit),
            ("TỔNG NGHĨA VỤ BHXH + KPCĐ + TNCN", "Kỳ " + rep.Period, rep.TotalEmpIns + rep.TotalEmployerIns + rep.TotalPit)
        };
        for (int i = 0; i < taxRows.Length; i++)
        {
            int r = i + 2;
            wsTax.Cell(r, 1).Value = taxRows[i].Name;
            wsTax.Cell(r, 2).Value = taxRows[i].Rate;
            wsTax.Cell(r, 3).Value = taxRows[i].Amt;
            wsTax.Cell(r, 3).Style.NumberFormat.Format = "#,##0";
            wsTax.Cell(r, 4).Value = org?.Name ?? "MiniHR";
            if (i == taxRows.Length - 1) wsTax.Row(r).Style.Font.Bold = true;
        }

        // 4. Theo dõi Trần OT
        var wsOt = wb.Worksheets.Add("Theo dõi Trần OT");
        WriteHeader(wsOt, ["Mã NV", "Nhân viên", "Phòng ban", "Giờ OT tháng", "Trần tháng", "Giờ OT lũy kế năm", "Trần năm", "Cảnh báo"],
            [12, 24, 24, 15, 14, 18, 14, 16]);
        for (int i = 0; i < rep.OtCeilingWatch.Count; i++)
        {
            var o = rep.OtCeilingWatch[i];
            int r = i + 2;
            wsOt.Cell(r, 1).Value = o.EmployeeCode;
            wsOt.Cell(r, 2).Value = o.FullName;
            wsOt.Cell(r, 3).Value = o.DeptName;
            wsOt.Cell(r, 4).Value = o.MonthHours;
            wsOt.Cell(r, 5).Value = o.MonthlyCap;
            wsOt.Cell(r, 6).Value = o.YtdHours;
            wsOt.Cell(r, 7).Value = o.YtdCap;
            wsOt.Cell(r, 8).Value = o.Status;
        }

        // 5. Bảng xếp hạng Hoa hồng
        var wsLb = wb.Worksheets.Add("Bảng xếp hạng Hoa hồng");
        WriteHeader(wsLb, ["Mã NV", "Nhân viên", "Phòng ban", "Mô hình", "Doanh số thuần / Giờ chuẩn", "Hoa hồng (VNĐ)", "Trạng thái"],
            [12, 24, 24, 16, 26, 20, 16]);
        for (int i = 0; i < rep.CommissionLeaderboard.Count; i++)
        {
            var c = rep.CommissionLeaderboard[i];
            int r = i + 2;
            wsLb.Cell(r, 1).Value = c.EmployeeCode;
            wsLb.Cell(r, 2).Value = c.FullName;
            wsLb.Cell(r, 3).Value = c.DeptName;
            wsLb.Cell(r, 4).Value = c.Mode == CommissionMode.Sales ? "Sales / TMĐT" : "KTV Xưởng";
            wsLb.Cell(r, 5).Value = c.MetricValue;
            wsLb.Cell(r, 5).Style.NumberFormat.Format = "#,##0.##";
            wsLb.Cell(r, 6).Value = c.FinalAmount;
            wsLb.Cell(r, 6).Style.NumberFormat.Format = "#,##0";
            wsLb.Cell(r, 7).Value = Ui.CommSt(c.Status).t;
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> ExportPayrollCostPdfAsync(string? period = null)
    {
        var org = await db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var rep = await hrSvc.GetPayrollCostReportAsync(period);
        var orgName = org?.Name ?? "MiniHR";
        var nowVn = VnTime.Now;

        using var pdf = new MiniHrPdfWriter(
            orgName.ToUpperInvariant(),
            $"BÁO CÁO CHI PHÍ NHÂN SỰ (CTC) & THUẾ / BHXH — KỲ {rep.Period}",
            "Total Cost to Company (Gross + 23.5% DN đóng), phân bổ Cost Center & nghĩa vụ ngân sách",
            [
                rep.Closed ? "Trạng thái: Đã chốt sổ" : "Trạng thái: Đang mở",
                $"Ngày xuất: {nowVn:dd/MM/yyyy HH:mm}"
            ],
            $"MiniHR BI · {orgName} · Kỳ {rep.Period}",
            landscape: true);

        pdf.AddKpiRow([
            ("Tổng Gross Pay", $"{rep.TotalGross:N0} đ", $"{rep.EmployeeCount} nhân sự"),
            ("DN đóng 23.5%", $"{rep.TotalEmployerIns:N0} đ", "17.5% BH + 3% YT + 1% TN + 2% CĐ"),
            ("Total CTC", $"{rep.TotalCtc:N0} đ", $"TB {rep.AvgCostPerHead:N0} đ/người"),
            ("Thực nhận & TNCN", $"{rep.TotalNet:N0} đ", $"Thuế TNCN: {rep.TotalPit:N0} đ")
        ]);

        pdf.AddSectionHeading("1. Phân bổ Chi phí Nhân sự (CTC) theo Phòng ban & Cost Center");
        var deptRows = rep.ByDepartment.Select(d => (IReadOnlyList<string>)[
            d.DeptCode, d.DeptName, $"{d.Headcount}/{d.BudgetHeadcount}",
            $"{d.GrossPay:N0}", $"{d.EmployerIns:N0}", $"{d.TotalCtc:N0}", $"{d.TotalNet:N0}"
        ]).ToList();
        pdf.AddTable(["Mã PB", "Phòng ban", "NS / ĐB", "Tổng Gross", "DN 23.5%", "Total CTC", "Thực nhận"],
            [0.8f, 2.0f, 0.8f, 1.2f, 1.1f, 1.3f, 1.2f], deptRows, "Chưa có dữ liệu.",
            [false, false, true, true, true, true, true]);

        pdf.AddSectionHeading("2. Nghĩa vụ Bảo hiểm (BHXH/BHYT/BHTN/KPCĐ) & Thuế TNCN");
        var taxRows = new List<IReadOnlyList<string>>
        {
            new[] { "BHXH (NLĐ 8% / DN 17.5%, trần 46.8M)", $"{rep.TotalBhxhEmp:N0}", $"{rep.TotalBhxhEr:N0}", $"{rep.TotalBhxhEmp + rep.TotalBhxhEr:N0}" },
            new[] { "BHYT (NLĐ 1.5% / DN 3.0%, trần 46.8M)", $"{rep.TotalBhytEmp:N0}", $"{rep.TotalBhytEr:N0}", $"{rep.TotalBhytEmp + rep.TotalBhytEr:N0}" },
            new[] { "BHTN (NLĐ 1.0% / DN 1.0%, trần 20×LTTV vùng)", $"{rep.TotalBhtnEmp:N0}", $"{rep.TotalBhtnEr:N0}", $"{rep.TotalBhtnEmp + rep.TotalBhtnEr:N0}" },
            new[] { "Kinh phí Công đoàn (DN 2.0%)", "0", $"{rep.TotalTradeUnionEr:N0}", $"{rep.TotalTradeUnionEr:N0}" },
            new[] { "Thuế Thu nhập Cá nhân (TNCN lũy tiến 7 bậc)", $"{rep.TotalPit:N0}", "0", $"{rep.TotalPit:N0} đ" }
        };
        pdf.AddTable(["Khoản mục", "NLĐ đóng", "DN đóng", "Tổng nộp"],
            [2.8f, 1.2f, 1.2f, 1.3f], taxRows, "Chưa có dữ liệu.",
            [false, true, true, true], boldLastRowIndex: 4);

        if (rep.CommissionLeaderboard.Count > 0)
        {
            pdf.AddSectionHeading("3. Top Hoa hồng Sales & Hiệu suất KTV Xưởng");
            var lbRows = rep.CommissionLeaderboard.Take(8).Select(c => (IReadOnlyList<string>)[
                c.EmployeeCode, c.FullName, c.DeptName, c.Mode == CommissionMode.Sales ? "Sales/TMĐT" : "KTV Xưởng", $"{c.FinalAmount:N0} đ"
            ]).ToList();
            pdf.AddTable(["Mã NV", "Nhân viên", "Phòng ban", "Mô hình", "Hoa hồng"],
                [0.8f, 1.8f, 1.5f, 1.0f, 1.2f], lbRows, "Chưa có dữ liệu.",
                [false, false, false, false, true]);
        }

        return pdf.Finish();
    }

    public async Task<byte[]?> ExportOfferLetterPdfAsync(int candidateId)
    {
        var cand = await db.Candidates.AsNoTracking()
            .Include(c => c.Requisition).ThenInclude(r => r!.Department)
            .FirstOrDefaultAsync(c => c.Id == candidateId);
        if (cand == null) return null;

        var org = await db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var scorecards = await db.InterviewScorecards.AsNoTracking().Where(s => s.CandidateId == candidateId).OrderBy(s => s.ScheduledAt).ToListAsync();
        var orgName = org?.Name ?? "VinaCore HR";
        decimal grossSalary = cand.OfferedSalary > 0 ? cand.OfferedSalary : (cand.ExpectedSalary > 0 ? cand.ExpectedSalary : cand.Requisition?.SalaryMin ?? 18_000_000m);
        decimal mealAllow = 730_000m;
        decimal transportAllow = 500_000m;
        var calc = PayrollCalculator.Calculate(new PayrollCalcInput(BaseSalary: grossSalary, InsuranceSalary: grossSalary, MealAllowance: mealAllow, TaxableAllowances: transportAllow));
        var nowVn = VnTime.Now;
        var validUntil = cand.OfferValidUntil ?? VnTime.Today.AddDays(7);

        using var pdf = new MiniHrPdfWriter(
            orgName.ToUpperInvariant(),
            "THƯ MỜI NHẬN VIỆC (OFFER LETTER)",
            $"Vị trí: {cand.Requisition?.Title ?? "Chuyên viên"} · Bộ phận: {cand.Requisition?.Department?.Name ?? "—"}",
            [
                $"Mã hồ sơ: {cand.Code}",
                $"Hiệu lực đến: {validUntil:dd/MM/yyyy}",
                $"Ngày phát hành: {nowVn:dd/MM/yyyy}"
            ],
            $"Thư mời nhận việc · {orgName} · {cand.Code}");

        pdf.AddSectionHeading("I. Thông tin Ứng viên & Vị trí Đề xuất");
        pdf.AddSummaryBox(
            $"Ứng viên: {cand.FullName}   |   Email: {cand.Email ?? "—"}   |   SĐT: {cand.Phone ?? "—"}",
            $"Vị trí tuyển dụng: {cand.Requisition?.Title ?? "—"} ({cand.Requisition?.Code ?? "—"})   |   Hình thức: {cand.Requisition?.EmploymentType ?? "Toàn thời gian"}",
            $"Phòng ban trực thuộc: {cand.Requisition?.Department?.Name ?? "—"}   |   Quản lý tuyển dụng: {cand.Requisition?.HiringManagerName ?? "Trưởng bộ phận"}",
            $"Thời gian thử việc: 60 ngày (hưởng 85% lương chính thức hoặc thỏa thuận) · Dự kiến nhận việc: {VnTime.Today.AddDays(10):dd/MM/yyyy}");

        pdf.AddSectionHeading("II. Gói Thu nhập & Phúc lợi (Ước tính Net chuẩn VN 2026)");
        var pkgRows = new List<IReadOnlyList<string>>
        {
            new[] { "1", "Lương gộp chính thức hàng tháng (Base Gross)", $"{grossSalary:N0} đ" },
            new[] { "2", "Phụ cấp ăn trưa (miễn thuế TNCN theo quy chế)", $"{mealAllow:N0} đ" },
            new[] { "3", "Phụ cấp đi lại / điện thoại hàng tháng", $"{transportAllow:N0} đ" },
            new[] { "4", "Tổng thu nhập Gross tháng (chưa gồm thưởng KPI/OT)", $"{grossSalary + mealAllow + transportAllow:N0} đ" },
            new[] { "5", "Bảo hiểm NLĐ đóng (10.5%: BHXH 8% + BHYT 1.5% + BHTN 1%)", $"-{calc.TotalEmpIns:N0} đ" },
            new[] { "6", "Thuế TNCN tạm tính (giảm trừ bản thân 11.000.000 đ)", $"-{calc.PitTax:N0} đ" },
            new[] { "7", "Doanh nghiệp đóng bổ sung (23.5% BHXH/BHYT/BHTN/KPCĐ)", $"+{calc.TotalEmployerIns:N0} đ" }
        };
        pdf.AddTable(["STT", "Khoản mục đãi ngộ", "Giá trị / Tháng"],
            [0.45f, 3.6f, 1.5f], pkgRows, "Chưa có gói lương.", [false, false, true], boldLastRowIndex: 3);

        pdf.AddHighlightBanner(
            $"THU NHẬP THỰC NHẬN DỰ KIẾN (EST. NET) · {MiniHrPdfWriter.AmountToVietnameseWords(calc.Net)}",
            $"Quỹ phép năm: 12 ngày/năm + Bảo hiểm đầy đủ + Khám sức khỏe định kỳ + Lương tháng 13",
            $"{calc.Net:N0} đ");

        if (scorecards.Count > 0)
        {
            pdf.AddSectionHeading("III. Tóm tắt Kết quả Đánh giá Phỏng vấn");
            var scRows = scorecards.Select(s => (IReadOnlyList<string>)[
                s.RoundName, s.InterviewerName, $"{s.OverallScore:0.#}/10", Ui.RecText(s.Recommendation).t, s.Notes ?? "—"
            ]).ToList();
            pdf.AddTable(["Vòng PV", "Người phỏng vấn", "Điểm TB", "Kết luận", "Nhận xét"],
                [1.4f, 1.3f, 0.7f, 1.1f, 2.0f], scRows);
        }

        pdf.AddParagraph($"Vui lòng phản hồi xác nhận nhận việc trước ngày {validUntil:dd/MM/yyyy}. Chúng tôi rất mong được đồng hành cùng {cand.FullName} tại {orgName}.", italic: true);
        pdf.AddSignatureRow("TRƯỞNG PHÒNG NHÂN SỰ", "Hoàng Lan Hương", "GIÁM ĐỐC ĐIỀU HÀNH", "Trịnh Minh Quân", "ỨNG VIÊN XÁC NHẬN", cand.FullName);

        return pdf.Finish();
    }

    public async Task<byte[]> ExportComplianceSummaryExcelAsync(string? period = null)
    {
        var rep = await hrSvc.GetBhxhPitSummaryAsync(period);
        using var wb = new XLWorkbook();

        // 1. D02-LT BHXH
        var wsBh = wb.Worksheets.Add("D02-LT BHXH");
        WriteHeader(wsBh, ["Kỳ", "Mã NV", "Họ và tên", "Phòng ban", "Số sổ BHXH", "Vùng", "Trạng thái D02-LT", "Quỹ đóng BHXH/YT", "Quỹ đóng BHTN", "NLĐ (10.5%)", "DN BH (21.5%)", "KPCĐ (2%)"],
            [10, 12, 22, 22, 16, 8, 22, 18, 18, 16, 16, 14]);
        for (int i = 0; i < rep.Lines.Count; i++)
        {
            var l = rep.Lines[i];
            int r = i + 2;
            wsBh.Cell(r, 1).Value = rep.Period;
            wsBh.Cell(r, 2).Value = l.EmployeeCode;
            wsBh.Cell(r, 3).Value = l.FullName;
            wsBh.Cell(r, 4).Value = l.DeptName;
            wsBh.Cell(r, 5).Value = l.SocialInsNo;
            wsBh.Cell(r, 6).Value = $"Vùng {l.WageRegion}";
            wsBh.Cell(r, 7).Value = l.ChangeType;
            wsBh.Cell(r, 8).Value = l.BhxhBhytBase;
            wsBh.Cell(r, 9).Value = l.BhtnBase;
            wsBh.Cell(r, 10).Value = l.BhxhEmp + l.BhytEmp + l.BhtnEmp;
            wsBh.Cell(r, 11).Value = l.BhxhEr + l.BhytEr + l.BhtnEr;
            wsBh.Cell(r, 12).Value = l.TradeUnionEr;
            for (int c = 8; c <= 12; c++) wsBh.Cell(r, c).Style.NumberFormat.Format = "#,##0";
        }

        // 2. 05/KK-TNCN
        var wsPit = wb.Worksheets.Add("05KK-TNCN Thuế TNCN");
        WriteHeader(wsPit, ["Kỳ", "Mã NV", "Họ và tên", "Mã số thuế", "NPT", "Tổng Gross", "Miễn thuế", "Giảm trừ GC", "TN Tính thuế", "Bậc thuế", "Thuế TNCN khấu trừ"],
            [10, 12, 22, 16, 8, 18, 16, 18, 18, 20, 18]);
        for (int i = 0; i < rep.Lines.Count; i++)
        {
            var l = rep.Lines[i];
            int r = i + 2;
            wsPit.Cell(r, 1).Value = rep.Period;
            wsPit.Cell(r, 2).Value = l.EmployeeCode;
            wsPit.Cell(r, 3).Value = l.FullName;
            wsPit.Cell(r, 4).Value = l.TaxCode;
            wsPit.Cell(r, 5).Value = l.DependentsCount;
            wsPit.Cell(r, 6).Value = l.GrossPay;
            wsPit.Cell(r, 7).Value = l.ExemptIncome;
            wsPit.Cell(r, 8).Value = l.FamilyDeduction;
            wsPit.Cell(r, 9).Value = l.AssessableIncome;
            wsPit.Cell(r, 10).Value = l.PitBracketLabel;
            wsPit.Cell(r, 11).Value = l.PitTax;
            foreach (int c in new[] { 6, 7, 8, 9, 11 }) wsPit.Cell(r, c).Style.NumberFormat.Format = "#,##0";
            wsPit.Cell(r, 11).Style.Font.Bold = true;
        }

        // 3. Phân bố bậc thuế
        var wsDist = wb.Worksheets.Add("Phân bố Bậc thuế");
        WriteHeader(wsDist, ["Bậc thuế", "Mô tả khung", "Số nhân sự", "Tổng TN Tính thuế", "Tổng Thuế TNCN"],
            [12, 28, 14, 22, 20]);
        for (int i = 0; i < rep.BracketDistribution.Count; i++)
        {
            var b = rep.BracketDistribution[i];
            int r = i + 2;
            wsDist.Cell(r, 1).Value = b.Bracket;
            wsDist.Cell(r, 2).Value = b.Label;
            wsDist.Cell(r, 3).Value = b.EmployeeCount;
            wsDist.Cell(r, 4).Value = b.TotalAssessable;
            wsDist.Cell(r, 5).Value = b.TotalTax;
            wsDist.Cell(r, 4).Style.NumberFormat.Format = "#,##0";
            wsDist.Cell(r, 5).Style.NumberFormat.Format = "#,##0";
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> ExportComplianceSummaryPdfAsync(string? period = null)
    {
        var org = await db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var rep = await hrSvc.GetBhxhPitSummaryAsync(period);
        var orgName = org?.Name ?? "MiniHR";

        using var pdf = new MiniHrPdfWriter(
            orgName.ToUpperInvariant(),
            $"BẢNG KÊ BHXH (D02-LT) & THUẾ TNCN (05/KK-TNCN) — KỲ {rep.Period}",
            "Tổng hợp nghĩa vụ BHXH/BHYT/BHTN/KPCĐ & khấu trừ thuế TNCN lũy tiến 7 bậc",
            [
                rep.Closed ? "Trạng thái: Đã chốt sổ" : "Trạng thái: Đang mở",
                $"Ngày xuất: {VnTime.Now:dd/MM/yyyy HH:mm}"
            ],
            $"MiniHR Compliance · {orgName} · Kỳ {rep.Period}",
            landscape: true);

        pdf.AddKpiRow([
            ("Tham gia BHXH", $"{rep.EligibleCount} NV", $"Miễn/Tạm giảm: {rep.ExemptCount} NV"),
            ("BH NLĐ (10.5%)", $"{rep.TotalEmpIns:N0} đ", "8% BHXH + 1.5% YT + 1% TN"),
            ("BH DN + KPCĐ (23.5%)", $"{rep.TotalErIns + rep.TotalTradeUnion:N0} đ", $"KPCĐ 2%: {rep.TotalTradeUnion:N0} đ"),
            ("Thuế TNCN 05/KK", $"{rep.TotalPitTax:N0} đ", $"TNTT: {rep.TotalAssessableIncome:N0} đ")
        ]);

        pdf.AddSectionHeading("1. Phân bố Nhân sự theo Bậc Thuế TNCN (05/KK-TNCN)");
        var distRows = rep.BracketDistribution.Select(b => (IReadOnlyList<string>)[
            $"Bậc {b.Bracket}", b.Label, b.EmployeeCount.ToString(), $"{b.TotalAssessable:N0}", $"{b.TotalTax:N0} đ"
        ]).ToList();
        pdf.AddTable(["Bậc", "Khung thu nhập tính thuế", "Số NV", "Tổng TN Tính thuế", "Tổng Thuế TNCN"],
            [0.8f, 2.4f, 0.8f, 1.5f, 1.5f], distRows, "Chưa có dữ liệu.", [false, false, true, true, true]);

        pdf.AddSectionHeading($"2. Chi tiết Kê khai D02-LT & Khấu trừ Thuế TNCN ({rep.Lines.Count} nhân viên)");
        var lineRows = rep.Lines.Select(l => (IReadOnlyList<string>)[
            l.EmployeeCode, l.FullName, l.SocialInsNo, l.ChangeType,
            $"{l.BhxhBhytBase:N0}", $"{l.BhxhEmp + l.BhytEmp + l.BhtnEmp:N0}",
            $"{l.BhxhEr + l.BhytEr + l.BhtnEr + l.TradeUnionEr:N0}",
            $"{l.AssessableIncome:N0}", $"{l.PitTax:N0} đ"
        ]).ToList();
        pdf.AddTable(["Mã NV", "Nhân viên", "Sổ BHXH", "Biến động D02-LT", "Quỹ BH", "NLĐ 10.5%", "DN 23.5%", "TN Tính thuế", "Thuế TNCN"],
            [0.7f, 1.5f, 0.9f, 1.4f, 1.0f, 1.0f, 1.0f, 1.0f, 1.0f], lineRows, "Chưa có dữ liệu bảng lương kỳ này.",
            [false, false, false, false, true, true, true, true, true]);

        return pdf.Finish();
    }

    public byte[] ExportTableExcel(HrExportTableRequest req)
    {
        var title = string.IsNullOrWhiteSpace(req.Title) ? "Báo cáo Dữ liệu MiniHR" : req.Title.Trim();
        var cols = (req.Columns ?? []).Select(c => new VinaExcelColumn(c, VinaExcelFormat.Text)).ToList();
        if (cols.Count == 0) cols.Add(new VinaExcelColumn("Dữ liệu", VinaExcelFormat.Text));
        var rows = (req.Rows ?? []).Select(r => (IReadOnlyList<object?>)r.Select(ExtractJsonCell).ToList()).ToList();
        return VinaExcelWriter.GenerateSingleSheet(
            string.IsNullOrWhiteSpace(req.SheetName) ? "DuLieuHR" : req.SheetName.Trim(),
            cols,
            rows,
            title,
            $"MiniHR · Xuất ngày {VnTime.Now:dd/MM/yyyy HH:mm}");
    }

    public byte[] ExportTablePdf(HrExportTableRequest req)
    {
        var title = string.IsNullOrWhiteSpace(req.Title) ? "BÁO CÁO DỮ LIỆU MINIHR" : req.Title.Trim();
        var rawCols = req.Columns is { Count: > 0 } ? req.Columns : ["Dữ liệu"];
        var cols = rawCols.Select(c => new VinaPdfColumn(c, 1.0)).ToList();
        var rows = (req.Rows ?? []).Select(r => (IReadOnlyList<string>)r.Select(el => ExtractJsonCell(el)?.ToString() ?? string.Empty).ToList()).ToList();
        return VinaPdfWriter.Generate(new VinaPdfDocumentRequest
        {
            Title = title,
            Subtitle = $"Dữ liệu trực tiếp theo màn hình · Tổng {rows.Count} dòng",
            SystemName = "MiniHR · Human Resources & Payroll VN",
            Landscape = cols.Count > 5,
            Columns = cols,
            Rows = rows
        });
    }

    private static object? ExtractJsonCell(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        JsonValueKind.String => el.GetString() ?? "",
        JsonValueKind.Number => el.TryGetInt64(out var lv) ? lv : el.TryGetDouble(out var dv) ? dv : el.ToString(),
        JsonValueKind.True => "Có",
        JsonValueKind.False => "Không",
        _ => el.ToString()
    };

    private static void WriteHeader(IXLWorksheet ws, string[] headers, double[] widths)
    {
        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml(TealHex);
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Font.Bold = true;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            ws.Column(i + 1).Width = widths[i];
        }
        ws.Row(1).Height = 24;
        ws.SheetView.FreezeRows(1);
    }
}
