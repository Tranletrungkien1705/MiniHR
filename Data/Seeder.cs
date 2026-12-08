using System.Data;
using Microsoft.EntityFrameworkCore;
using MiniHR.Models;
using MiniHR.Services;

namespace MiniHR.Data;

public static class Seeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await MigratePostgresAsync(db);
        await MigrateSqliteAsync(db);

        if (!await db.Orgs.AnyAsync(o => o.Id == TenantContext.DefaultOrgId))
        {
            db.Orgs.Add(new Org { Id = TenantContext.DefaultOrgId, Name = "VinaCore HR", ApiKey = TenantContext.DefaultApiKey });
            await db.SaveChangesAsync();
        }

        await SeedRichEnterpriseDataAsync(db);
    }

    /// <summary>Backfill phòng ban, nhân viên, nghỉ phép, chấm công, OT, hoa hồng &amp; bảng lương (BHXH 2024-2026 + TNCN) — 100% idempotent.</summary>
    public static async Task SeedRichEnterpriseDataAsync(AppDbContext db)
    {
        var orgId = TenantContext.DefaultOrgId;
        var today = VnTime.Today;
        var currentPeriod = VnTime.CurrentPeriod;

        var deptDefs = new (string Code, string Name, string? ParentCode, string CostCenter, int Budget, string? MgrCode)[]
        {
            ("BGD", "Ban Giám đốc", null, "CC-BGD", 2, "NV0009"),
            ("KD", "Kinh doanh", "BGD", "CC-KD", 4, "NV0001"),
            ("TMDT", "Kinh doanh & TMĐT", "KD", "CC-TMDT", 4, "NV0011"),
            ("DV", "Xưởng Dịch vụ MiniService", "BGD", "CC-DV", 5, "NV0014"),
            ("KHO", "Kho vận & Giao nhận", "BGD", "CC-KHO", 3, "NV0004"),
            ("XNK", "Kho vận & Hải quan", "KHO", "CC-XNK", 4, "NV0018"),
            ("KT", "Kế toán Tài chính", "BGD", "CC-KT", 2, "NV0003"),
            ("PL", "Kế toán & Pháp lý", "KT", "CC-PL", 3, "NV0021"),
            ("CSKH", "CSKH & Marketing", "KD", "CC-CSKH", 4, "NV0024"),
            ("NS", "Nhân sự & Hành chính", "BGD", "CC-NS", 2, "NV0006"),
            ("CNTT", "Công nghệ Thông tin", "BGD", "CC-CNTT", 3, "NV0005")
        };

        var deptMap = new Dictionary<string, Department>(StringComparer.OrdinalIgnoreCase);
        bool deptChanged = false;
        foreach (var dd in deptDefs)
        {
            var existing = await db.Departments.IgnoreQueryFilters()
                .FirstOrDefaultAsync(d => d.OrgId == orgId && d.Code == dd.Code);
            if (existing == null)
            {
                existing = new Department
                {
                    OrgId = orgId,
                    Code = dd.Code,
                    Name = dd.Name,
                    CostCenterCode = dd.CostCenter,
                    BudgetHeadcount = dd.Budget
                };
                db.Departments.Add(existing);
                deptChanged = true;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(existing.CostCenterCode)) { existing.CostCenterCode = dd.CostCenter; deptChanged = true; }
                if (existing.BudgetHeadcount <= 0) { existing.BudgetHeadcount = dd.Budget; deptChanged = true; }
            }
            deptMap[dd.Code] = existing;
        }
        if (deptChanged) await db.SaveChangesAsync();

        var empDefs = new (string Code, string FullName, string Position, string DeptCode, string Phone, string Email, decimal BaseSalary, int JoinMonthsAgo, EmpStatus Status, int AnnualLeave, int Dependents, int WageRegion, decimal Meal, decimal Transport, decimal Resp)[]
        {
            ("NV0001", "Nguyễn Văn An", "Trưởng phòng KD", "KD", "0901111111", "an.nv@vinacore.vn", 26_000_000, 36, EmpStatus.Active, 14, 1, 1, 730_000, 800_000, 1_500_000),
            ("NV0002", "Trần Thị Bình", "Chuyên viên Kinh doanh", "KD", "0902222222", "binh.tt@vinacore.vn", 14_500_000, 12, EmpStatus.Active, 12, 0, 1, 730_000, 500_000, 0),
            ("NV0003", "Lê Hoàng Cường", "Kế toán tổng hợp", "KT", "0903333333", "cuong.lh@vinacore.vn", 16_000_000, 14, EmpStatus.Active, 12, 1, 1, 730_000, 400_000, 500_000),
            ("NV0004", "Phạm Thu Dung", "Thủ kho chính", "KHO", "0904444444", "dung.pt@vinacore.vn", 11_500_000, 8, EmpStatus.Active, 12, 0, 2, 730_000, 400_000, 300_000),
            ("NV0005", "Vũ Minh Đức", "Kỹ sư Phần mềm", "CNTT", "0905555555", "duc.vm@vinacore.vn", 28_000_000, 24, EmpStatus.Active, 13, 1, 1, 730_000, 600_000, 1_200_000),
            ("NV0006", "Hoàng Lan Hương", "Chuyên viên C&B", "NS", "0906666666", "huong.hl@vinacore.vn", 15_500_000, 10, EmpStatus.Active, 12, 0, 1, 730_000, 400_000, 400_000),
            ("NV0007", "Đặng Quốc Khánh", "Điều phối Giao nhận", "KHO", "0907777777", "khanh.dq@vinacore.vn", 13_000_000, 5, EmpStatus.Active, 12, 0, 2, 730_000, 500_000, 0),
            ("NV0008", "Bùi Ngọc Mai", "Trưởng nhóm Digital", "KD", "0908888888", "mai.bn@vinacore.vn", 19_000_000, 24, EmpStatus.OnLeave, 13, 1, 1, 730_000, 500_000, 800_000),

            ("NV0009", "Trịnh Minh Quân", "Giám đốc Điều hành", "BGD", "0909100009", "quan.tm@vinacore.vn", 52_000_000, 48, EmpStatus.Active, 16, 2, 1, 730_000, 1_500_000, 3_000_000),
            ("NV0010", "Ngô Phương Thảo", "Phó Giám đốc Vận hành", "BGD", "0909100010", "thao.np@vinacore.vn", 42_000_000, 40, EmpStatus.Active, 15, 1, 1, 730_000, 1_200_000, 2_500_000),
            ("NV0011", "Nguyễn Hải Đăng", "Trưởng nhóm Kinh doanh TMĐT", "TMDT", "0909100011", "dang.nh@vinacore.vn", 22_500_000, 22, EmpStatus.Active, 13, 1, 1, 730_000, 600_000, 1_000_000),
            ("NV0012", "Lê Thị Kim Oanh", "Chuyên viên Sales B2B", "TMDT", "0909100012", "oanh.ltk@vinacore.vn", 16_500_000, 15, EmpStatus.Active, 12, 0, 1, 730_000, 500_000, 300_000),
            ("NV0013", "Phạm Gia Bảo", "Chuyên viên Vận hành Sàn Shopee/TikTok", "TMDT", "0909100013", "bao.pg@vinacore.vn", 14_000_000, 9, EmpStatus.Active, 12, 0, 1, 730_000, 400_000, 0),
            ("NV0014", "Đỗ Thanh Tùng", "Quản đốc Xưởng MiniService", "DV", "0909100014", "tung.dt@vinacore.vn", 25_000_000, 30, EmpStatus.Active, 14, 2, 1, 730_000, 700_000, 1_200_000),
            ("NV0015", "Võ Văn Hậu", "KTV Trưởng Điện - Chẩn đoán", "DV", "0909100015", "hau.vv@vinacore.vn", 18_500_000, 19, EmpStatus.Active, 12, 1, 1, 730_000, 500_000, 600_000),
            ("NV0016", "Huỳnh Tấn Phát", "Kỹ thuật viên Máy gầm", "DV", "0909100016", "phat.ht@vinacore.vn", 13_800_000, 11, EmpStatus.Active, 12, 0, 1, 730_000, 400_000, 200_000),
            ("NV0017", "Nguyễn Hoàng Long", "Cố vấn Dịch vụ MiniService", "DV", "0909100017", "long.nh@vinacore.vn", 16_200_000, 14, EmpStatus.Active, 12, 0, 1, 730_000, 500_000, 400_000),
            ("NV0018", "Trần Quốc Việt", "Chuyên viên XNK & Khai báo Hải quan", "XNK", "0909100018", "viet.tq@vinacore.vn", 19_500_000, 20, EmpStatus.Active, 13, 1, 1, 730_000, 600_000, 700_000),
            ("NV0019", "Lý Thị Thanh Trúc", "Chuyên viên Thu mua 1688 & Chứng từ XNK", "XNK", "0909100019", "truc.ltt@vinacore.vn", 17_200_000, 16, EmpStatus.Active, 12, 0, 1, 730_000, 500_000, 400_000),
            ("NV0020", "Phan Văn Tài", "Trưởng ca Kho Trung chuyển Thủ Đức", "XNK", "0909100020", "tai.pv@vinacore.vn", 15_000_000, 13, EmpStatus.Active, 12, 1, 2, 730_000, 500_000, 500_000),
            ("NV0021", "Đinh Thị Minh Nguyệt", "Kế toán Thuế & Hóa đơn Qinvoice", "PL", "0909100021", "nguyet.dtm@vinacore.vn", 18_000_000, 18, EmpStatus.Active, 12, 1, 1, 730_000, 400_000, 600_000),
            ("NV0022", "Nguyễn Thị Bích Ngọc", "Chuyên viên Pháp lý & Hợp đồng MiniSign", "PL", "0909100022", "ngoc.ntb@vinacore.vn", 21_000_000, 21, EmpStatus.Active, 13, 0, 1, 730_000, 500_000, 800_000),
            ("NV0023", "Bùi Xuân Trường", "Kế toán Công nợ COD & VietQR", "PL", "0909100023", "truong.bx@vinacore.vn", 14_200_000, 7, EmpStatus.Active, 12, 0, 1, 730_000, 400_000, 200_000),
            ("NV0024", "Đoàn Ngọc Linh", "Livestream & KOC Manager", "CSKH", "0909100024", "linh.dn@vinacore.vn", 23_000_000, 17, EmpStatus.Active, 13, 0, 1, 730_000, 600_000, 1_000_000),
            ("NV0025", "Mai Phương Anh", "Trưởng nhóm CSKH & Zalo OA", "CSKH", "0909100025", "anh.mp@vinacore.vn", 17_500_000, 15, EmpStatus.Active, 12, 0, 1, 730_000, 400_000, 500_000),
            ("NV0026", "Tô Minh Khôi", "Chuyên viên CSKH Sau bán hàng", "CSKH", "0909100026", "khoi.tm@vinacore.vn", 12_500_000, 6, EmpStatus.Active, 12, 0, 1, 730_000, 400_000, 0),
            ("NV0027", "Châu Bảo Trâm", "Content Creator & TikTok Ads", "CSKH", "0909100027", "tram.cb@vinacore.vn", 14_800_000, 9, EmpStatus.OnLeave, 12, 0, 1, 730_000, 400_000, 200_000),
            ("NV0028", "Lâm Gia Huy", "Kỹ sư Hạ tầng & Tích hợp ERP", "CNTT", "0909100028", "huy.lg@vinacore.vn", 24_500_000, 16, EmpStatus.Active, 13, 0, 1, 730_000, 500_000, 800_000)
        };

        var empMap = new Dictionary<string, Employee>(StringComparer.OrdinalIgnoreCase);
        bool empChanged = false;
        foreach (var ed in empDefs)
        {
            var existing = await db.Employees.IgnoreQueryFilters()
                .FirstOrDefaultAsync(e => e.OrgId == orgId && e.Code == ed.Code);
            if (existing == null)
            {
                existing = new Employee
                {
                    OrgId = orgId,
                    Code = ed.Code,
                    FullName = ed.FullName,
                    Position = ed.Position,
                    DepartmentId = deptMap.TryGetValue(ed.DeptCode, out var d) ? d.Id : null,
                    Phone = ed.Phone,
                    Email = ed.Email,
                    BaseSalary = ed.BaseSalary,
                    InsuranceSalary = ed.BaseSalary,
                    JoinDate = today.AddMonths(-ed.JoinMonthsAgo),
                    AnnualLeaveDays = ed.AnnualLeave,
                    LeaveBalanceDays = ed.AnnualLeave,
                    Status = ed.Status,
                    DependentsCount = ed.Dependents,
                    WageRegion = ed.WageRegion,
                    MealAllowance = ed.Meal,
                    TransportAllowance = ed.Transport,
                    ResponsibilityAllowance = ed.Resp,
                    BankName = "Vietcombank",
                    BankAccountNo = $"0071000{ed.Code[^4..]}88",
                    TaxCode = $"8120{ed.Code[^4..]}90",
                    SocialInsNo = $"7918{ed.Code[^4..]}12"
                };
                db.Employees.Add(existing);
                empChanged = true;
            }
            else
            {
                if (existing.InsuranceSalary <= 0) { existing.InsuranceSalary = existing.BaseSalary; empChanged = true; }
                if (existing.DependentsCount == 0 && ed.Dependents > 0) { existing.DependentsCount = ed.Dependents; empChanged = true; }
                if (existing.WageRegion <= 0) { existing.WageRegion = ed.WageRegion; empChanged = true; }
                if (existing.MealAllowance == 0 && ed.Meal > 0) { existing.MealAllowance = ed.Meal; empChanged = true; }
                if (existing.TransportAllowance == 0 && ed.Transport > 0) { existing.TransportAllowance = ed.Transport; empChanged = true; }
                if (existing.ResponsibilityAllowance == 0 && ed.Resp > 0) { existing.ResponsibilityAllowance = ed.Resp; empChanged = true; }
                if (existing.LeaveBalanceDays <= 0 && existing.AnnualLeaveDays > 0) { existing.LeaveBalanceDays = existing.AnnualLeaveDays; empChanged = true; }
                if (string.IsNullOrWhiteSpace(existing.BankName)) { existing.BankName = "Vietcombank"; existing.BankAccountNo = $"0071000{ed.Code[^4..]}88"; empChanged = true; }
            }
            empMap[ed.Code] = existing;
        }
        if (empChanged) await db.SaveChangesAsync();

        // Backfill Department hierarchy & manager
        bool hierChanged = false;
        foreach (var dd in deptDefs)
        {
            var dept = deptMap[dd.Code];
            if (dd.ParentCode != null && deptMap.TryGetValue(dd.ParentCode, out var parent) && dept.ParentDepartmentId == null)
            {
                dept.ParentDepartmentId = parent.Id;
                hierChanged = true;
            }
            if (dd.MgrCode != null && empMap.TryGetValue(dd.MgrCode, out var mgr) && dept.ManagerEmployeeId == null)
            {
                dept.ManagerEmployeeId = mgr.Id;
                hierChanged = true;
            }
        }
        if (hierChanged) await db.SaveChangesAsync();

        var leaveDefs = new (string EmpCode, LeaveType Type, int FromOffset, int ToOffset, string Reason, LeaveStatus Status, LeaveSession Session)[]
        {
            ("NV0002", LeaveType.Annual, 3, 4, "Giải quyết việc gia đình", LeaveStatus.Pending, LeaveSession.FullDay),
            ("NV0004", LeaveType.Sick, 1, 2, "Khám sức khỏe định kỳ", LeaveStatus.Pending, LeaveSession.FullDay),
            ("NV0006", LeaveType.Annual, -7, -6, "Nghỉ phép năm", LeaveStatus.Approved, LeaveSession.FullDay),
            ("NV0008", LeaveType.Maternity, -20, 40, "Nghỉ thai sản theo chế độ BHXH", LeaveStatus.Approved, LeaveSession.FullDay),
            ("NV0012", LeaveType.Annual, 5, 6, "Về quê dự đám cưới người thân", LeaveStatus.PendingL2, LeaveSession.FullDay),
            ("NV0015", LeaveType.Sick, -3, -2, "Sốt siêu vi có giấy xác nhận bệnh viện", LeaveStatus.Approved, LeaveSession.FullDay),
            ("NV0016", LeaveType.Unpaid, 7, 8, "Việc cá nhân đột xuất", LeaveStatus.Rejected, LeaveSession.FullDay),
            ("NV0018", LeaveType.Annual, -14, -12, "Nghỉ phép thăm gia đình tại Lạng Sơn", LeaveStatus.Approved, LeaveSession.FullDay),
            ("NV0021", LeaveType.Annual, 10, 11, "Nghỉ phép cuối năm sau kỳ quyết toán thuế", LeaveStatus.Pending, LeaveSession.FullDay),
            ("NV0023", LeaveType.Sick, -5, -5, "Khám nha khoa định kỳ", LeaveStatus.Approved, LeaveSession.Morning),
            ("NV0024", LeaveType.Annual, 2, 3, "Nghỉ bù sau đợt Livestream 12.12", LeaveStatus.Approved, LeaveSession.FullDay),
            ("NV0026", LeaveType.Unpaid, 14, 16, "Xin nghỉ không lương đi du lịch nước ngoài", LeaveStatus.Rejected, LeaveSession.FullDay),
            ("NV0027", LeaveType.Sick, -2, 3, "Nghỉ dưỡng bệnh theo chỉ định bác sĩ", LeaveStatus.Approved, LeaveSession.FullDay)
        };

        bool addedLeave = false;
        foreach (var ld in leaveDefs)
        {
            if (!empMap.TryGetValue(ld.EmpCode, out var emp)) continue;
            var existing = await db.Leaves.IgnoreQueryFilters()
                .FirstOrDefaultAsync(l => l.OrgId == orgId && l.EmployeeId == emp.Id && l.Reason == ld.Reason);
            if (existing != null)
            {
                if (existing.EffectiveDays <= 0)
                {
                    existing.Session = ld.Session;
                    var eff = LeaveRequest.ComputeWorkingDays(existing.FromDate, existing.ToDate, existing.Session);
                    existing.EffectiveDays = eff > 0 ? eff : existing.Days;
                    addedLeave = true;
                }
                continue;
            }
            var fromD = today.AddDays(ld.FromOffset);
            var toD = today.AddDays(ld.ToOffset);
            var effDays = LeaveRequest.ComputeWorkingDays(fromD, toD, ld.Session);
            db.Leaves.Add(new LeaveRequest
            {
                OrgId = orgId,
                EmployeeId = emp.Id,
                Type = ld.Type,
                FromDate = fromD,
                ToDate = toD,
                Session = ld.Session,
                EffectiveDays = effDays > 0 ? effDays : (toD - fromD).Days + 1,
                Reason = ld.Reason,
                Status = ld.Status,
                ApproverL1 = ld.Status is LeaveStatus.Approved or LeaveStatus.PendingL2 ? "Trưởng bộ phận" : null,
                ApprovedL1At = ld.Status is LeaveStatus.Approved or LeaveStatus.PendingL2 ? today.AddDays(-1) : null,
                ApproverL2 = ld.Status == LeaveStatus.Approved ? "HR Director" : null,
                ApprovedL2At = ld.Status == LeaveStatus.Approved ? today : null
            });
            addedLeave = true;
        }
        if (addedLeave) await db.SaveChangesAsync();

        var attDefs = new (string EmpCode, int InHour, int InMin, int? OutHour, int? OutMin, AttendanceStatus Status, string Note)[]
        {
            ("NV0001", 8, 5, 17, 45, AttendanceStatus.Present, "Họp kế hoạch KD"),
            ("NV0002", 8, 12, null, null, AttendanceStatus.Present, "Đúng giờ"),
            ("NV0003", 8, 10, 17, 30, AttendanceStatus.Present, "Chốt công nợ đầu tuần"),
            ("NV0004", 8, 42, null, null, AttendanceStatus.Late, "Kẹt xe"),
            ("NV0005", 8, 0, 18, 0, AttendanceStatus.Present, "Triển khai bản vá hệ thống"),
            ("NV0006", 8, 5, 17, 30, AttendanceStatus.Present, "Hoàn thành ca"),
            ("NV0007", 8, 25, 17, 40, AttendanceStatus.Present, "Điều phối giao nhận"),
            ("NV0008", 0, 0, null, null, AttendanceStatus.Leave, "Đang nghỉ chế độ"),
            ("NV0009", 7, 55, 18, 15, AttendanceStatus.Present, "Họp giao ban đầu ngày"),
            ("NV0010", 8, 8, 18, 0, AttendanceStatus.Present, "Kiểm tra vận hành"),
            ("NV0011", 8, 2, 17, 45, AttendanceStatus.Present, "Trực chiến dịch sàn TMĐT"),
            ("NV0014", 7, 50, 17, 30, AttendanceStatus.Present, "Điều phối xưởng sáng"),
            ("NV0015", 8, 0, 17, 35, AttendanceStatus.Present, "Kiểm tra máy chẩn đoán"),
            ("NV0016", 8, 38, 17, 30, AttendanceStatus.Late, "Sửa xe ngoại thành vào trễ"),
            ("NV0018", 8, 18, 17, 40, AttendanceStatus.Present, "Làm thủ tục thông quan sáng"),
            ("NV0021", 8, 3, 17, 30, AttendanceStatus.Present, "Đối soát hóa đơn"),
            ("NV0024", 9, 10, 18, 30, AttendanceStatus.Present, "Ca livestream chiều - tối"),
            ("NV0025", 8, 4, 17, 32, AttendanceStatus.Present, "Trực tổng đài CSKH")
        };

        bool addedAtt = false;
        foreach (var ad in attDefs)
        {
            if (!empMap.TryGetValue(ad.EmpCode, out var emp)) continue;
            var exists = await db.Attendances.IgnoreQueryFilters()
                .AnyAsync(a => a.OrgId == orgId && a.EmployeeId == emp.Id && a.WorkDate == today);
            if (exists) continue;
            db.Attendances.Add(new Attendance
            {
                OrgId = orgId,
                EmployeeId = emp.Id,
                EmployeeName = emp.FullName,
                WorkDate = today,
                CheckIn = ad.InHour > 0 ? today.AddHours(ad.InHour).AddMinutes(ad.InMin) : null,
                CheckOut = ad.OutHour.HasValue ? today.AddHours(ad.OutHour.Value).AddMinutes(ad.OutMin ?? 0) : null,
                Status = ad.Status,
                Note = ad.Note
            });
            addedAtt = true;
        }
        if (addedAtt) await db.SaveChangesAsync();

        // Seed OvertimeRequests
        var prevMonthDate = today.AddMonths(-1);
        var otDefs = new (string EmpCode, DateTime WorkDate, decimal Hours, OtType Type, string Reason, OvertimeStatus Status)[]
        {
            ("NV0005", today.AddDays(-5), 3.0m, OtType.Weekday150, "Nâng cấp hạ tầng API kỳ lương", OvertimeStatus.Approved),
            ("NV0005", today.AddDays(-2), 4.0m, OtType.Weekend200, "Triển khai vá bảo mật cuối tuần", OvertimeStatus.PendingL2),
            ("NV0014", today.AddDays(-6), 4.0m, OtType.Weekday150, "Tăng ca xử lý xe bảo dưỡng gấp", OvertimeStatus.Approved),
            ("NV0015", today.AddDays(-4), 12.0m, OtType.Weekday150, "Chẩn đoán điện cao áp lô xe mới", OvertimeStatus.Approved),
            ("NV0015", today.AddDays(-3), 16.0m, OtType.Weekend200, "Tăng ca cuối tuần phục vụ cao điểm xưởng", OvertimeStatus.Approved),
            ("NV0015", today.AddDays(-1), 10.0m, OtType.Holiday300, "Trực kỹ thuật khẩn cấp ngày lễ", OvertimeStatus.Approved),
            ("NV0011", today.AddDays(-7), 5.0m, OtType.Weekend200, "Trực chiến dịch Mega Sale sàn TMĐT", OvertimeStatus.Approved),
            ("NV0018", today.AddDays(-3), 2.5m, OtType.Weekday150, "Thông quan lô hàng nhập khẩu tối", OvertimeStatus.PendingL1),
            ("NV0024", today.AddDays(-2), 3.5m, OtType.Weekday150, "Livestream phiên tối chốt đơn", OvertimeStatus.Approved),
            ("NV0028", prevMonthDate, 6.0m, OtType.Weekend200, "Sao lưu dữ liệu định kỳ tháng trước", OvertimeStatus.Approved)
        };

        bool addedOt = false;
        foreach (var ot in otDefs)
        {
            if (!empMap.TryGetValue(ot.EmpCode, out var emp)) continue;
            var exists = await db.OvertimeRequests.IgnoreQueryFilters()
                .AnyAsync(o => o.OrgId == orgId && o.EmployeeId == emp.Id && o.Reason == ot.Reason);
            if (exists) continue;
            decimal mult = ot.Type switch { OtType.Weekend200 => 2.0m, OtType.Holiday300 => 3.0m, _ => 1.5m };
            db.OvertimeRequests.Add(new OvertimeRequest
            {
                OrgId = orgId,
                EmployeeId = emp.Id,
                WorkDate = ot.WorkDate,
                Hours = ot.Hours,
                OtType = ot.Type,
                Multiplier = mult,
                Reason = ot.Reason,
                Status = ot.Status,
                ApproverL1 = ot.Status is OvertimeStatus.Approved or OvertimeStatus.PendingL2 ? "Trưởng bộ phận" : null,
                ApprovedL1At = ot.Status is OvertimeStatus.Approved or OvertimeStatus.PendingL2 ? ot.WorkDate : null,
                ApproverL2 = ot.Status == OvertimeStatus.Approved ? "HR Director" : null,
                ApprovedL2At = ot.Status == OvertimeStatus.Approved ? ot.WorkDate.AddDays(1) : null
            });
            addedOt = true;
        }
        if (addedOt) await db.SaveChangesAsync();

        // Seed CommissionPolicies
        var polDefs = new (string Code, string Name, CommissionMode Mode)[]
        {
            ("COMM-SALES", "Chính sách Hoa hồng Kinh doanh & TMĐT 2026", CommissionMode.Sales),
            ("COMM-KTV", "Chính sách Hiệu suất Kỹ thuật viên Xưởng DV", CommissionMode.Technician)
        };
        var polMap = new Dictionary<CommissionMode, CommissionPolicy>();
        bool addedPol = false;
        foreach (var pd in polDefs)
        {
            var pol = await db.CommissionPolicies.IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.OrgId == orgId && p.Code == pd.Code);
            if (pol == null)
            {
                pol = new CommissionPolicy { OrgId = orgId, Code = pd.Code, Name = pd.Name, Mode = pd.Mode };
                db.CommissionPolicies.Add(pol);
                addedPol = true;
            }
            polMap[pd.Mode] = pol;
        }
        if (addedPol) await db.SaveChangesAsync();

        // Seed CommissionRecords
        var commDefs = new (string EmpCode, string Period, CommissionMode Mode, decimal GrossOrHours, decimal ReturnsOrRate, decimal TargetOrQuality, int Comebacks, CommissionStatus Status, string Note)[]
        {
            ("NV0001", currentPeriod, CommissionMode.Sales, 480_000_000m, 18_000_000m, 400_000_000m, 0, CommissionStatus.Approved, "Doanh số B2B + Quản lý nhóm KD"),
            ("NV0002", currentPeriod, CommissionMode.Sales, 265_000_000m, 12_000_000m, 220_000_000m, 0, CommissionStatus.Approved, "Vượt 115% KPI tháng"),
            ("NV0011", currentPeriod, CommissionMode.Sales, 540_000_000m, 35_000_000m, 420_000_000m, 0, CommissionStatus.Approved, "Chiến dịch sàn Shopee/TikTok"),
            ("NV0012", currentPeriod, CommissionMode.Sales, 210_000_000m, 8_000_000m, 200_000_000m, 0, CommissionStatus.Pending, "Đơn hàng đại lý khu vực miền Nam"),
            ("NV0024", currentPeriod, CommissionMode.Sales, 390_000_000m, 22_000_000m, 300_000_000m, 0, CommissionStatus.Approved, "Doanh thu phiên Livestream 12.12"),
            ("NV0014", currentPeriod, CommissionMode.Technician, 145m, 130_000m, 1.10m, 0, CommissionStatus.Approved, "Giờ công chuẩn Quản đốc & Nghiệm thu"),
            ("NV0015", currentPeriod, CommissionMode.Technician, 172m, 120_000m, 1.10m, 0, CommissionStatus.Approved, "KTV Trưởng Điện - Fix lần đầu 99%"),
            ("NV0016", currentPeriod, CommissionMode.Technician, 158m, 95_000m, 1.00m, 1, CommissionStatus.Approved, "KTV Máy gầm (trừ 1 ca bảo hành)"),
            ("NV0017", currentPeriod, CommissionMode.Technician, 140m, 105_000m, 1.05m, 0, CommissionStatus.Pending, "Cố vấn dịch vụ & Điều phối khoang"),
            ("NV0011", today.AddMonths(-1).ToString("yyyy-MM"), CommissionMode.Sales, 495_000_000m, 28_000_000m, 400_000_000m, 0, CommissionStatus.Approved, "Doanh số sàn TMĐT kỳ trước")
        };

        bool addedComm = false;
        foreach (var cd in commDefs)
        {
            if (!empMap.TryGetValue(cd.EmpCode, out var emp)) continue;
            var exists = await db.CommissionRecords.IgnoreQueryFilters()
                .AnyAsync(c => c.OrgId == orgId && c.EmployeeId == emp.Id && c.Period == cd.Period && c.Note == cd.Note);
            if (exists) continue;
            var pol = polMap[cd.Mode];
            var rec = HrService.BuildCommissionRecord(orgId, emp.Id, pol, cd.Period, cd.Mode,
                cd.GrossOrHours, cd.ReturnsOrRate, cd.TargetOrQuality, cd.Comebacks, 0m, cd.Note);
            rec.Status = cd.Status;
            if (cd.Status == CommissionStatus.Approved)
            {
                rec.ApprovedBy = "Kế toán trưởng";
                rec.ApprovedAt = today;
            }
            db.CommissionRecords.Add(rec);
            addedComm = true;
        }
        if (addedComm) await db.SaveChangesAsync();

        // 5 kỳ bảng lương gần nhất — dùng chung PayrollCalculator VN 2024-2026
        for (int m = 5; m >= 1; m--)
        {
            var period = today.AddMonths(-m).ToString("yyyy-MM");
            var existingRun = await db.PayrollRuns.IgnoreQueryFilters()
                .Include(r => r.Lines)
                .FirstOrDefaultAsync(r => r.OrgId == orgId && r.Period == period);
            if (existingRun != null)
            {
                await BackfillLegacyPayrollRunAsync(db, existingRun, empMap.Values.ToDictionary(x => x.Id));
                continue;
            }

            var run = new PayrollRun
            {
                OrgId = orgId,
                Period = period,
                Closed = m >= 1,
                ClosedAt = m >= 1 ? today.AddMonths(-m + 1).AddDays(-1) : null,
                CreatedAt = today.AddMonths(-m + 1).AddDays(-2)
            };

            foreach (var emp in empMap.Values.OrderBy(e => e.Code))
            {
                if (emp.Status == EmpStatus.Resigned) continue;
                var calc = PayrollCalculator.Calculate(new PayrollCalcInput(
                    BaseSalary: emp.BaseSalary,
                    InsuranceSalary: emp.InsuranceSalary > 0 ? emp.InsuranceSalary : emp.BaseSalary,
                    WageRegion: emp.WageRegion,
                    DependentsCount: emp.DependentsCount,
                    StandardDays: 26m,
                    UnpaidDays: 0m,
                    CommissionAmount: emp.Code == "NV0011" && m == 1 ? 8_500_000m : 0m,
                    MealAllowance: emp.MealAllowance,
                    TaxableAllowances: emp.TransportAllowance + emp.PhoneAllowance + emp.ResponsibilityAllowance
                ));
                run.Lines.Add(ToPayrollLine(orgId, emp, calc));
            }
            run.TotalGross = run.Lines.Sum(l => l.GrossPay);
            run.TotalEmployerCost = run.Lines.Sum(l => l.TotalEmployerCost);

            db.PayrollRuns.Add(run);
            await db.SaveChangesAsync();
        }
    }

    public static PayrollLine ToPayrollLine(Guid orgId, Employee emp, PayrollCalcResult c) => new()
    {
        OrgId = orgId,
        EmployeeId = emp.Id,
        EmployeeName = emp.FullName,
        BaseSalary = c.BaseSalaryProRata,
        Allowance = c.AllowanceTotal,
        Deduction = c.Deduction,
        ContractBaseSalary = c.ContractBaseSalary,
        InsuranceSalary = c.InsuranceSalary,
        WageRegion = c.WageRegion,
        DependentsCount = c.DependentsCount,
        StandardDays = c.StandardDays,
        PaidDays = c.PaidDays,
        UnpaidDays = c.UnpaidDays,
        OvertimeHours = c.OvertimeHours,
        OvertimePay = c.OvertimePay,
        ExemptOtAmount = c.ExemptOtAmount,
        CommissionAmount = c.CommissionAmount,
        MealAllowance = c.MealAllowance,
        TaxableAllowances = c.TaxableAllowances,
        ExemptAllowances = c.ExemptAllowances,
        GrossPay = c.GrossPay,
        InsEligible = c.InsEligible,
        BhxhBhytBase = c.BhxhBhytBase,
        BhtnBase = c.BhtnBase,
        BhxhEmp = c.BhxhEmp,
        BhytEmp = c.BhytEmp,
        BhtnEmp = c.BhtnEmp,
        PersonalDeduction = c.PersonalDeduction,
        DependentDeduction = c.DependentDeduction,
        TaxableIncome = c.TaxableIncome,
        AssessableIncome = c.AssessableIncome,
        PitTax = c.PitTax,
        OtherDeduction = c.OtherDeduction,
        BhxhEr = c.BhxhEr,
        BhytEr = c.BhytEr,
        BhtnEr = c.BhtnEr,
        TradeUnionEr = c.TradeUnionEr,
        TotalEmployerCost = c.TotalEmployerCost
    };

    private static async Task BackfillLegacyPayrollRunAsync(AppDbContext db, PayrollRun run, Dictionary<int, Employee> empsById)
    {
        bool changed = false;
        foreach (var line in run.Lines)
        {
            if (line.GrossPay > 0m) continue;
            empsById.TryGetValue(line.EmployeeId, out var emp);
            var calc = PayrollCalculator.Calculate(new PayrollCalcInput(
                BaseSalary: line.BaseSalary,
                InsuranceSalary: emp?.InsuranceSalary > 0 ? emp.InsuranceSalary : line.BaseSalary,
                WageRegion: emp?.WageRegion ?? 1,
                DependentsCount: emp?.DependentsCount ?? 0,
                StandardDays: 26m,
                MealAllowance: Math.Min(line.Allowance, PayrollCalculator.MealTaxExemptLimit),
                TaxableAllowances: Math.Max(0m, line.Allowance - Math.Min(line.Allowance, PayrollCalculator.MealTaxExemptLimit))
            ));
            line.ContractBaseSalary = line.BaseSalary;
            line.InsuranceSalary = calc.InsuranceSalary;
            line.WageRegion = calc.WageRegion;
            line.DependentsCount = calc.DependentsCount;
            line.StandardDays = calc.StandardDays;
            line.PaidDays = calc.PaidDays;
            line.MealAllowance = calc.MealAllowance;
            line.TaxableAllowances = calc.TaxableAllowances;
            line.ExemptAllowances = calc.ExemptAllowances;
            line.GrossPay = line.BaseSalary + line.Allowance;
            line.InsEligible = calc.InsEligible;
            line.BhxhBhytBase = calc.BhxhBhytBase;
            line.BhtnBase = calc.BhtnBase;
            line.BhxhEmp = calc.BhxhEmp;
            line.BhytEmp = calc.BhytEmp;
            line.BhtnEmp = calc.BhtnEmp;
            line.PersonalDeduction = calc.PersonalDeduction;
            line.DependentDeduction = calc.DependentDeduction;
            line.TaxableIncome = calc.TaxableIncome;
            line.AssessableIncome = calc.AssessableIncome;
            line.PitTax = calc.PitTax;
            line.BhxhEr = calc.BhxhEr;
            line.BhytEr = calc.BhytEr;
            line.BhtnEr = calc.BhtnEr;
            line.TradeUnionEr = calc.TradeUnionEr;
            line.TotalEmployerCost = line.GrossPay + calc.TotalEmployerIns;
            changed = true;
        }
        if (run.TotalGross == 0m && run.Lines.Count > 0)
        {
            run.TotalGross = run.Lines.Sum(l => l.GrossPay > 0 ? l.GrossPay : l.BaseSalary + l.Allowance);
            run.TotalEmployerCost = run.Lines.Sum(l => l.TotalEmployerCost > 0 ? l.TotalEmployerCost : l.BaseSalary + l.Allowance);
            changed = true;
        }
        if (changed) await db.SaveChangesAsync();
    }

    private static async Task MigratePostgresAsync(AppDbContext db)
    {
        if (!db.Database.IsNpgsql()) return;
        var def = TenantContext.DefaultOrgId;
        var tables = new[] { "Departments", "Employees", "Leaves", "PayrollRuns", "PayrollLines", "Attendances" };
        var sql = new List<string>
        {
            "CREATE TABLE IF NOT EXISTS minihr.\"Orgs\" (\"Id\" uuid PRIMARY KEY, \"Name\" text NOT NULL DEFAULT '', \"ApiKey\" text NOT NULL DEFAULT '', \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Orgs_ApiKey\" ON minihr.\"Orgs\" (\"ApiKey\")",
            "CREATE TABLE IF NOT EXISTS minihr.\"OvertimeRequests\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"EmployeeId\" integer NOT NULL, \"WorkDate\" timestamp NOT NULL, \"Hours\" numeric(10,2) NOT NULL DEFAULT 0, \"OtType\" integer NOT NULL DEFAULT 0, \"Multiplier\" numeric(6,2) NOT NULL DEFAULT 1.5, \"Reason\" text NULL, \"Status\" integer NOT NULL DEFAULT 1, \"ApproverL1\" text NULL, \"ApprovedL1At\" timestamp NULL, \"ApproverL2\" text NULL, \"ApprovedL2At\" timestamp NULL, \"RejectReason\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE INDEX IF NOT EXISTS \"IX_OvertimeRequests_Org_Emp_Date\" ON minihr.\"OvertimeRequests\" (\"OrgId\", \"EmployeeId\", \"WorkDate\")",
            "CREATE TABLE IF NOT EXISTS minihr.\"CommissionPolicies\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"Code\" text NOT NULL DEFAULT '', \"Name\" text NOT NULL DEFAULT '', \"Mode\" integer NOT NULL DEFAULT 0, \"Tier1ThresholdPct\" numeric(10,2) NOT NULL DEFAULT 80, \"Tier1RatePct\" numeric(10,2) NOT NULL DEFAULT 2.0, \"Tier2ThresholdPct\" numeric(10,2) NOT NULL DEFAULT 100, \"Tier2RatePct\" numeric(10,2) NOT NULL DEFAULT 3.0, \"Tier3ThresholdPct\" numeric(10,2) NOT NULL DEFAULT 120, \"Tier3RatePct\" numeric(10,2) NOT NULL DEFAULT 4.5, \"DefaultSkillHourlyRate\" numeric(18,2) NOT NULL DEFAULT 120000, \"QualityBonusMultiplier\" numeric(6,2) NOT NULL DEFAULT 1.1, \"ComebackPenaltyPerRo\" numeric(18,2) NOT NULL DEFAULT 150000, \"IsActive\" boolean NOT NULL DEFAULT true)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_CommissionPolicies_Org_Code\" ON minihr.\"CommissionPolicies\" (\"OrgId\", \"Code\")",
            "CREATE TABLE IF NOT EXISTS minihr.\"CommissionRecords\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"EmployeeId\" integer NOT NULL, \"PolicyId\" integer NULL, \"Period\" text NOT NULL DEFAULT '', \"Mode\" integer NOT NULL DEFAULT 0, \"GrossSales\" numeric(18,2) NOT NULL DEFAULT 0, \"CodReturns\" numeric(18,2) NOT NULL DEFAULT 0, \"NetRevenue\" numeric(18,2) NOT NULL DEFAULT 0, \"SalesTarget\" numeric(18,2) NOT NULL DEFAULT 0, \"AttainmentPct\" numeric(10,2) NOT NULL DEFAULT 0, \"AppliedRatePct\" numeric(10,2) NOT NULL DEFAULT 0, \"StandardBillableHours\" numeric(10,2) NOT NULL DEFAULT 0, \"SkillHourlyRate\" numeric(18,2) NOT NULL DEFAULT 0, \"QualityMultiplier\" numeric(6,2) NOT NULL DEFAULT 1.0, \"ComebackCount\" integer NOT NULL DEFAULT 0, \"ComebackPenalty\" numeric(18,2) NOT NULL DEFAULT 0, \"CalculatedAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"AdjustmentAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"FinalAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"Status\" integer NOT NULL DEFAULT 1, \"ApprovedBy\" text NULL, \"ApprovedAt\" timestamp NULL, \"Note\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE INDEX IF NOT EXISTS \"IX_CommissionRecords_Org_Period_Emp\" ON minihr.\"CommissionRecords\" (\"OrgId\", \"Period\", \"EmployeeId\")",
            "ALTER TABLE minihr.\"Departments\" ADD COLUMN IF NOT EXISTS \"ParentDepartmentId\" integer NULL",
            "ALTER TABLE minihr.\"Departments\" ADD COLUMN IF NOT EXISTS \"ManagerEmployeeId\" integer NULL",
            "ALTER TABLE minihr.\"Departments\" ADD COLUMN IF NOT EXISTS \"CostCenterCode\" text NULL",
            "ALTER TABLE minihr.\"Departments\" ADD COLUMN IF NOT EXISTS \"BudgetHeadcount\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"Employees\" ADD COLUMN IF NOT EXISTS \"LeaveBalanceDays\" numeric(10,2) NOT NULL DEFAULT 12",
            "ALTER TABLE minihr.\"Employees\" ADD COLUMN IF NOT EXISTS \"DependentsCount\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"Employees\" ADD COLUMN IF NOT EXISTS \"InsuranceSalary\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"Employees\" ADD COLUMN IF NOT EXISTS \"WageRegion\" integer NOT NULL DEFAULT 1",
            "ALTER TABLE minihr.\"Employees\" ADD COLUMN IF NOT EXISTS \"MealAllowance\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"Employees\" ADD COLUMN IF NOT EXISTS \"TransportAllowance\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"Employees\" ADD COLUMN IF NOT EXISTS \"PhoneAllowance\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"Employees\" ADD COLUMN IF NOT EXISTS \"ResponsibilityAllowance\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"Employees\" ADD COLUMN IF NOT EXISTS \"BankName\" text NULL",
            "ALTER TABLE minihr.\"Employees\" ADD COLUMN IF NOT EXISTS \"BankAccountNo\" text NULL",
            "ALTER TABLE minihr.\"Employees\" ADD COLUMN IF NOT EXISTS \"TaxCode\" text NULL",
            "ALTER TABLE minihr.\"Employees\" ADD COLUMN IF NOT EXISTS \"SocialInsNo\" text NULL",
            "ALTER TABLE minihr.\"Employees\" ADD COLUMN IF NOT EXISTS \"IsDeleted\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE minihr.\"Leaves\" ADD COLUMN IF NOT EXISTS \"Session\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"Leaves\" ADD COLUMN IF NOT EXISTS \"EffectiveDays\" numeric(10,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"Leaves\" ADD COLUMN IF NOT EXISTS \"ApproverL1\" text NULL",
            "ALTER TABLE minihr.\"Leaves\" ADD COLUMN IF NOT EXISTS \"ApprovedL1At\" timestamp NULL",
            "ALTER TABLE minihr.\"Leaves\" ADD COLUMN IF NOT EXISTS \"ApproverL2\" text NULL",
            "ALTER TABLE minihr.\"Leaves\" ADD COLUMN IF NOT EXISTS \"ApprovedL2At\" timestamp NULL",
            "ALTER TABLE minihr.\"Leaves\" ADD COLUMN IF NOT EXISTS \"RejectReason\" text NULL",
            "ALTER TABLE minihr.\"Leaves\" ADD COLUMN IF NOT EXISTS \"CancelledAt\" timestamp NULL",
            "ALTER TABLE minihr.\"PayrollRuns\" ADD COLUMN IF NOT EXISTS \"ClosedAt\" timestamp NULL",
            "ALTER TABLE minihr.\"PayrollRuns\" ADD COLUMN IF NOT EXISTS \"ReopenReason\" text NULL",
            "ALTER TABLE minihr.\"PayrollRuns\" ADD COLUMN IF NOT EXISTS \"ReopenedAt\" timestamp NULL",
            "ALTER TABLE minihr.\"PayrollRuns\" ADD COLUMN IF NOT EXISTS \"TotalGross\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollRuns\" ADD COLUMN IF NOT EXISTS \"TotalEmployerCost\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"ContractBaseSalary\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"InsuranceSalary\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"WageRegion\" integer NOT NULL DEFAULT 1",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"DependentsCount\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"StandardDays\" numeric(10,2) NOT NULL DEFAULT 26",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"PaidDays\" numeric(10,2) NOT NULL DEFAULT 26",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"UnpaidDays\" numeric(10,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"OvertimeHours\" numeric(10,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"OvertimePay\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"ExemptOtAmount\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"CommissionAmount\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"MealAllowance\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"TaxableAllowances\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"ExemptAllowances\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"GrossPay\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"InsEligible\" boolean NOT NULL DEFAULT true",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"BhxhBhytBase\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"BhtnBase\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"BhxhEmp\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"BhytEmp\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"BhtnEmp\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"PersonalDeduction\" numeric(18,2) NOT NULL DEFAULT 11000000",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"DependentDeduction\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"TaxableIncome\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"AssessableIncome\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"PitTax\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"OtherDeduction\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"BhxhEr\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"BhytEr\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"BhtnEr\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"TradeUnionEr\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"TotalEmployerCost\" numeric(18,2) NOT NULL DEFAULT 0"
        };
        foreach (var t in tables)
            sql.Add($"ALTER TABLE minihr.\"{t}\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'");
        foreach (var s in sql)
        {
            try { await db.Database.ExecuteSqlRawAsync(s); }
            catch (Exception ex) { Console.Error.WriteLine($"[MiniHR MigratePostgres] {ex.Message}"); }
        }
    }

    private static async Task MigrateSqliteAsync(AppDbContext db)
    {
        if (!db.Database.IsSqlite()) return;
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose) await conn.OpenAsync();
        try
        {
            var tableCreates = new[]
            {
                "CREATE TABLE IF NOT EXISTS \"OvertimeRequests\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"EmployeeId\" INTEGER NOT NULL, \"WorkDate\" TEXT NOT NULL, \"Hours\" NUMERIC NOT NULL DEFAULT 0, \"OtType\" INTEGER NOT NULL DEFAULT 0, \"Multiplier\" NUMERIC NOT NULL DEFAULT 1.5, \"Reason\" TEXT NULL, \"Status\" INTEGER NOT NULL DEFAULT 1, \"ApproverL1\" TEXT NULL, \"ApprovedL1At\" TEXT NULL, \"ApproverL2\" TEXT NULL, \"ApprovedL2At\" TEXT NULL, \"RejectReason\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL)",
                "CREATE TABLE IF NOT EXISTS \"CommissionPolicies\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"Code\" TEXT NOT NULL, \"Name\" TEXT NOT NULL, \"Mode\" INTEGER NOT NULL DEFAULT 0, \"Tier1ThresholdPct\" NUMERIC NOT NULL DEFAULT 80, \"Tier1RatePct\" NUMERIC NOT NULL DEFAULT 2.0, \"Tier2ThresholdPct\" NUMERIC NOT NULL DEFAULT 100, \"Tier2RatePct\" NUMERIC NOT NULL DEFAULT 3.0, \"Tier3ThresholdPct\" NUMERIC NOT NULL DEFAULT 120, \"Tier3RatePct\" NUMERIC NOT NULL DEFAULT 4.5, \"DefaultSkillHourlyRate\" NUMERIC NOT NULL DEFAULT 120000, \"QualityBonusMultiplier\" NUMERIC NOT NULL DEFAULT 1.1, \"ComebackPenaltyPerRo\" NUMERIC NOT NULL DEFAULT 150000, \"IsActive\" INTEGER NOT NULL DEFAULT 1)",
                "CREATE TABLE IF NOT EXISTS \"CommissionRecords\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"EmployeeId\" INTEGER NOT NULL, \"PolicyId\" INTEGER NULL, \"Period\" TEXT NOT NULL, \"Mode\" INTEGER NOT NULL DEFAULT 0, \"GrossSales\" NUMERIC NOT NULL DEFAULT 0, \"CodReturns\" NUMERIC NOT NULL DEFAULT 0, \"NetRevenue\" NUMERIC NOT NULL DEFAULT 0, \"SalesTarget\" NUMERIC NOT NULL DEFAULT 0, \"AttainmentPct\" NUMERIC NOT NULL DEFAULT 0, \"AppliedRatePct\" NUMERIC NOT NULL DEFAULT 0, \"StandardBillableHours\" NUMERIC NOT NULL DEFAULT 0, \"SkillHourlyRate\" NUMERIC NOT NULL DEFAULT 0, \"QualityMultiplier\" NUMERIC NOT NULL DEFAULT 1.0, \"ComebackCount\" INTEGER NOT NULL DEFAULT 0, \"ComebackPenalty\" NUMERIC NOT NULL DEFAULT 0, \"CalculatedAmount\" NUMERIC NOT NULL DEFAULT 0, \"AdjustmentAmount\" NUMERIC NOT NULL DEFAULT 0, \"FinalAmount\" NUMERIC NOT NULL DEFAULT 0, \"Status\" INTEGER NOT NULL DEFAULT 1, \"ApprovedBy\" TEXT NULL, \"ApprovedAt\" TEXT NULL, \"Note\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL)"
            };
            foreach (var ddl in tableCreates)
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = ddl;
                await cmd.ExecuteNonQueryAsync();
            }

            var colsByTable = new Dictionary<string, (string Col, string Def)[]>
            {
                ["Departments"] =
                [
                    ("ParentDepartmentId", "INTEGER NULL"),
                    ("ManagerEmployeeId", "INTEGER NULL"),
                    ("CostCenterCode", "TEXT NULL"),
                    ("BudgetHeadcount", "INTEGER NOT NULL DEFAULT 0")
                ],
                ["Employees"] =
                [
                    ("LeaveBalanceDays", "NUMERIC NOT NULL DEFAULT 12"),
                    ("DependentsCount", "INTEGER NOT NULL DEFAULT 0"),
                    ("InsuranceSalary", "NUMERIC NOT NULL DEFAULT 0"),
                    ("WageRegion", "INTEGER NOT NULL DEFAULT 1"),
                    ("MealAllowance", "NUMERIC NOT NULL DEFAULT 0"),
                    ("TransportAllowance", "NUMERIC NOT NULL DEFAULT 0"),
                    ("PhoneAllowance", "NUMERIC NOT NULL DEFAULT 0"),
                    ("ResponsibilityAllowance", "NUMERIC NOT NULL DEFAULT 0"),
                    ("BankName", "TEXT NULL"),
                    ("BankAccountNo", "TEXT NULL"),
                    ("TaxCode", "TEXT NULL"),
                    ("SocialInsNo", "TEXT NULL"),
                    ("IsDeleted", "INTEGER NOT NULL DEFAULT 0")
                ],
                ["Leaves"] =
                [
                    ("Session", "INTEGER NOT NULL DEFAULT 0"),
                    ("EffectiveDays", "NUMERIC NOT NULL DEFAULT 0"),
                    ("ApproverL1", "TEXT NULL"),
                    ("ApprovedL1At", "TEXT NULL"),
                    ("ApproverL2", "TEXT NULL"),
                    ("ApprovedL2At", "TEXT NULL"),
                    ("RejectReason", "TEXT NULL"),
                    ("CancelledAt", "TEXT NULL")
                ],
                ["PayrollRuns"] =
                [
                    ("ClosedAt", "TEXT NULL"),
                    ("ReopenReason", "TEXT NULL"),
                    ("ReopenedAt", "TEXT NULL"),
                    ("TotalGross", "NUMERIC NOT NULL DEFAULT 0"),
                    ("TotalEmployerCost", "NUMERIC NOT NULL DEFAULT 0")
                ],
                ["PayrollLines"] =
                [
                    ("ContractBaseSalary", "NUMERIC NOT NULL DEFAULT 0"),
                    ("InsuranceSalary", "NUMERIC NOT NULL DEFAULT 0"),
                    ("WageRegion", "INTEGER NOT NULL DEFAULT 1"),
                    ("DependentsCount", "INTEGER NOT NULL DEFAULT 0"),
                    ("StandardDays", "NUMERIC NOT NULL DEFAULT 26"),
                    ("PaidDays", "NUMERIC NOT NULL DEFAULT 26"),
                    ("UnpaidDays", "NUMERIC NOT NULL DEFAULT 0"),
                    ("OvertimeHours", "NUMERIC NOT NULL DEFAULT 0"),
                    ("OvertimePay", "NUMERIC NOT NULL DEFAULT 0"),
                    ("ExemptOtAmount", "NUMERIC NOT NULL DEFAULT 0"),
                    ("CommissionAmount", "NUMERIC NOT NULL DEFAULT 0"),
                    ("MealAllowance", "NUMERIC NOT NULL DEFAULT 0"),
                    ("TaxableAllowances", "NUMERIC NOT NULL DEFAULT 0"),
                    ("ExemptAllowances", "NUMERIC NOT NULL DEFAULT 0"),
                    ("GrossPay", "NUMERIC NOT NULL DEFAULT 0"),
                    ("InsEligible", "INTEGER NOT NULL DEFAULT 1"),
                    ("BhxhBhytBase", "NUMERIC NOT NULL DEFAULT 0"),
                    ("BhtnBase", "NUMERIC NOT NULL DEFAULT 0"),
                    ("BhxhEmp", "NUMERIC NOT NULL DEFAULT 0"),
                    ("BhytEmp", "NUMERIC NOT NULL DEFAULT 0"),
                    ("BhtnEmp", "NUMERIC NOT NULL DEFAULT 0"),
                    ("PersonalDeduction", "NUMERIC NOT NULL DEFAULT 11000000"),
                    ("DependentDeduction", "NUMERIC NOT NULL DEFAULT 0"),
                    ("TaxableIncome", "NUMERIC NOT NULL DEFAULT 0"),
                    ("AssessableIncome", "NUMERIC NOT NULL DEFAULT 0"),
                    ("PitTax", "NUMERIC NOT NULL DEFAULT 0"),
                    ("OtherDeduction", "NUMERIC NOT NULL DEFAULT 0"),
                    ("BhxhEr", "NUMERIC NOT NULL DEFAULT 0"),
                    ("BhytEr", "NUMERIC NOT NULL DEFAULT 0"),
                    ("BhtnEr", "NUMERIC NOT NULL DEFAULT 0"),
                    ("TradeUnionEr", "NUMERIC NOT NULL DEFAULT 0"),
                    ("TotalEmployerCost", "NUMERIC NOT NULL DEFAULT 0")
                ]
            };

            foreach (var (table, cols) in colsByTable)
            {
                var existingCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var pragma = conn.CreateCommand())
                {
                    pragma.CommandText = $"PRAGMA table_info(\"{table}\")";
                    using var reader = await pragma.ExecuteReaderAsync();
                    while (await reader.ReadAsync()) existingCols.Add(reader.GetString(1));
                }
                foreach (var (col, def) in cols)
                {
                    if (existingCols.Contains(col)) continue;
                    using var alter = conn.CreateCommand();
                    alter.CommandText = $"ALTER TABLE \"{table}\" ADD COLUMN \"{col}\" {def}";
                    await alter.ExecuteNonQueryAsync();
                }
            }
        }
        finally
        {
            if (shouldClose) await conn.CloseAsync();
        }
    }
}
