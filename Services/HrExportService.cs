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
}

public sealed class HrExportService(AppDbContext db, ITenantContext tenant) : IHrExportService
{
    private static readonly string PdfFont = OperatingSystem.IsLinux() ? "DejaVu Sans" : "Arial";
    private const string TealHex = "#0F766E";

    static HrExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public async Task<byte[]> ExportExcelAsync()
    {
        var org = await db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var depts = await db.Departments.AsNoTracking().OrderBy(d => d.Code).ToListAsync();
        var emps = await db.Employees.AsNoTracking().Include(e => e.Department).OrderBy(e => e.Code).ToListAsync();
        var leaves = await db.Leaves.AsNoTracking().Include(l => l.Employee).OrderByDescending(l => l.CreatedAt).ToListAsync();
        var runs = await db.PayrollRuns.AsNoTracking().Include(r => r.Lines).OrderByDescending(r => r.Period).ToListAsync();
        var attendances = await db.Attendances.AsNoTracking().OrderByDescending(a => a.WorkDate).ThenBy(a => a.EmployeeName).Take(500).ToListAsync();

        var empMap = emps.ToDictionary(e => e.Id);

        using var wb = new XLWorkbook();

        // 1. Nhân viên
        var wsEmp = wb.Worksheets.Add("Nhân viên");
        WriteHeader(wsEmp, ["STT", "Mã NV", "Họ và tên", "Chức vụ", "Phòng ban", "Điện thoại", "Email", "Ngày vào làm", "Lương cơ bản", "Phép năm còn", "Trạng thái"],
            [6, 12, 24, 24, 24, 15, 26, 14, 18, 14, 15]);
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
            wsEmp.Cell(r, 10).Value = e.AnnualLeaveDays;
            wsEmp.Cell(r, 11).Value = Ui.Emp(e.Status).t;
        }

        // 2. Phòng ban
        var wsDept = wb.Worksheets.Add("Phòng ban");
        WriteHeader(wsDept, ["STT", "Mã PB", "Tên phòng ban", "Đơn vị", "Quân số đang làm", "Tổng nhân sự", "Quỹ lương cơ bản"],
            [6, 12, 28, 24, 18, 15, 20]);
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
            wsDept.Cell(r, 4).Value = org?.Name ?? "MiniHR";
            wsDept.Cell(r, 5).Value = activeCount;
            wsDept.Cell(r, 6).Value = deptEmps.Count;
            wsDept.Cell(r, 7).Value = salarySum;
            wsDept.Cell(r, 7).Style.NumberFormat.Format = "#,##0";
        }

        // 3. Nghỉ phép
        var wsLeave = wb.Worksheets.Add("Nghỉ phép");
        WriteHeader(wsLeave, ["STT", "Mã NV", "Nhân viên", "Loại phép", "Từ ngày", "Đến ngày", "Số ngày", "Lý do", "Trạng thái", "Ngày gửi"],
            [6, 12, 24, 15, 14, 14, 10, 30, 14, 16]);
        for (int i = 0; i < leaves.Count; i++)
        {
            var l = leaves[i];
            var r = i + 2;
            wsLeave.Cell(r, 1).Value = i + 1;
            wsLeave.Cell(r, 2).Value = l.Employee?.Code ?? "";
            wsLeave.Cell(r, 3).Value = l.Employee?.FullName ?? "";
            wsLeave.Cell(r, 4).Value = Ui.Leave(l.Type);
            wsLeave.Cell(r, 5).Value = l.FromDate.ToString("dd/MM/yyyy");
            wsLeave.Cell(r, 6).Value = l.ToDate.ToString("dd/MM/yyyy");
            wsLeave.Cell(r, 7).Value = l.Days;
            wsLeave.Cell(r, 8).Value = l.Reason ?? "";
            wsLeave.Cell(r, 9).Value = Ui.LeaveSt(l.Status).t;
            wsLeave.Cell(r, 10).Value = l.CreatedAt.ToString("dd/MM/yyyy HH:mm");
        }

        // 4. Bảng lương
        var wsPay = wb.Worksheets.Add("Bảng lương");
        WriteHeader(wsPay, ["Kỳ lương", "Trạng thái kỳ", "Mã NV", "Nhân viên", "Lương cơ bản", "Phụ cấp / Thưởng", "Khấu trừ", "Thực nhận"],
            [12, 15, 12, 24, 18, 18, 18, 18]);
        int pr = 2;
        foreach (var run in runs)
        {
            foreach (var line in run.Lines.OrderBy(l => l.EmployeeName))
            {
                empMap.TryGetValue(line.EmployeeId, out var emp);
                wsPay.Cell(pr, 1).Value = run.Period;
                wsPay.Cell(pr, 2).Value = run.Closed ? "Đã chốt" : "Đang mở";
                wsPay.Cell(pr, 3).Value = emp?.Code ?? $"NV{line.EmployeeId:D4}";
                wsPay.Cell(pr, 4).Value = line.EmployeeName;
                wsPay.Cell(pr, 5).Value = line.BaseSalary;
                wsPay.Cell(pr, 5).Style.NumberFormat.Format = "#,##0";
                wsPay.Cell(pr, 6).Value = line.Allowance;
                wsPay.Cell(pr, 6).Style.NumberFormat.Format = "#,##0";
                wsPay.Cell(pr, 7).Value = line.Deduction;
                wsPay.Cell(pr, 7).Style.NumberFormat.Format = "#,##0";
                wsPay.Cell(pr, 8).Value = line.Net;
                wsPay.Cell(pr, 8).Style.NumberFormat.Format = "#,##0";
                wsPay.Cell(pr, 8).Style.Font.Bold = true;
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

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> ExportSummaryPdfAsync()
    {
        var org = await db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var depts = await db.Departments.AsNoTracking().OrderBy(d => d.Code).ToListAsync();
        var emps = await db.Employees.AsNoTracking().Include(e => e.Department).OrderBy(e => e.Code).ToListAsync();
        var pendingLeaves = await db.Leaves.AsNoTracking().CountAsync(l => l.Status == LeaveStatus.Pending);
        var lastRun = await db.PayrollRuns.AsNoTracking().Include(r => r.Lines).OrderByDescending(r => r.Period).FirstOrDefaultAsync();

        var orgName = org?.Name ?? "Hệ thống Nhân sự MiniHR";
        var activeCount = emps.Count(e => e.Status == EmpStatus.Active);
        var onLeaveCount = emps.Count(e => e.Status == EmpStatus.OnLeave);
        var lastPayrollTotal = lastRun?.Total ?? 0m;
        var empMap = emps.ToDictionary(e => e.Id);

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
                            c.Item().Text($"Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8).FontColor(Colors.Grey.Darken1);
                            c.Item().Text($"Kỳ lương: {lastRun?.Period ?? DateTime.Today.ToString("yyyy-MM")}").FontSize(8).FontColor(Colors.Grey.Darken1);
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
                            PdfBodyCell(table, deptEmps.Count.ToString(), bg, true);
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
                                c.ConstantColumn(58);
                                c.RelativeColumn(2f);
                                c.ConstantColumn(80);
                                c.ConstantColumn(70);
                                c.ConstantColumn(75);
                                c.ConstantColumn(88);
                            });
                            table.Header(h =>
                            {
                                PdfHeaderCell(h, "Mã NV");
                                PdfHeaderCell(h, "Nhân viên");
                                PdfHeaderCell(h, "Lương CB", true);
                                PdfHeaderCell(h, "Phụ cấp", true);
                                PdfHeaderCell(h, "Khấu trừ", true);
                                PdfHeaderCell(h, "Thực nhận", true);
                            });
                            var ordered = lastRun.Lines.OrderBy(l => l.EmployeeName).ToList();
                            for (int i = 0; i < ordered.Count; i++)
                            {
                                var l = ordered[i];
                                empMap.TryGetValue(l.EmployeeId, out var emp);
                                var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                                PdfBodyCell(table, emp?.Code ?? $"NV{l.EmployeeId:D4}", bg);
                                PdfBodyCell(table, l.EmployeeName, bg);
                                PdfBodyCell(table, $"{l.BaseSalary:N0}", bg, true);
                                PdfBodyCell(table, $"{l.Allowance:N0}", bg, true);
                                PdfBodyCell(table, $"{l.Deduction:N0}", bg, true);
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

        var period = latestLine?.Run?.Period ?? DateTime.Today.ToString("yyyy-MM");
        var isClosed = latestLine?.Run?.Closed ?? false;
        var baseSalary = latestLine?.BaseSalary ?? emp.BaseSalary;
        var allowance = latestLine?.Allowance ?? 0m;
        var deduction = latestLine?.Deduction ?? Math.Round(emp.BaseSalary * 0.105m, 0);
        var net = latestLine?.Net ?? (baseSalary + allowance - deduction);
        var isEstimated = latestLine == null;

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

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9.5f).FontColor("#0F172A"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text(orgName.ToUpperInvariant()).Bold().FontSize(10).FontColor(TealHex);
                            c.Item().Text("PHIẾU LƯƠNG NHÂN VIÊN (PAYSLIP)").Bold().FontSize(16).FontColor("#0F172A");
                        });
                        row.ConstantItem(160).AlignRight().Column(c =>
                        {
                            c.Item().Text($"Kỳ lương: {period}").Bold().FontSize(10).FontColor(TealHex);
                            c.Item().Text(isEstimated ? "Trạng thái: Tạm tính" : (isClosed ? "Trạng thái: Đã chốt sổ" : "Trạng thái: Đang mở")).FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                            c.Item().Text($"Ngày in: {DateTime.Now:dd/MM/yyyy}").FontSize(8).FontColor(Colors.Grey.Darken1);
                        });
                    });
                    col.Item().PaddingTop(8).LineHorizontal(1.5f).LineColor(TealHex);
                });

                page.Content().PaddingVertical(14).Column(col =>
                {
                    col.Spacing(14);

                    col.Item().Border(1).BorderColor("#CBD5E1").Background("#F8FAFC").Padding(12).Column(info =>
                    {
                        info.Spacing(5);
                        info.Item().Text("THÔNG TIN NHÂN VIÊN").Bold().FontSize(9.5f).FontColor(TealHex);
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
                            r.RelativeItem().Text($"Ngày vào làm: {emp.JoinDate:dd/MM/yyyy}");
                            r.RelativeItem().Text($"Phép năm còn lại: {emp.AnnualLeaveDays} ngày");
                        });
                        info.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"Điện thoại: {emp.Phone ?? "—"}");
                            r.RelativeItem().Text($"Email: {emp.Email ?? "—"}");
                        });
                    });

                    col.Item().Text("CHI TIẾT THU NHẬP & KHẤU TRỪ").Bold().FontSize(10.5f).FontColor(TealHex);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(36);
                            c.RelativeColumn(3f);
                            c.RelativeColumn(1.4f);
                            c.ConstantColumn(130);
                        });
                        table.Header(h =>
                        {
                            PdfHeaderCell(h, "STT");
                            PdfHeaderCell(h, "Khoản mục lương");
                            PdfHeaderCell(h, "Phân loại");
                            PdfHeaderCell(h, "Số tiền (VNĐ)", true);
                        });

                        PdfBodyCell(table, "1", "#FFFFFF");
                        PdfBodyCell(table, "Lương cơ bản theo hợp đồng", "#FFFFFF");
                        PdfBodyCell(table, "Thu nhập", "#FFFFFF");
                        PdfBodyCell(table, $"{baseSalary:N0} đ", "#FFFFFF", true);

                        PdfBodyCell(table, "2", "#F8FAFC");
                        PdfBodyCell(table, "Phụ cấp & Hoa hồng / Thưởng", "#F8FAFC");
                        PdfBodyCell(table, "Thu nhập", "#F8FAFC");
                        PdfBodyCell(table, $"{allowance:N0} đ", "#F8FAFC", true);

                        PdfBodyCell(table, "3", "#FFFFFF");
                        PdfBodyCell(table, "Tổng thu nhập trước khấu trừ (Gross)", "#FFFFFF", false, true);
                        PdfBodyCell(table, "Tổng cộng", "#FFFFFF");
                        PdfBodyCell(table, $"{baseSalary + allowance:N0} đ", "#FFFFFF", true, true);

                        PdfBodyCell(table, "4", "#F8FAFC");
                        PdfBodyCell(table, "Khấu trừ BHXH/BHYT/BHTN (10.5%) & Nghỉ KL / Vắng", "#F8FAFC");
                        PdfBodyCell(table, "Khấu trừ", "#F8FAFC");
                        PdfBodyCell(table, $"-{deduction:N0} đ", "#F8FAFC", true);
                    });

                    col.Item().Border(1.5f).BorderColor(TealHex).Background("#F0FDFA").Padding(12).Row(r =>
                    {
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text("THỰC NHẬN KỲ NÀY (NET PAY)").Bold().FontSize(10).FontColor(TealHex);
                            c.Item().Text($"Ngày công ghi nhận trong kỳ: {attCount} ngày (Đi muộn: {lateCount})").FontSize(8.5f).FontColor(Colors.Grey.Darken2);
                        });
                        r.ConstantItem(180).AlignRight().AlignMiddle().Text($"{net:N0} đ").Bold().FontSize(15).FontColor(TealHex);
                    });

                    if (isEstimated)
                    {
                        col.Item().Text("Lưu ý: Nhân viên chưa có kỳ bảng lương được tính trong hệ thống; số liệu khấu trừ đang tạm tính 10.5% BHXH trên lương cơ bản.")
                            .Italic().FontSize(8.5f).FontColor(Colors.Grey.Darken2);
                    }

                    col.Item().PaddingTop(24).Row(r =>
                    {
                        r.RelativeItem().AlignCenter().Column(c =>
                        {
                            c.Item().Text("PHÒNG NHÂN SỰ / KẾ TOÁN").Bold().FontSize(9);
                            c.Item().Text("(Ký và ghi rõ họ tên)").FontSize(8).FontColor(Colors.Grey.Darken1);
                            c.Item().PaddingTop(44).Text("........................................").FontSize(8.5f);
                        });
                        r.RelativeItem().AlignCenter().Column(c =>
                        {
                            c.Item().Text("NGƯỜI LAO ĐỘNG XÁC NHẬN").Bold().FontSize(9);
                            c.Item().Text("(Ký và ghi rõ họ tên)").FontSize(8).FontColor(Colors.Grey.Darken1);
                            c.Item().PaddingTop(44).Text(emp.FullName).Bold().FontSize(9);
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
            c.Item().Text(value).Bold().FontSize(12).FontColor(TealHex);
            c.Item().Text(sub).FontSize(7.5f).FontColor(Colors.Grey.Darken1);
        });
    }

    private static void PdfHeaderCell(TableCellDescriptor h, string text, bool right = false)
    {
        var cell = h.Cell().Background(TealHex).PaddingVertical(5).PaddingHorizontal(6);
        var txt = right ? cell.AlignRight().Text(text) : cell.Text(text);
        txt.Bold().FontSize(8.5f).FontColor(Colors.White);
    }

    private static void PdfBodyCell(TableDescriptor t, string text, string bg, bool right = false, bool bold = false)
    {
        var cell = t.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").PaddingVertical(4).PaddingHorizontal(6);
        var txt = right ? cell.AlignRight().Text(text) : cell.Text(text);
        txt.FontSize(8.5f);
        if (bold) txt.Bold();
    }
}
