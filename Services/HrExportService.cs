using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MiniHR.Data;
using MiniHR.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MiniHR.Services;

public interface IHrExportService
{
    Task<byte[]> ExportExcelAsync();
    Task<byte[]> ExportSummaryPdfAsync();
    Task<byte[]?> ExportEmployeePayslipPdfAsync(int employeeId);
    Task<byte[]> ExportPayrollCostExcelAsync(string? period = null);
    Task<byte[]> ExportPayrollCostPdfAsync(string? period = null);
}

public sealed class HrExportService(AppDbContext db, ITenantContext tenant, IHrService hrSvc) : IHrExportService
{
    public HrExportService(AppDbContext db, ITenantContext tenant) : this(db, tenant, new HrService(db, tenant)) { }

    private static readonly string PdfFont = OperatingSystem.IsLinux() ? "DejaVu Sans" : "Arial";
    private const string TealHex = "#00703C";

    static HrExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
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
        WriteHeader(wsAtt, ["Ngày công", "Mã NV", "Nhân viên", "Giờ vào", "Giờ ra", "Giờ công", "Trạng thái", "Ghi chú"],
            [14, 12, 24, 12, 12, 12, 14, 24]);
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
            wsAtt.Cell(r, 7).Value = a.Status switch
            {
                AttendanceStatus.Present => "Đúng giờ",
                AttendanceStatus.Late => "Đi muộn",
                AttendanceStatus.Absent => "Vắng mặt",
                _ => "Nghỉ phép"
            };
            wsAtt.Cell(r, 8).Value = a.Note ?? "";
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

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9).FontColor(Colors.Grey.Darken4));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text(orgName.ToUpperInvariant()).Bold().FontSize(10).FontColor(TealHex);
                            c.Item().Text("BÁO CÁO NHÂN SỰ & BẢNG LƯƠNG TỔNG HỢP").Bold().FontSize(15).FontColor("#0F172A");
                        });
                        row.ConstantItem(150).AlignRight().Column(c =>
                        {
                            c.Item().Text($"Ngày xuất: {nowVn:dd/MM/yyyy HH:mm}").FontSize(8).FontColor(Colors.Grey.Darken1);
                            c.Item().Text($"Kỳ lương: {lastRun?.Period ?? VnTime.CurrentPeriod}").FontSize(8).FontColor(Colors.Grey.Darken1);
                        });
                    });
                    col.Item().PaddingTop(6).LineHorizontal(1.5f).LineColor(TealHex);
                });

                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(12);

                    col.Item().Row(row =>
                    {
                        row.Spacing(8);
                        SummaryBox(row.RelativeItem(), "Tổng nhân sự", $"{emps.Count} NV", $"Đang làm: {activeCount}");
                        SummaryBox(row.RelativeItem(), "Đang nghỉ phép", $"{onLeaveCount} NV", $"Đơn chờ duyệt: {pendingLeaves}");
                        SummaryBox(row.RelativeItem(), "Số phòng ban", $"{depts.Count} PB", "Cơ cấu tổ chức");
                        SummaryBox(row.RelativeItem(), "Quỹ lương kỳ gần nhất", $"{lastPayrollTotal:N0} đ", lastRun?.Closed == true ? "Đã chốt sổ" : "Đang mở");
                    });

                    col.Item().Text("1. Cơ cấu Quân số & Quỹ lương theo Phòng ban").Bold().FontSize(11).FontColor(TealHex);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(32);
                            c.ConstantColumn(62);
                            c.RelativeColumn(2.2f);
                            c.ConstantColumn(64);
                            c.ConstantColumn(110);
                        });
                        table.Header(h =>
                        {
                            PdfHeaderCell(h, "STT");
                            PdfHeaderCell(h, "Mã PB");
                            PdfHeaderCell(h, "Tên phòng ban");
                            PdfHeaderCell(h, "Quân số", true);
                            PdfHeaderCell(h, "Quỹ lương CB", true);
                        });
                        for (int i = 0; i < depts.Count; i++)
                        {
                            var d = depts[i];
                            var deptEmps = emps.Where(e => e.DepartmentId == d.Id && e.Status == EmpStatus.Active).ToList();
                            var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                            PdfBodyCell(table, (i + 1).ToString(), bg);
                            PdfBodyCell(table, d.Code, bg);
                            PdfBodyCell(table, d.Name, bg);
                            PdfBodyCell(table, $"{deptEmps.Count}/{(d.BudgetHeadcount > 0 ? d.BudgetHeadcount : deptEmps.Count)}", bg, true);
                            PdfBodyCell(table, $"{deptEmps.Sum(x => x.BaseSalary):N0} đ", bg, true);
                        }
                    });

                    col.Item().Text($"2. Danh sách Nhân sự ({emps.Count} nhân viên)").Bold().FontSize(11).FontColor(TealHex);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(58);
                            c.RelativeColumn(1.8f);
                            c.RelativeColumn(1.6f);
                            c.RelativeColumn(1.6f);
                            c.ConstantColumn(86);
                            c.ConstantColumn(68);
                        });
                        table.Header(h =>
                        {
                            PdfHeaderCell(h, "Mã NV");
                            PdfHeaderCell(h, "Họ và tên");
                            PdfHeaderCell(h, "Chức vụ");
                            PdfHeaderCell(h, "Phòng ban");
                            PdfHeaderCell(h, "Lương CB", true);
                            PdfHeaderCell(h, "Trạng thái");
                        });
                        for (int i = 0; i < emps.Count; i++)
                        {
                            var e = emps[i];
                            var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                            PdfBodyCell(table, e.Code, bg);
                            PdfBodyCell(table, e.FullName, bg);
                            PdfBodyCell(table, e.Position ?? "—", bg);
                            PdfBodyCell(table, e.Department?.Name ?? "—", bg);
                            PdfBodyCell(table, $"{e.BaseSalary:N0} đ", bg, true);
                            PdfBodyCell(table, Ui.Emp(e.Status).t, bg);
                        }
                    });

                    if (lastRun != null && lastRun.Lines.Count > 0)
                    {
                        col.Item().Text($"3. Chi tiết Bảng lương Kỳ {lastRun.Period} ({(lastRun.Closed ? "Đã chốt" : "Đang mở")})").Bold().FontSize(11).FontColor(TealHex);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(54);
                                c.RelativeColumn(1.8f);
                                c.ConstantColumn(74);
                                c.ConstantColumn(68);
                                c.ConstantColumn(68);
                                c.ConstantColumn(68);
                                c.ConstantColumn(82);
                            });
                            table.Header(h =>
                            {
                                PdfHeaderCell(h, "Mã NV");
                                PdfHeaderCell(h, "Nhân viên");
                                PdfHeaderCell(h, "Lương CB", true);
                                PdfHeaderCell(h, "OT + HH + PC", true);
                                PdfHeaderCell(h, "BH 10.5%", true);
                                PdfHeaderCell(h, "Thuế TNCN", true);
                                PdfHeaderCell(h, "Thực nhận", true);
                            });
                            var ordered = lastRun.Lines.OrderBy(l => l.EmployeeName).ToList();
                            for (int i = 0; i < ordered.Count; i++)
                            {
                                var l = ordered[i];
                                empMap.TryGetValue(l.EmployeeId, out var emp);
                                var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                                decimal empIns = l.BhxhEmp + l.BhytEmp + l.BhtnEmp;
                                if (empIns == 0 && l.Deduction > 0) empIns = l.Deduction - l.PitTax;
                                PdfBodyCell(table, emp?.Code ?? $"NV{l.EmployeeId:D4}", bg);
                                PdfBodyCell(table, l.EmployeeName, bg);
                                PdfBodyCell(table, $"{l.BaseSalary:N0}", bg, true);
                                PdfBodyCell(table, $"{l.Allowance:N0}", bg, true);
                                PdfBodyCell(table, $"{empIns:N0}", bg, true);
                                PdfBodyCell(table, $"{l.PitTax:N0}", bg, true);
                                PdfBodyCell(table, $"{l.Net:N0} đ", bg, true, true);
                            }
                        });
                    }
                });

                page.Footer().Row(row =>
                {
                    row.RelativeItem().Text($"MiniHR · {orgName}").FontSize(8).FontColor(Colors.Grey.Darken1);
                    row.RelativeItem().AlignRight().Text(x =>
                    {
                        x.Span("Trang ").FontSize(8);
                        x.CurrentPageNumber().FontSize(8);
                        x.Span(" / ").FontSize(8);
                        x.TotalPages().FontSize(8);
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

    public async Task<byte[]?> ExportEmployeePayslipPdfAsync(int employeeId)
    {
        var emp = await db.Employees.AsNoTracking()
            .Include(e => e.Department)
            .Include(e => e.Leaves)
            .FirstOrDefaultAsync(e => e.Id == employeeId);
        if (emp == null) return null;

        var org = await db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var latestLine = await db.PayrollLines.AsNoTracking()
            .Include(l => l.Run)
            .Where(l => l.EmployeeId == employeeId)
            .OrderByDescending(l => l.Run.Period)
            .FirstOrDefaultAsync();

        var period = latestLine?.Run?.Period ?? VnTime.CurrentPeriod;
        var isClosed = latestLine?.Run?.Closed ?? false;
        var isEstimated = latestLine == null;

        PayrollCalcResult est = PayrollCalculator.Calculate(new PayrollCalcInput(
            BaseSalary: emp.BaseSalary,
            InsuranceSalary: emp.InsuranceSalary > 0 ? emp.InsuranceSalary : emp.BaseSalary,
            WageRegion: emp.WageRegion,
            DependentsCount: emp.DependentsCount,
            StandardDays: 26m,
            MealAllowance: emp.MealAllowance,
            TaxableAllowances: emp.TransportAllowance + emp.PhoneAllowance + emp.ResponsibilityAllowance
        ));

        decimal baseProRata = latestLine?.BaseSalary ?? est.BaseSalaryProRata;
        decimal otPay = latestLine?.OvertimePay ?? 0m;
        decimal exemptOt = latestLine?.ExemptOtAmount ?? 0m;
        decimal commission = latestLine?.CommissionAmount ?? 0m;
        decimal mealAllow = latestLine != null ? latestLine.MealAllowance : est.MealAllowance;
        decimal otherAllow = latestLine != null ? (latestLine.TaxableAllowances > 0 ? latestLine.TaxableAllowances : Math.Max(0, latestLine.Allowance - otPay - commission - mealAllow)) : est.TaxableAllowances;
        decimal grossPay = latestLine != null && latestLine.GrossPay > 0 ? latestLine.GrossPay : (baseProRata + (latestLine?.Allowance ?? est.AllowanceTotal));

        decimal bhxhEmp = latestLine?.BhxhEmp ?? est.BhxhEmp;
        decimal bhytEmp = latestLine?.BhytEmp ?? est.BhytEmp;
        decimal bhtnEmp = latestLine?.BhtnEmp ?? est.BhtnEmp;
        decimal pitTax = latestLine?.PitTax ?? est.PitTax;
        decimal totalDed = latestLine?.Deduction ?? est.Deduction;
        decimal netPay = latestLine?.Net ?? est.Net;
        decimal paidDays = latestLine?.PaidDays ?? 26m;
        decimal stdDays = latestLine?.StandardDays ?? 26m;
        decimal assessable = latestLine?.AssessableIncome ?? est.AssessableIncome;
        decimal personalDed = latestLine?.PersonalDeduction ?? est.PersonalDeduction;
        decimal depDed = latestLine?.DependentDeduction ?? est.DependentDeduction;
        decimal erIns = latestLine != null ? (latestLine.BhxhEr + latestLine.BhytEr + latestLine.BhtnEr + latestLine.TradeUnionEr) : est.TotalEmployerIns;

        var attCount = 0;
        var lateCount = 0;
        if (DateTime.TryParseExact(period + "-01", "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var mStart))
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

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(26);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9.5f).FontColor("#0F172A"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text(orgName.ToUpperInvariant()).Bold().FontSize(10).FontColor(TealHex);
                            c.Item().Text("PHIẾU LƯƠNG NHÂN VIÊN (CHUẨN VN 2024–2026)").Bold().FontSize(15).FontColor("#0F172A");
                        });
                        row.ConstantItem(165).AlignRight().Column(c =>
                        {
                            c.Item().Text($"Kỳ lương: {period}").Bold().FontSize(10).FontColor(TealHex);
                            c.Item().Text(isEstimated ? "Trạng thái: Tạm tính" : (isClosed ? "Trạng thái: Đã chốt sổ" : "Trạng thái: Đang mở")).FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                            c.Item().Text($"Ngày in: {nowVn:dd/MM/yyyy HH:mm}").FontSize(8).FontColor(Colors.Grey.Darken1);
                        });
                    });
                    col.Item().PaddingTop(8).LineHorizontal(1.5f).LineColor(TealHex);
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(11);

                    col.Item().Border(1).BorderColor("#CBD5E1").Background("#F8FAFC").Padding(11).Column(info =>
                    {
                        info.Spacing(4);
                        info.Item().Text("THÔNG TIN NHÂN VIÊN & CHÍNH SÁCH ÁP DỤNG").Bold().FontSize(9.5f).FontColor(TealHex);
                        info.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"Mã nhân viên: {emp.Code}").Bold();
                            r.RelativeItem().Text($"Họ và tên: {emp.FullName}").Bold();
                        });
                        info.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"Phòng ban: {emp.Department?.Name ?? "—"}");
                            r.RelativeItem().Text($"Chức vụ: {emp.Position ?? "Nhân viên"}");
                        });
                        info.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"Công tính lương: {paidDays:0.#} / {stdDays:0.#} ngày");
                            r.RelativeItem().Text($"Người phụ thuộc: {emp.DependentsCount} · Vùng lương: {emp.WageRegion}");
                        });
                        info.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"Ngân hàng: {emp.BankName ?? "—"} ({emp.BankAccountNo ?? "—"})");
                            r.RelativeItem().Text($"Phép năm còn lại: {emp.LeaveBalanceDays:0.#} ngày");
                        });
                    });

                    col.Item().Text("CHI TIẾT THU NHẬP, BẢO HIỂM & THUẾ TNCN").Bold().FontSize(10.5f).FontColor(TealHex);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(32);
                            c.RelativeColumn(3.1f);
                            c.RelativeColumn(1.2f);
                            c.ConstantColumn(125);
                        });
                        table.Header(h =>
                        {
                            PdfHeaderCell(h, "STT");
                            PdfHeaderCell(h, "Khoản mục lương");
                            PdfHeaderCell(h, "Nhóm");
                            PdfHeaderCell(h, "Số tiền (VNĐ)", true);
                        });

                        PdfBodyCell(table, "1", "#FFFFFF");
                        PdfBodyCell(table, $"Lương cơ bản theo ngày công ({paidDays:0.#}/{stdDays:0.#})", "#FFFFFF");
                        PdfBodyCell(table, "Thu nhập", "#FFFFFF");
                        PdfBodyCell(table, $"{baseProRata:N0} đ", "#FFFFFF", true);

                        PdfBodyCell(table, "2", "#F8FAFC");
                        PdfBodyCell(table, $"Lương làm thêm giờ OT (Miễn thuế phần vượt: {exemptOt:N0} đ)", "#F8FAFC");
                        PdfBodyCell(table, "Thu nhập", "#F8FAFC");
                        PdfBodyCell(table, $"{otPay:N0} đ", "#F8FAFC", true);

                        PdfBodyCell(table, "3", "#FFFFFF");
                        PdfBodyCell(table, "Hoa hồng Kinh doanh / Hiệu suất KTV đã duyệt", "#FFFFFF");
                        PdfBodyCell(table, "Thu nhập", "#FFFFFF");
                        PdfBodyCell(table, $"{commission:N0} đ", "#FFFFFF", true);

                        PdfBodyCell(table, "4", "#F8FAFC");
                        PdfBodyCell(table, "Phụ cấp ăn ca (miễn thuế ≤ 730k) & Phụ cấp khác", "#F8FAFC");
                        PdfBodyCell(table, "Thu nhập", "#F8FAFC");
                        PdfBodyCell(table, $"{mealAllow + otherAllow:N0} đ", "#F8FAFC", true);

                        PdfBodyCell(table, "5", "#F0FDF4");
                        PdfBodyCell(table, "TỔNG THU NHẬP (GROSS PAY)", "#F0FDF4", false, true);
                        PdfBodyCell(table, "Tổng cộng", "#F0FDF4", false, true);
                        PdfBodyCell(table, $"{grossPay:N0} đ", "#F0FDF4", true, true);

                        PdfBodyCell(table, "6", "#FFFFFF");
                        PdfBodyCell(table, "Khấu trừ BHXH (8%) + BHYT (1.5%) + BHTN (1%)", "#FFFFFF");
                        PdfBodyCell(table, "Khấu trừ", "#FFFFFF");
                        PdfBodyCell(table, $"-{(bhxhEmp + bhytEmp + bhtnEmp):N0} đ", "#FFFFFF", true);

                        PdfBodyCell(table, "7", "#F8FAFC");
                        PdfBodyCell(table, $"Giảm trừ gia cảnh: {personalDed + depDed:N0}đ · TN tính thuế: {assessable:N0}đ", "#F8FAFC");
                        PdfBodyCell(table, "Thông tin thuế", "#F8FAFC");
                        PdfBodyCell(table, $"{pitTax:N0} đ (TNCN)", "#F8FAFC", true);

                        PdfBodyCell(table, "8", "#FFFFFF");
                        PdfBodyCell(table, "Tổng khấu trừ (BH bắt buộc + Thuế TNCN + Khác)", "#FFFFFF", false, true);
                        PdfBodyCell(table, "Khấu trừ", "#FFFFFF", false, true);
                        PdfBodyCell(table, $"-{totalDed:N0} đ", "#FFFFFF", true, true);
                    });

                    col.Item().Border(1.5f).BorderColor(TealHex).Background("#ECFDF5").Padding(12).Row(r =>
                    {
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text("THỰC NHẬN KỲ NÀY (NET PAY)").Bold().FontSize(10.5f).FontColor(TealHex);
                            c.Item().Text($"Chấm công kỳ: {attCount} ngày (Đi muộn: {lateCount}) · DN đóng thêm 23.5%: {erIns:N0} đ").FontSize(8.2f).FontColor(Colors.Grey.Darken2);
                        });
                        r.ConstantItem(180).AlignRight().AlignMiddle().Text($"{netPay:N0} đ").Bold().FontSize(15).FontColor(TealHex);
                    });

                    if (isEstimated)
                    {
                        col.Item().Text("Lưu ý: Nhân viên chưa có kỳ bảng lương phát sinh; số liệu đang tạm tính theo quy định BHXH 2024–2026 & Thuế TNCN 7 bậc.")
                            .Italic().FontSize(8.5f).FontColor(Colors.Grey.Darken2);
                    }

                    col.Item().PaddingTop(18).Row(r =>
                    {
                        r.RelativeItem().AlignCenter().Column(c =>
                        {
                            c.Item().Text("PHÒNG NHÂN SỰ / KẾ TOÁN").Bold().FontSize(9);
                            c.Item().Text("(Ký và ghi rõ họ tên)").FontSize(8).FontColor(Colors.Grey.Darken1);
                            c.Item().PaddingTop(38).Text("........................................").FontSize(8.5f);
                        });
                        r.RelativeItem().AlignCenter().Column(c =>
                        {
                            c.Item().Text("NGƯỜI LAO ĐỘNG XÁC NHẬN").Bold().FontSize(9);
                            c.Item().Text("(Ký và ghi rõ họ tên)").FontSize(8).FontColor(Colors.Grey.Darken1);
                            c.Item().PaddingTop(38).Text(emp.FullName).Bold().FontSize(9);
                        });
                    });
                });

                page.Footer().Row(row =>
                {
                    row.RelativeItem().Text($"Phiếu lương bảo mật · {orgName}").FontSize(8).FontColor(Colors.Grey.Darken1);
                    row.RelativeItem().AlignRight().Text(x =>
                    {
                        x.Span("Trang ").FontSize(8);
                        x.CurrentPageNumber().FontSize(8);
                        x.Span(" / ").FontSize(8);
                        x.TotalPages().FontSize(8);
                    });
                });
            });
        });

        return doc.GeneratePdf();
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

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(8.8f).FontColor(Colors.Grey.Darken4));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text(orgName.ToUpperInvariant()).Bold().FontSize(9.5f).FontColor(TealHex);
                            c.Item().Text($"BÁO CÁO CHI PHÍ NHÂN SỰ (CTC) & THUẾ / BHXH — KỲ {rep.Period}").Bold().FontSize(14).FontColor("#0F172A");
                        });
                        row.ConstantItem(150).AlignRight().Column(c =>
                        {
                            c.Item().Text($"Ngày xuất: {nowVn:dd/MM/yyyy HH:mm}").FontSize(8).FontColor(Colors.Grey.Darken1);
                            c.Item().Text(rep.Closed ? "Trạng thái: Đã chốt sổ" : "Trạng thái: Đang mở").FontSize(8).FontColor(Colors.Grey.Darken1);
                        });
                    });
                    col.Item().PaddingTop(6).LineHorizontal(1.5f).LineColor(TealHex);
                });

                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(11);

                    col.Item().Row(row =>
                    {
                        row.Spacing(8);
                        SummaryBox(row.RelativeItem(), "Tổng Gross Pay", $"{rep.TotalGross:N0} đ", $"{rep.EmployeeCount} nhân sự");
                        SummaryBox(row.RelativeItem(), "DN đóng 23.5%", $"{rep.TotalEmployerIns:N0} đ", "17.5% BHXH + 3% YT + 1% TN + 2% CĐ");
                        SummaryBox(row.RelativeItem(), "Total Cost to Company", $"{rep.TotalCtc:N0} đ", $"TB {rep.AvgCostPerHead:N0} đ/người");
                        SummaryBox(row.RelativeItem(), "Thực nhận (Net) & TNCN", $"{rep.TotalNet:N0} đ", $"Thuế TNCN: {rep.TotalPit:N0} đ");
                    });

                    col.Item().Text("1. Phân bổ Chi phí Nhân sự (CTC) theo Phòng ban & Cost Center").Bold().FontSize(10.5f).FontColor(TealHex);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(50);
                            c.RelativeColumn(1.8f);
                            c.ConstantColumn(56);
                            c.ConstantColumn(82);
                            c.ConstantColumn(74);
                            c.ConstantColumn(84);
                            c.ConstantColumn(78);
                        });
                        table.Header(h =>
                        {
                            PdfHeaderCell(h, "Mã PB");
                            PdfHeaderCell(h, "Phòng ban");
                            PdfHeaderCell(h, "NS / ĐB", true);
                            PdfHeaderCell(h, "Tổng Gross", true);
                            PdfHeaderCell(h, "DN 23.5%", true);
                            PdfHeaderCell(h, "Total CTC", true);
                            PdfHeaderCell(h, "Thực nhận", true);
                        });
                        for (int i = 0; i < rep.ByDepartment.Count; i++)
                        {
                            var d = rep.ByDepartment[i];
                            var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                            PdfBodyCell(table, d.DeptCode, bg);
                            PdfBodyCell(table, d.DeptName, bg);
                            PdfBodyCell(table, $"{d.Headcount}/{d.BudgetHeadcount}", bg, true);
                            PdfBodyCell(table, $"{d.GrossPay:N0}", bg, true);
                            PdfBodyCell(table, $"{d.EmployerIns:N0}", bg, true);
                            PdfBodyCell(table, $"{d.TotalCtc:N0}", bg, true, true);
                            PdfBodyCell(table, $"{d.TotalNet:N0}", bg, true);
                        }
                    });

                    col.Item().Text("2. Nghĩa vụ Bảo hiểm (BHXH/BHYT/BHTN/KPCĐ) & Thuế TNCN").Bold().FontSize(10.5f).FontColor(TealHex);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(2f);
                            c.ConstantColumn(90);
                            c.ConstantColumn(95);
                            c.ConstantColumn(95);
                        });
                        table.Header(h =>
                        {
                            PdfHeaderCell(h, "Khoản mục");
                            PdfHeaderCell(h, "NLĐ đóng", true);
                            PdfHeaderCell(h, "DN đóng", true);
                            PdfHeaderCell(h, "Tổng nộp", true);
                        });
                        PdfBodyCell(table, "BHXH (NLĐ 8% / DN 17.5%, trần 46.8M)", "#FFFFFF");
                        PdfBodyCell(table, $"{rep.TotalBhxhEmp:N0}", "#FFFFFF", true);
                        PdfBodyCell(table, $"{rep.TotalBhxhEr:N0}", "#FFFFFF", true);
                        PdfBodyCell(table, $"{rep.TotalBhxhEmp + rep.TotalBhxhEr:N0}", "#FFFFFF", true);

                        PdfBodyCell(table, "BHYT (NLĐ 1.5% / DN 3.0%, trần 46.8M)", "#F8FAFC");
                        PdfBodyCell(table, $"{rep.TotalBhytEmp:N0}", "#F8FAFC", true);
                        PdfBodyCell(table, $"{rep.TotalBhytEr:N0}", "#F8FAFC", true);
                        PdfBodyCell(table, $"{rep.TotalBhytEmp + rep.TotalBhytEr:N0}", "#F8FAFC", true);

                        PdfBodyCell(table, "BHTN (NLĐ 1.0% / DN 1.0%, trần 20×LTTV vùng)", "#FFFFFF");
                        PdfBodyCell(table, $"{rep.TotalBhtnEmp:N0}", "#FFFFFF", true);
                        PdfBodyCell(table, $"{rep.TotalBhtnEr:N0}", "#FFFFFF", true);
                        PdfBodyCell(table, $"{rep.TotalBhtnEmp + rep.TotalBhtnEr:N0}", "#FFFFFF", true);

                        PdfBodyCell(table, "Kinh phí Công đoàn (DN 2.0%)", "#F8FAFC");
                        PdfBodyCell(table, "0", "#F8FAFC", true);
                        PdfBodyCell(table, $"{rep.TotalTradeUnionEr:N0}", "#F8FAFC", true);
                        PdfBodyCell(table, $"{rep.TotalTradeUnionEr:N0}", "#F8FAFC", true);

                        PdfBodyCell(table, "Thuế Thu nhập Cá nhân (TNCN lũy tiến 7 bậc)", "#ECFDF5", false, true);
                        PdfBodyCell(table, $"{rep.TotalPit:N0}", "#ECFDF5", true, true);
                        PdfBodyCell(table, "0", "#ECFDF5", true, true);
                        PdfBodyCell(table, $"{rep.TotalPit:N0} đ", "#ECFDF5", true, true);
                    });

                    if (rep.CommissionLeaderboard.Count > 0)
                    {
                        col.Item().Text("3. Top Hoa hồng Sales & Hiệu suất KTV Xưởng").Bold().FontSize(10.5f).FontColor(TealHex);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(55);
                                c.RelativeColumn(1.8f);
                                c.RelativeColumn(1.5f);
                                c.ConstantColumn(75);
                                c.ConstantColumn(95);
                            });
                            table.Header(h =>
                            {
                                PdfHeaderCell(h, "Mã NV");
                                PdfHeaderCell(h, "Nhân viên");
                                PdfHeaderCell(h, "Phòng ban");
                                PdfHeaderCell(h, "Mô hình");
                                PdfHeaderCell(h, "Hoa hồng", true);
                            });
                            var top = rep.CommissionLeaderboard.Take(8).ToList();
                            for (int i = 0; i < top.Count; i++)
                            {
                                var c = top[i];
                                var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                                PdfBodyCell(table, c.EmployeeCode, bg);
                                PdfBodyCell(table, c.FullName, bg);
                                PdfBodyCell(table, c.DeptName, bg);
                                PdfBodyCell(table, c.Mode == CommissionMode.Sales ? "Sales/TMĐT" : "KTV Xưởng", bg);
                                PdfBodyCell(table, $"{c.FinalAmount:N0} đ", bg, true, true);
                            }
                        });
                    }
                });

                page.Footer().Row(row =>
                {
                    row.RelativeItem().Text($"MiniHR BI · {orgName}").FontSize(8).FontColor(Colors.Grey.Darken1);
                    row.RelativeItem().AlignRight().Text(x =>
                    {
                        x.Span("Trang ").FontSize(8);
                        x.CurrentPageNumber().FontSize(8);
                        x.Span(" / ").FontSize(8);
                        x.TotalPages().FontSize(8);
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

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

    private static void SummaryBox(IContainer container, string label, string value, string sub)
    {
        container.Border(1).BorderColor("#CBD5E1").Background("#F8FAFC").Padding(8).Column(c =>
        {
            c.Item().Text(label).FontSize(8).FontColor(Colors.Grey.Darken2);
            c.Item().Text(value).Bold().FontSize(11.5f).FontColor(TealHex);
            c.Item().Text(sub).FontSize(7.5f).FontColor(Colors.Grey.Darken1);
        });
    }

    private static void PdfHeaderCell(TableCellDescriptor h, string text, bool right = false)
    {
        var cell = h.Cell().Background(TealHex).PaddingVertical(5).PaddingHorizontal(6);
        var txt = right ? cell.AlignRight().Text(text) : cell.Text(text);
        txt.Bold().FontSize(8.2f).FontColor(Colors.White);
    }

    private static void PdfBodyCell(TableDescriptor t, string text, string bg, bool right = false, bool bold = false)
    {
        var cell = t.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").PaddingVertical(4).PaddingHorizontal(6);
        var txt = right ? cell.AlignRight().Text(text) : cell.Text(text);
        txt.FontSize(8.2f);
        if (bold) txt.Bold();
    }
}
