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
        await VinaCore.Data.VinaEfSchemaHealer.EnsureSchemaAsync(db);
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

        await SeedWave23EnterpriseDataAsync(db, orgId, deptMap, empMap, today);
    }

    private static async Task SeedWave23EnterpriseDataAsync(
        AppDbContext db,
        Guid orgId,
        Dictionary<string, Department> deptMap,
        Dictionary<string, Employee> empMap,
        DateTime today)
    {
        // 1. WorkShifts
        var shiftDefs = new (string Code, string Name, string Start, string End, int BreakMin, decimal StdHours, int GraceMin, bool Overnight)[]
        {
            ("CA-HC", "Ca Hành chính Văn phòng", "08:00", "17:30", 90, 8.0m, 30, false),
            ("CA-XUONG", "Ca Xưởng Kỹ thuật (Sáng–Chiều)", "07:50", "17:20", 90, 8.0m, 15, false),
            ("CA-LIVE", "Ca Livestream & CSKH TMĐT", "13:00", "21:30", 30, 8.0m, 15, false)
        };
        var existingShifts = await db.WorkShifts.IgnoreQueryFilters().Where(s => s.OrgId == orgId).ToListAsync();
        var shiftMap = existingShifts.ToDictionary(s => s.Code, StringComparer.OrdinalIgnoreCase);
        bool addedShifts = false;
        foreach (var sd in shiftDefs)
        {
            if (!shiftMap.ContainsKey(sd.Code))
            {
                var sh = new WorkShift
                {
                    OrgId = orgId, Code = sd.Code, Name = sd.Name, StartTime = sd.Start, EndTime = sd.End,
                    BreakMinutes = sd.BreakMin, StandardHours = sd.StdHours, GraceLateMinutes = sd.GraceMin,
                    IsOvernight = sd.Overnight, IsActive = true
                };
                db.WorkShifts.Add(sh);
                shiftMap[sd.Code] = sh;
                addedShifts = true;
            }
        }
        if (addedShifts) await db.SaveChangesAsync();

        if (!await db.ShiftSchedules.IgnoreQueryFilters().AnyAsync(s => s.OrgId == orgId))
        {
            var hcShift = shiftMap.GetValueOrDefault("CA-HC");
            var xuongShift = shiftMap.GetValueOrDefault("CA-XUONG");
            var liveShift = shiftMap.GetValueOrDefault("CA-LIVE");
            var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            foreach (var emp in empMap.Values.Take(12))
            {
                var sh = emp.Code is "NV0014" or "NV0015" or "NV0016" ? xuongShift
                    : emp.Code == "NV0024" ? liveShift : hcShift;
                if (sh == null) continue;
                for (int d = 0; d < 6; d++)
                {
                    db.ShiftSchedules.Add(new ShiftSchedule
                    {
                        OrgId = orgId, EmployeeId = emp.Id, ShiftId = sh.Id, WorkDate = monday.AddDays(d),
                        IsDayOff = false, Note = sh.Code
                    });
                }
            }
            await db.SaveChangesAsync();
        }

        // 2. StatutoryPolicyConfig
        if (!await db.StatutoryPolicyConfigs.IgnoreQueryFilters().AnyAsync(p => p.OrgId == orgId))
        {
            db.StatutoryPolicyConfigs.Add(new StatutoryPolicyConfig
            {
                OrgId = orgId,
                PolicyName = "Chính sách BHXH 41/2024/QH15 & Thuế TNCN VN 2024–2026",
                EffectiveFrom = new DateTime(2024, 7, 1),
                ReferenceBaseAmount = 2_340_000m,
                BhxhCapMultiplier = 20,
                MinWageRegion1 = 4_960_000m,
                MinWageRegion2 = 4_410_000m,
                MinWageRegion3 = 3_860_000m,
                MinWageRegion4 = 3_450_000m,
                PersonalDeduction = 11_000_000m,
                DependentDeduction = 4_400_000m,
                MealTaxExemptLimit = 730_000m,
                IsActive = true
            });
            await db.SaveChangesAsync();
        }

        // 3. ATS Recruitment Pipeline (Requisitions, Candidates, Interview Scorecards)
        if (!await db.JobRequisitions.IgnoreQueryFilters().AnyAsync(r => r.OrgId == orgId))
        {
            var reqDefs = new JobRequisition[]
            {
                new() { OrgId = orgId, Code = "REQ-2026-01", Title = "Kỹ sư Fullstack .NET 8 / React", DepartmentId = deptMap.GetValueOrDefault("CNTT")?.Id, HeadcountTarget = 2, HiredCount = 0, SalaryMin = 24_000_000m, SalaryMax = 35_000_000m, EmploymentType = "Toàn thời gian", Priority = "High", TargetDate = today.AddDays(20), Status = RequisitionStatus.Interviewing, HiringManagerName = "Vũ Minh Đức", Description = "Phát triển hệ thống ERP & HRM nội bộ trên .NET 8, React 18, PostgreSQL." },
                new() { OrgId = orgId, Code = "REQ-2026-02", Title = "Chuyên viên Kinh doanh B2B Miền Bắc", DepartmentId = deptMap.GetValueOrDefault("KD")?.Id, HeadcountTarget = 3, HiredCount = 1, SalaryMin = 15_000_000m, SalaryMax = 25_000_000m, EmploymentType = "Toàn thời gian", Priority = "High", TargetDate = today.AddDays(15), Status = RequisitionStatus.Open, HiringManagerName = "Nguyễn Văn An", Description = "Mở rộng đại lý phân phối B2B & chăm sóc tài khoản doanh nghiệp." },
                new() { OrgId = orgId, Code = "REQ-2026-03", Title = "Kỹ thuật viên Chẩn đoán Điện Ô tô", DepartmentId = deptMap.GetValueOrDefault("DV")?.Id, HeadcountTarget = 2, HiredCount = 0, SalaryMin = 16_000_000m, SalaryMax = 24_000_000m, EmploymentType = "Toàn thời gian", Priority = "Normal", TargetDate = today.AddDays(30), Status = RequisitionStatus.Interviewing, HiringManagerName = "Đỗ Thanh Tùng", Description = "Xử lý pan điện thân xe, chẩn đoán hệ thống hybrid tại Xưởng Dịch vụ." },
                new() { OrgId = orgId, Code = "REQ-2026-04", Title = "Chuyên viên Vận hành Sàn Shopee/TikTok", DepartmentId = deptMap.GetValueOrDefault("TMDT")?.Id, HeadcountTarget = 2, HiredCount = 0, SalaryMin = 13_500_000m, SalaryMax = 19_000_000m, EmploymentType = "Toàn thời gian", Priority = "Normal", TargetDate = today.AddDays(25), Status = RequisitionStatus.Open, HiringManagerName = "Nguyễn Hải Đăng", Description = "Quản lý gian hàng Mall, tối ưu quảng cáo & đối soát COD sàn." }
            };
            db.JobRequisitions.AddRange(reqDefs);
            await db.SaveChangesAsync();

            var reqMap = reqDefs.ToDictionary(r => r.Code);
            var candDefs = new Candidate[]
            {
                new() { OrgId = orgId, Code = "UV-0001", RequisitionId = reqMap["REQ-2026-01"].Id, FullName = "Trần Minh Khoa", Email = "khoa.tm@devmail.vn", Phone = "0912345001", Source = "LinkedIn", Stage = CandidateStage.OfferSent, ExpectedSalary = 29_000_000m, OfferedSalary = 30_000_000m, OfferValidUntil = today.AddDays(5), ResumeNote = "5 năm kinh nghiệm .NET 8, React, PostgreSQL & Docker." },
                new() { OrgId = orgId, Code = "UV-0002", RequisitionId = reqMap["REQ-2026-01"].Id, FullName = "Nguyễn Thảo Vy", Email = "vy.nt@techmail.vn", Phone = "0912345002", Source = "TopCV", Stage = CandidateStage.TechnicalTest, ExpectedSalary = 25_000_000m, OfferedSalary = 0m, ResumeNote = "3 năm Frontend React/TypeScript, mạnh UI/UX Responsive." },
                new() { OrgId = orgId, Code = "UV-0003", RequisitionId = reqMap["REQ-2026-02"].Id, FullName = "Lê Hoàng Nam", Email = "nam.lh@sales.vn", Phone = "0912345003", Source = "VietnamWorks", Stage = CandidateStage.Hired, ExpectedSalary = 17_000_000m, OfferedSalary = 18_000_000m, OfferAcceptedAt = today.AddDays(-2), HiredEmployeeId = empMap.GetValueOrDefault("NV0012")?.Id, ResumeNote = "Đã ký Offer nhận việc phòng Kinh doanh B2B." },
                new() { OrgId = orgId, Code = "UV-0004", RequisitionId = reqMap["REQ-2026-02"].Id, FullName = "Phạm Bích Diệp", Email = "diep.pb@gmail.com", Phone = "0912345004", Source = "Referral", Stage = CandidateStage.FinalInterview, ExpectedSalary = 19_000_000m, ResumeNote = "4 năm B2B phân phối miền Bắc, có sẵn tập khách hàng." },
                new() { OrgId = orgId, Code = "UV-0005", RequisitionId = reqMap["REQ-2026-03"].Id, FullName = "Võ Quốc Thịnh", Email = "thinh.vq@autotech.vn", Phone = "0912345005", Source = "Direct", Stage = CandidateStage.Interview1, ExpectedSalary = 20_000_000m, ResumeNote = "Chứng chỉ KTV bậc 4/5 điện thân xe & GDS." },
                new() { OrgId = orgId, Code = "UV-0006", RequisitionId = reqMap["REQ-2026-04"].Id, FullName = "Đặng Ngọc Ánh", Email = "anh.dn@ecom.vn", Phone = "0912345006", Source = "TopCV", Stage = CandidateStage.Screening, ExpectedSalary = 15_500_000m, ResumeNote = "Quản trị gian hàng Shopee Mall doanh số 2.5 tỷ/tháng." }
            };
            db.Candidates.AddRange(candDefs);
            await db.SaveChangesAsync();

            var candMap = candDefs.ToDictionary(c => c.Code);
            db.InterviewScorecards.AddRange(
                new InterviewScorecard { OrgId = orgId, CandidateId = candMap["UV-0001"].Id, RoundName = "Vòng 1: Technical Architecture", InterviewerName = "Vũ Minh Đức", ScheduledAt = today.AddDays(-5), TechnicalScore = 9.2m, CultureScore = 8.8m, CommunicationScore = 8.5m, OverallScore = 8.9m, Recommendation = InterviewRecommendation.StrongHire, Notes = "Nắm chắc EF Core, tối ưu query PostgreSQL và React SPA." },
                new InterviewScorecard { OrgId = orgId, CandidateId = candMap["UV-0001"].Id, RoundName = "Vòng 2: Ban Giám đốc & Culture", InterviewerName = "Ngô Phương Thảo", ScheduledAt = today.AddDays(-2), TechnicalScore = 9.0m, CultureScore = 9.2m, CommunicationScore = 9.0m, OverallScore = 9.1m, Recommendation = InterviewRecommendation.StrongHire, Notes = "Tư duy hệ thống tốt, đề xuất phát hành Offer 30M." },
                new InterviewScorecard { OrgId = orgId, CandidateId = candMap["UV-0002"].Id, RoundName = "Vòng 1: Sàng lọc UI/UX", InterviewerName = "Vũ Minh Đức", ScheduledAt = today.AddDays(-1), TechnicalScore = 8.2m, CultureScore = 8.5m, CommunicationScore = 8.4m, OverallScore = 8.3m, Recommendation = InterviewRecommendation.Hire, Notes = "Code sạch, gửi bài test React trong 48h." },
                new InterviewScorecard { OrgId = orgId, CandidateId = candMap["UV-0004"].Id, RoundName = "Vòng 1: Kinh doanh B2B", InterviewerName = "Nguyễn Văn An", ScheduledAt = today.AddDays(-3), TechnicalScore = 8.5m, CultureScore = 8.7m, CommunicationScore = 9.0m, OverallScore = 8.7m, Recommendation = InterviewRecommendation.Hire, Notes = "Kỹ năng đàm phán hợp đồng tốt, chuyển vòng GĐ." }
            );
            await db.SaveChangesAsync();
        }

        // 4. Onboarding / Offboarding Checklists
        if (!await db.EmployeeChecklists.IgnoreQueryFilters().AnyAsync(c => c.OrgId == orgId))
        {
            var eNew1 = empMap.GetValueOrDefault("NV0007");
            var eNew2 = empMap.GetValueOrDefault("NV0026");
            var eNew3 = empMap.GetValueOrDefault("NV0023");
            if (eNew1 != null)
            {
                var cl1 = new EmployeeChecklist
                {
                    OrgId = orgId, EmployeeId = eNew1.Id, FlowType = ChecklistFlowType.Onboarding,
                    Title = $"Onboarding — {eNew1.FullName} ({eNew1.Position})", TargetDate = today.AddDays(5), Status = ChecklistStatus.InProgress,
                    Notes = "Đang hoàn tất đào tạo quy trình kho Thủ Đức"
                };
                cl1.Items.AddRange(new[]
                {
                    new EmployeeChecklistItem { OrgId = orgId, Category = "HR", Title = "Ký HĐLĐ thử việc & Nộp hồ sơ CCCD/BHXH", AssigneeRole = "HR", IsCompleted = true, CompletedBy = "Hoàng Lan Hương", CompletedAt = today.AddDays(-4), SortOrder = 1 },
                    new EmployeeChecklistItem { OrgId = orgId, Category = "IT", Title = "Cấp tài khoản Email & MiniSSO", AssigneeRole = "IT", IsCompleted = true, CompletedBy = "Vũ Minh Đức", CompletedAt = today.AddDays(-3), SortOrder = 2 },
                    new EmployeeChecklistItem { OrgId = orgId, Category = "Facility", Title = "Cấp đồng phục kho, thẻ ra vào & máy quét mã vạch", AssigneeRole = "Admin", IsCompleted = true, CompletedBy = "Phạm Thu Dung", CompletedAt = today.AddDays(-2), SortOrder = 3 },
                    new EmployeeChecklistItem { OrgId = orgId, Category = "Training", Title = "Đào tạo an toàn vận hành xe nâng & WMS", AssigneeRole = "Manager", IsCompleted = false, SortOrder = 4 }
                });
                db.EmployeeChecklists.Add(cl1);
            }
            if (eNew2 != null)
            {
                var cl2 = new EmployeeChecklist
                {
                    OrgId = orgId, EmployeeId = eNew2.Id, FlowType = ChecklistFlowType.Onboarding,
                    Title = $"Onboarding — {eNew2.FullName} ({eNew2.Position})", TargetDate = today.AddDays(7), Status = ChecklistStatus.InProgress,
                    Notes = "Hội nhập CSKH & Zalo OA"
                };
                cl2.Items.AddRange(new[]
                {
                    new EmployeeChecklistItem { OrgId = orgId, Category = "HR", Title = "Ký HĐLĐ & Cam kết bảo mật dữ liệu khách hàng (NĐ13)", AssigneeRole = "HR", IsCompleted = true, CompletedBy = "Hoàng Lan Hương", CompletedAt = today.AddDays(-2), SortOrder = 1 },
                    new EmployeeChecklistItem { OrgId = orgId, Category = "IT", Title = "Cấp Laptop, tai nghe & quyền truy cập CRM/Zalo OA", AssigneeRole = "IT", IsCompleted = false, SortOrder = 2 },
                    new EmployeeChecklistItem { OrgId = orgId, Category = "Training", Title = "Đào tạo kịch bản CSAT 24h/72h sau bán hàng", AssigneeRole = "Manager", IsCompleted = false, SortOrder = 3 }
                });
                db.EmployeeChecklists.Add(cl2);
            }
            if (eNew3 != null)
            {
                var cl3 = new EmployeeChecklist
                {
                    OrgId = orgId, EmployeeId = eNew3.Id, FlowType = ChecklistFlowType.Offboarding,
                    Title = $"Bàn giao nội bộ — {eNew3.FullName} (Điều chuyển bộ phận)", TargetDate = today.AddDays(3), Status = ChecklistStatus.InProgress,
                    Notes = "Bàn giao chứng từ COD & VietQR sang tổ mới"
                };
                cl3.Items.AddRange(new[]
                {
                    new EmployeeChecklistItem { OrgId = orgId, Category = "Finance", Title = "Chốt số dư công nợ COD & đối soát VietQR tháng", AssigneeRole = "Kế toán", IsCompleted = true, CompletedBy = "Lê Hoàng Cường", CompletedAt = today.AddDays(-1), SortOrder = 1 },
                    new EmployeeChecklistItem { OrgId = orgId, Category = "IT", Title = "Thu hồi quyền duyệt chi ngân hàng cũ & cập nhật role mới", AssigneeRole = "IT", IsCompleted = false, SortOrder = 2 }
                });
                db.EmployeeChecklists.Add(cl3);
            }
            await db.SaveChangesAsync();
        }

        // 5. OKR / KPI Performance Review Cycles
        if (!await db.PerformanceCycles.IgnoreQueryFilters().AnyAsync(p => p.OrgId == orgId))
        {
            var q1 = new PerformanceCycle { OrgId = orgId, Code = "OKR-2026-Q1", Name = "Đánh giá OKR / KPI Quý 1/2026", PeriodType = "Quarterly", StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2026, 3, 31), Status = PerformanceCycleStatus.Closed };
            var q2 = new PerformanceCycle { OrgId = orgId, Code = "OKR-2026-Q2", Name = "Đánh giá OKR / KPI Quý 2/2026", PeriodType = "Quarterly", StartDate = new DateTime(2026, 4, 1), EndDate = new DateTime(2026, 6, 30), Status = PerformanceCycleStatus.Active };
            db.PerformanceCycles.AddRange(q1, q2);
            await db.SaveChangesAsync();

            var reviewSpecs = new (string EmpCode, int CycleId, string Reviewer, string Obj, string Kr, decimal Self, decimal Mgr, PerformanceReviewStatus St, string Feedback)[]
            {
                ("NV0001", q2.Id, "Trịnh Minh Quân", "Tăng trưởng doanh số B2B Miền Bắc +25%", "KR1: Đạt 3.2 tỷ doanh số; KR2: Mở 12 đại lý mới; KR3: Tỷ lệ hoàn COD < 2%", 88m, 91m, PerformanceReviewStatus.Calibrated, "Vượt chỉ tiêu doanh số, kiểm soát công nợ đại lý tốt."),
                ("NV0005", q2.Id, "Ngô Phương Thảo", "Hoàn thiện nền tảng MiniHR & Tối ưu Render 512MB", "KR1: 100% React SPA; KR2: RAM < 256MB không OOM; KR3: 0 lỗi P1", 92m, 94m, PerformanceReviewStatus.Acknowledged, "Xuất sắc trong chuyển đổi PdfSharpCore & tối ưu hiệu năng."),
                ("NV0014", q2.Id, "Ngô Phương Thảo", "Nâng cao hiệu suất KTV Xưởng & First-Time-Fix", "KR1: FTF >= 96%; KR2: Billable hours >= 165h/KTV; KR3: CSAT >= 4.8/5", 85m, 86m, PerformanceReviewStatus.ManagerReviewed, "Xưởng vận hành ổn định, giảm tỷ lệ xe quay lại bảo hành."),
                ("NV0011", q2.Id, "Nguyễn Văn An", "Tối ưu doanh số Sàn Shopee Mall & TikTok Shop", "KR1: Doanh thu thuần 1.8 tỷ; KR2: Tỷ lệ hủy/hoàn < 4%; KR3: ROAS >= 4.2", 82m, 0m, PerformanceReviewStatus.SelfSubmitted, "Đã đạt 105% mục tiêu doanh thu trước hạn 10 ngày."),
                ("NV0003", q2.Id, "Trịnh Minh Quân", "Chuẩn hóa quyết toán thuế TNCN & BHXH 41/2024", "KR1: 100% bảng lương chốt đúng hạn ngày 05; KR2: Sai sót kê khai = 0", 86m, 88m, PerformanceReviewStatus.Calibrated, "Kê khai D02-LT và 05/KK-TNCN chính xác, minh bạch."),
                ("NV0024", q1.Id, "Nguyễn Văn An", "Mở rộng mạng lưới KOC & Phiên Livestream 12.12", "KR1: 24 phiên Live; KR2: GMV 1.2 tỷ", 84m, 85m, PerformanceReviewStatus.Acknowledged, "Hoàn thành vượt kế hoạch Q1.")
            };

            foreach (var rs in reviewSpecs)
            {
                if (!empMap.TryGetValue(rs.EmpCode, out var emp)) continue;
                decimal finalScore = rs.Mgr > 0 ? Math.Round(rs.Mgr * 0.7m + rs.Self * 0.3m, 1) : rs.Self;
                db.PerformanceReviews.Add(new PerformanceReview
                {
                    OrgId = orgId,
                    CycleId = rs.CycleId,
                    EmployeeId = emp.Id,
                    ReviewerName = rs.Reviewer,
                    ObjectiveTitle = rs.Obj,
                    KeyResultsText = rs.Kr,
                    WeightPct = 100m,
                    SelfScore = rs.Self,
                    ManagerScore = rs.Mgr,
                    FinalScore = finalScore,
                    RatingGrade = HrService.ScoreToRatingGrade(finalScore),
                    Status = rs.St,
                    Feedback = rs.Feedback
                });
            }
            await db.SaveChangesAsync();
        }

        // 6. Initial Audit Log
        if (!await db.AuditLogs.IgnoreQueryFilters().AnyAsync(a => a.OrgId == orgId))
        {
            db.AuditLogs.AddRange(
                new AuditLog { OrgId = orgId, Actor = "Hoàng Lan Hương", Action = "PolicyInit", EntityName = "StatutoryPolicy", EntityId = "1", Summary = "Áp dụng mức tham chiếu 2.340.000đ (trần BHXH 46.8M) & LTTV NĐ 74/2024", CreatedAt = VnTime.Now.AddDays(-3) },
                new AuditLog { OrgId = orgId, Actor = "Trịnh Minh Quân", Action = "OfferSent", EntityName = "Candidate", EntityId = "UV-0001", Summary = "Phát hành Offer Letter 30.000.000đ cho Trần Minh Khoa (Kỹ sư Fullstack)", CreatedAt = VnTime.Now.AddDays(-1) },
                new AuditLog { OrgId = orgId, Actor = "Lê Hoàng Cường", Action = "PayrollCalc", EntityName = "PayrollRun", EntityId = VnTime.CurrentPeriod, Summary = $"Đồng bộ công, phép, OT & hoa hồng kỳ {VnTime.CurrentPeriod}", CreatedAt = VnTime.Now.AddHours(-4) }
            );
            await db.SaveChangesAsync();
        }

        // 7. Scheduled BI Pulse Subscriptions, Threshold Alert Rules & Alert History
        if (!await db.ReportPulseSubscriptions.IgnoreQueryFilters().AnyAsync(p => p.OrgId == orgId))
        {
            var nowUtc = DateTime.UtcNow;
            db.ReportPulseSubscriptions.AddRange(
                new ReportPulseSubscription
                {
                    OrgId = orgId,
                    Name = "Pulse Tổng chi phí Nhân sự (CTC) Hàng tuần",
                    PulseSchedule = "Weekly",
                    ReportKey = "payroll_cost",
                    CronExpr = "0 8 * * 1",
                    Format = "PDF",
                    ChannelsJson = "[\"Email\",\"InApp\"]",
                    RecipientsJson = "[\"quan.tm@vinacore.vn\",\"huong.hl@vinacore.vn\"]",
                    FiltersJson = "{\"tab\":\"ctc\"}",
                    LastSentAtUtc = nowUtc.AddDays(-2),
                    LastStatus = "Sent",
                    IsActive = true,
                    CreatedBy = "Hoàng Lan Hương",
                    CreatedAtUtc = nowUtc.AddDays(-14),
                    UpdatedAtUtc = nowUtc.AddDays(-2)
                },
                new ReportPulseSubscription
                {
                    OrgId = orgId,
                    Name = "Pulse Đối soát BHXH D02-LT & Thuế TNCN Cuối tháng",
                    PulseSchedule = "Monthly",
                    ReportKey = "bhxh_pit",
                    CronExpr = "0 9 25 * *",
                    Format = "XLSX",
                    ChannelsJson = "[\"Email\"]",
                    RecipientsJson = "[\"cuong.lh@vinacore.vn\",\"nguyet.dtm@vinacore.vn\"]",
                    FiltersJson = "{\"tab\":\"bhxh\"}",
                    LastSentAtUtc = nowUtc.AddDays(-7),
                    LastStatus = "Sent",
                    IsActive = true,
                    CreatedBy = "Lê Hoàng Cường",
                    CreatedAtUtc = nowUtc.AddDays(-20),
                    UpdatedAtUtc = nowUtc.AddDays(-7)
                },
                new ReportPulseSubscription
                {
                    OrgId = orgId,
                    Name = "Pulse Chuyên cần & Làm thêm giờ Cuối ngày",
                    PulseSchedule = "Daily",
                    ReportKey = "attendance_ot",
                    CronExpr = "30 17 * * 1-5",
                    Format = "Summary",
                    ChannelsJson = "[\"InApp\",\"Webhook\"]",
                    RecipientsJson = "[\"thao.np@vinacore.vn\",\"ops-alerts@vinacore.vn\"]",
                    FiltersJson = "{}",
                    LastSentAtUtc = nowUtc.AddHours(-12),
                    LastStatus = "Sent",
                    IsActive = true,
                    CreatedBy = "Ngô Phương Thảo",
                    CreatedAtUtc = nowUtc.AddDays(-10),
                    UpdatedAtUtc = nowUtc.AddHours(-12)
                }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.ThresholdAlertRules.IgnoreQueryFilters().AnyAsync(r => r.OrgId == orgId))
        {
            var nowUtc = DateTime.UtcNow;
            var rOt = new ThresholdAlertRule
            {
                OrgId = orgId,
                Name = "Cảnh báo Tăng ca Vượt ngưỡng 35h/tháng",
                MetricKey = "overtime_spike",
                Operator = "gt",
                ThresholdValue = 35m,
                CooldownMinutes = 120,
                Severity = "Critical",
                ChannelsJson = "[\"InApp\",\"Email\"]",
                RecipientsJson = "[\"huong.hl@vinacore.vn\",\"tung.dt@vinacore.vn\"]",
                IsActive = true,
                LastEvaluatedAtUtc = nowUtc.AddHours(-2),
                LastTriggeredAtUtc = nowUtc.AddHours(-2),
                CreatedBy = "Hoàng Lan Hương",
                CreatedAtUtc = nowUtc.AddDays(-10),
                UpdatedAtUtc = nowUtc.AddHours(-2)
            };
            var rAtt = new ThresholdAlertRule
            {
                OrgId = orgId,
                Name = "Cảnh báo Sụt giảm Tỷ lệ Chuyên cần (< 85%)",
                MetricKey = "attendance_drop",
                Operator = "lt",
                ThresholdValue = 85m,
                CooldownMinutes = 240,
                Severity = "Warning",
                ChannelsJson = "[\"InApp\"]",
                RecipientsJson = "[\"huong.hl@vinacore.vn\"]",
                IsActive = true,
                LastEvaluatedAtUtc = nowUtc.AddHours(-2),
                CreatedBy = "Hoàng Lan Hương",
                CreatedAtUtc = nowUtc.AddDays(-10),
                UpdatedAtUtc = nowUtc.AddHours(-2)
            };
            var rTurn = new ThresholdAlertRule
            {
                OrgId = orgId,
                Name = "Cảnh báo Tỷ lệ Nghỉ việc (> 10%)",
                MetricKey = "turnover_rate",
                Operator = "gt",
                ThresholdValue = 10m,
                CooldownMinutes = 1440,
                Severity = "Warning",
                ChannelsJson = "[\"Email\",\"InApp\"]",
                RecipientsJson = "[\"quan.tm@vinacore.vn\",\"huong.hl@vinacore.vn\"]",
                IsActive = true,
                LastEvaluatedAtUtc = nowUtc.AddHours(-6),
                CreatedBy = "Trịnh Minh Quân",
                CreatedAtUtc = nowUtc.AddDays(-15),
                UpdatedAtUtc = nowUtc.AddHours(-6)
            };
            var rPay = new ThresholdAlertRule
            {
                OrgId = orgId,
                Name = "Cảnh báo Biến động Quỹ lương CTC (> 12%)",
                MetricKey = "payroll_variance",
                Operator = "pctChange",
                ThresholdValue = 12m,
                CooldownMinutes = 360,
                Severity = "Critical",
                ChannelsJson = "[\"Email\",\"InApp\",\"Webhook\"]",
                RecipientsJson = "[\"quan.tm@vinacore.vn\",\"cuong.lh@vinacore.vn\"]",
                IsActive = true,
                LastEvaluatedAtUtc = nowUtc.AddHours(-3),
                CreatedBy = "Lê Hoàng Cường",
                CreatedAtUtc = nowUtc.AddDays(-12),
                UpdatedAtUtc = nowUtc.AddHours(-3)
            };
            db.ThresholdAlertRules.AddRange(rOt, rAtt, rTurn, rPay);
            await db.SaveChangesAsync();

            if (!await db.AlertHistoryEvents.IgnoreQueryFilters().AnyAsync(e => e.OrgId == orgId))
            {
                db.AlertHistoryEvents.AddRange(
                    new AlertHistoryEvent
                    {
                        OrgId = orgId,
                        RuleId = rOt.Id,
                        RuleName = rOt.Name,
                        MetricKey = rOt.MetricKey,
                        Operator = rOt.Operator,
                        ThresholdValue = rOt.ThresholdValue,
                        ObservedValue = 38.0m,
                        BaselineValue = 20.0m,
                        Severity = "Critical",
                        Status = "Triggered",
                        Message = "Phát hiện nhân sự NV0015 (Võ Văn Hậu) có tổng OT tháng đạt 38,0h vượt ngưỡng 35h (tiệm cận trần 40h/tháng).",
                        PayloadJson = "{\"employeeCode\":\"NV0015\",\"period\":\"" + VnTime.CurrentPeriod + "\",\"hours\":38.0}",
                        TriggeredAtUtc = nowUtc.AddHours(-2)
                    },
                    new AlertHistoryEvent
                    {
                        OrgId = orgId,
                        RuleId = rPay.Id,
                        RuleName = rPay.Name,
                        MetricKey = rPay.MetricKey,
                        Operator = rPay.Operator,
                        ThresholdValue = rPay.ThresholdValue,
                        ObservedValue = 14.25m,
                        BaselineValue = 12.00m,
                        Severity = "Info",
                        Status = "Acknowledged",
                        Message = "Biến động quỹ lương CTC tăng +14,25% so với kỳ trước do thưởng hoa hồng chiến dịch Mega Sale.",
                        PayloadJson = "{\"period\":\"" + VnTime.CurrentPeriod + "\",\"variancePct\":14.25}",
                        TriggeredAtUtc = nowUtc.AddDays(-3),
                        AcknowledgedBy = "Lê Hoàng Cường",
                        AcknowledgedAtUtc = nowUtc.AddDays(-2)
                    }
                );
                await db.SaveChangesAsync();
            }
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
            "ALTER TABLE minihr.\"Orgs\" ADD COLUMN IF NOT EXISTS \"TaxCode\" text NULL",
            "ALTER TABLE minihr.\"Orgs\" ADD COLUMN IF NOT EXISTS \"BusinessRegNo\" text NULL",
            "ALTER TABLE minihr.\"Orgs\" ADD COLUMN IF NOT EXISTS \"Address\" text NULL",
            "ALTER TABLE minihr.\"Orgs\" ADD COLUMN IF NOT EXISTS \"LegalRepresentative\" text NULL",
            "ALTER TABLE minihr.\"Orgs\" ADD COLUMN IF NOT EXISTS \"EntityType\" text NULL",
            "ALTER TABLE minihr.\"Orgs\" ADD COLUMN IF NOT EXISTS \"LogoUrl\" text NULL",
            "ALTER TABLE minihr.\"Orgs\" ADD COLUMN IF NOT EXISTS \"ParentOrgId\" uuid NULL",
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
            "ALTER TABLE minihr.\"PayrollLines\" ADD COLUMN IF NOT EXISTS \"TotalEmployerCost\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"Attendances\" ADD COLUMN IF NOT EXISTS \"ShiftId\" integer NULL",
            "ALTER TABLE minihr.\"Attendances\" ADD COLUMN IF NOT EXISTS \"LateMinutes\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE minihr.\"Attendances\" ADD COLUMN IF NOT EXISTS \"EarlyMinutes\" integer NOT NULL DEFAULT 0",
            "CREATE TABLE IF NOT EXISTS minihr.\"WorkShifts\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"Code\" text NOT NULL DEFAULT '', \"Name\" text NOT NULL DEFAULT '', \"StartTime\" text NOT NULL DEFAULT '08:00', \"EndTime\" text NOT NULL DEFAULT '17:30', \"BreakMinutes\" integer NOT NULL DEFAULT 90, \"StandardHours\" numeric(6,2) NOT NULL DEFAULT 8.0, \"GraceLateMinutes\" integer NOT NULL DEFAULT 15, \"IsOvernight\" boolean NOT NULL DEFAULT false, \"IsActive\" boolean NOT NULL DEFAULT true)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_WorkShifts_Org_Code\" ON minihr.\"WorkShifts\" (\"OrgId\", \"Code\")",
            "CREATE TABLE IF NOT EXISTS minihr.\"ShiftSchedules\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"EmployeeId\" integer NOT NULL, \"ShiftId\" integer NOT NULL, \"WorkDate\" timestamp NOT NULL, \"IsDayOff\" boolean NOT NULL DEFAULT false, \"Note\" text NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_ShiftSchedules_Org_Emp_Date\" ON minihr.\"ShiftSchedules\" (\"OrgId\", \"EmployeeId\", \"WorkDate\")",
            "CREATE TABLE IF NOT EXISTS minihr.\"JobRequisitions\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"Code\" text NOT NULL DEFAULT '', \"Title\" text NOT NULL DEFAULT '', \"DepartmentId\" integer NULL, \"HeadcountTarget\" integer NOT NULL DEFAULT 1, \"HiredCount\" integer NOT NULL DEFAULT 0, \"SalaryMin\" numeric(18,2) NOT NULL DEFAULT 0, \"SalaryMax\" numeric(18,2) NOT NULL DEFAULT 0, \"EmploymentType\" text NOT NULL DEFAULT 'Toàn thời gian', \"Priority\" text NOT NULL DEFAULT 'Normal', \"TargetDate\" timestamp NULL, \"Status\" integer NOT NULL DEFAULT 1, \"HiringManagerName\" text NULL, \"Description\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_JobRequisitions_Org_Code\" ON minihr.\"JobRequisitions\" (\"OrgId\", \"Code\")",
            "CREATE TABLE IF NOT EXISTS minihr.\"Candidates\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"Code\" text NOT NULL DEFAULT '', \"RequisitionId\" integer NOT NULL, \"FullName\" text NOT NULL DEFAULT '', \"Email\" text NULL, \"Phone\" text NULL, \"Source\" text NOT NULL DEFAULT 'TopCV', \"Stage\" integer NOT NULL DEFAULT 0, \"ExpectedSalary\" numeric(18,2) NOT NULL DEFAULT 0, \"OfferedSalary\" numeric(18,2) NOT NULL DEFAULT 0, \"OfferValidUntil\" timestamp NULL, \"OfferAcceptedAt\" timestamp NULL, \"HiredEmployeeId\" integer NULL, \"ResumeNote\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Candidates_Org_Code\" ON minihr.\"Candidates\" (\"OrgId\", \"Code\")",
            "CREATE TABLE IF NOT EXISTS minihr.\"InterviewScorecards\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"CandidateId\" integer NOT NULL, \"RoundName\" text NOT NULL DEFAULT '', \"InterviewerName\" text NOT NULL DEFAULT '', \"ScheduledAt\" timestamp NOT NULL DEFAULT now(), \"TechnicalScore\" numeric(5,2) NOT NULL DEFAULT 8, \"CultureScore\" numeric(5,2) NOT NULL DEFAULT 8, \"CommunicationScore\" numeric(5,2) NOT NULL DEFAULT 8, \"OverallScore\" numeric(5,2) NOT NULL DEFAULT 8, \"Recommendation\" integer NOT NULL DEFAULT 1, \"Notes\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE TABLE IF NOT EXISTS minihr.\"EmployeeChecklists\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"EmployeeId\" integer NOT NULL, \"FlowType\" integer NOT NULL DEFAULT 0, \"Title\" text NOT NULL DEFAULT '', \"TargetDate\" timestamp NOT NULL DEFAULT now(), \"Status\" integer NOT NULL DEFAULT 1, \"Notes\" text NULL, \"CompletedAt\" timestamp NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE TABLE IF NOT EXISTS minihr.\"EmployeeChecklistItems\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"ChecklistId\" integer NOT NULL, \"Category\" text NOT NULL DEFAULT 'HR', \"Title\" text NOT NULL DEFAULT '', \"AssigneeRole\" text NOT NULL DEFAULT 'HR', \"DueDate\" timestamp NULL, \"IsCompleted\" boolean NOT NULL DEFAULT false, \"CompletedBy\" text NULL, \"CompletedAt\" timestamp NULL, \"SortOrder\" integer NOT NULL DEFAULT 0)",
            "CREATE TABLE IF NOT EXISTS minihr.\"PerformanceCycles\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"Code\" text NOT NULL DEFAULT '', \"Name\" text NOT NULL DEFAULT '', \"PeriodType\" text NOT NULL DEFAULT 'Quarterly', \"StartDate\" timestamp NOT NULL DEFAULT now(), \"EndDate\" timestamp NOT NULL DEFAULT now(), \"Status\" integer NOT NULL DEFAULT 1, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_PerformanceCycles_Org_Code\" ON minihr.\"PerformanceCycles\" (\"OrgId\", \"Code\")",
            "CREATE TABLE IF NOT EXISTS minihr.\"PerformanceReviews\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"CycleId\" integer NOT NULL, \"EmployeeId\" integer NOT NULL, \"ReviewerName\" text NOT NULL DEFAULT '', \"ObjectiveTitle\" text NOT NULL DEFAULT '', \"KeyResultsText\" text NOT NULL DEFAULT '', \"WeightPct\" numeric(6,2) NOT NULL DEFAULT 100, \"SelfScore\" numeric(5,2) NOT NULL DEFAULT 0, \"ManagerScore\" numeric(5,2) NOT NULL DEFAULT 0, \"FinalScore\" numeric(5,2) NOT NULL DEFAULT 0, \"RatingGrade\" text NOT NULL DEFAULT 'A', \"Status\" integer NOT NULL DEFAULT 0, \"Feedback\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now(), \"UpdatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE TABLE IF NOT EXISTS minihr.\"StatutoryPolicyConfigs\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"PolicyName\" text NOT NULL DEFAULT '', \"EffectiveFrom\" timestamp NOT NULL DEFAULT now(), \"ReferenceBaseAmount\" numeric(18,2) NOT NULL DEFAULT 2340000, \"BhxhCapMultiplier\" integer NOT NULL DEFAULT 20, \"MinWageRegion1\" numeric(18,2) NOT NULL DEFAULT 4960000, \"MinWageRegion2\" numeric(18,2) NOT NULL DEFAULT 4410000, \"MinWageRegion3\" numeric(18,2) NOT NULL DEFAULT 3860000, \"MinWageRegion4\" numeric(18,2) NOT NULL DEFAULT 3450000, \"PersonalDeduction\" numeric(18,2) NOT NULL DEFAULT 11000000, \"DependentDeduction\" numeric(18,2) NOT NULL DEFAULT 4400000, \"MealTaxExemptLimit\" numeric(18,2) NOT NULL DEFAULT 730000, \"IsActive\" boolean NOT NULL DEFAULT true)",
            "CREATE TABLE IF NOT EXISTS minihr.\"AuditLogs\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"Actor\" text NOT NULL DEFAULT '', \"Action\" text NOT NULL DEFAULT '', \"EntityName\" text NOT NULL DEFAULT '', \"EntityId\" text NOT NULL DEFAULT '', \"Summary\" text NOT NULL DEFAULT '', \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE TABLE IF NOT EXISTS minihr.\"ApprovalStepRecords\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"EntityType\" text NOT NULL DEFAULT '', \"EntityId\" integer NOT NULL DEFAULT 0, \"StepOrder\" integer NOT NULL DEFAULT 1, \"StepName\" text NOT NULL DEFAULT '', \"Decision\" text NOT NULL DEFAULT '', \"Actor\" text NOT NULL DEFAULT '', \"ActorRole\" text NOT NULL DEFAULT '', \"Comment\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE TABLE IF NOT EXISTS minihr.\"PayrollLockApprovals\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"PayrollRunId\" integer NOT NULL, \"Period\" text NOT NULL DEFAULT '', \"Stage\" text NOT NULL DEFAULT 'Draft', \"IsImmutableLocked\" boolean NOT NULL DEFAULT false, \"LockHash\" text NULL, \"SubmittedBy\" text NULL, \"SubmittedAt\" timestamp NULL, \"HrApprovedBy\" text NULL, \"HrApprovedAt\" timestamp NULL, \"CfoApprovedBy\" text NULL, \"CfoApprovedAt\" timestamp NULL, \"DisbursedAt\" timestamp NULL, \"Notes\" text NULL, \"UpdatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_PayrollLockApprovals_Org_Run\" ON minihr.\"PayrollLockApprovals\" (\"OrgId\", \"PayrollRunId\")",
            "CREATE TABLE IF NOT EXISTS minihr.\"SharedSnapshots\" (\"Id\" uuid PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"ViewId\" text NULL, \"Title\" text NOT NULL DEFAULT '', \"FiltersJson\" text NOT NULL DEFAULT '{}', \"PayloadJson\" text NOT NULL DEFAULT '{}', \"Token\" text NOT NULL DEFAULT '', \"CreatedBy\" text NOT NULL DEFAULT '', \"CreatedAtUtc\" timestamp NOT NULL DEFAULT now(), \"ExpiresAtUtc\" timestamp NOT NULL DEFAULT now(), \"ViewCount\" integer NOT NULL DEFAULT 0, \"IsRevoked\" boolean NOT NULL DEFAULT false)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_SharedSnapshots_Token\" ON minihr.\"SharedSnapshots\" (\"Token\")",
            "CREATE TABLE IF NOT EXISTS minihr.\"ReportPulseSubscriptions\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"Name\" text NOT NULL DEFAULT '', \"PulseSchedule\" text NOT NULL DEFAULT 'Weekly', \"ReportKey\" text NOT NULL DEFAULT 'payroll_cost', \"CronExpr\" text NOT NULL DEFAULT '0 8 * * 1', \"Format\" text NOT NULL DEFAULT 'PDF', \"ChannelsJson\" text NOT NULL DEFAULT '[\"Email\",\"InApp\"]', \"RecipientsJson\" text NOT NULL DEFAULT '[]', \"FiltersJson\" text NOT NULL DEFAULT '{}', \"LastSentAtUtc\" timestamp NULL, \"LastStatus\" text NULL, \"IsActive\" boolean NOT NULL DEFAULT true, \"CreatedBy\" text NOT NULL DEFAULT '', \"CreatedAtUtc\" timestamp NOT NULL DEFAULT now(), \"UpdatedAtUtc\" timestamp NOT NULL DEFAULT now())",
            "CREATE INDEX IF NOT EXISTS \"IX_ReportPulseSubscriptions_Org_Active\" ON minihr.\"ReportPulseSubscriptions\" (\"OrgId\", \"IsActive\")",
            "CREATE TABLE IF NOT EXISTS minihr.\"ThresholdAlertRules\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"Name\" text NOT NULL DEFAULT '', \"MetricKey\" text NOT NULL DEFAULT 'overtime_spike', \"Operator\" text NOT NULL DEFAULT 'gt', \"ThresholdValue\" numeric(18,2) NOT NULL DEFAULT 0, \"CooldownMinutes\" integer NOT NULL DEFAULT 60, \"Severity\" text NOT NULL DEFAULT 'Warning', \"ChannelsJson\" text NOT NULL DEFAULT '[\"InApp\",\"Email\"]', \"RecipientsJson\" text NOT NULL DEFAULT '[]', \"IsActive\" boolean NOT NULL DEFAULT true, \"LastEvaluatedAtUtc\" timestamp NULL, \"LastTriggeredAtUtc\" timestamp NULL, \"CreatedBy\" text NOT NULL DEFAULT '', \"CreatedAtUtc\" timestamp NOT NULL DEFAULT now(), \"UpdatedAtUtc\" timestamp NOT NULL DEFAULT now())",
            "CREATE INDEX IF NOT EXISTS \"IX_ThresholdAlertRules_Org_Metric_Active\" ON minihr.\"ThresholdAlertRules\" (\"OrgId\", \"MetricKey\", \"IsActive\")",
            "CREATE TABLE IF NOT EXISTS minihr.\"AlertHistoryEvents\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"RuleId\" integer NULL, \"RuleName\" text NOT NULL DEFAULT '', \"MetricKey\" text NOT NULL DEFAULT '', \"Operator\" text NOT NULL DEFAULT 'gt', \"ThresholdValue\" numeric(18,2) NOT NULL DEFAULT 0, \"ObservedValue\" numeric(18,2) NOT NULL DEFAULT 0, \"BaselineValue\" numeric(18,2) NULL, \"Severity\" text NOT NULL DEFAULT 'Warning', \"Status\" text NOT NULL DEFAULT 'Triggered', \"Message\" text NOT NULL DEFAULT '', \"PayloadJson\" text NOT NULL DEFAULT '{}', \"TriggeredAtUtc\" timestamp NOT NULL DEFAULT now(), \"AcknowledgedBy\" text NULL, \"AcknowledgedAtUtc\" timestamp NULL)",
            "CREATE INDEX IF NOT EXISTS \"IX_AlertHistoryEvents_Org_Triggered\" ON minihr.\"AlertHistoryEvents\" (\"OrgId\", \"TriggeredAtUtc\")"
        };
        foreach (var t in tables)
            sql.Add($"ALTER TABLE minihr.\"{t}\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'");
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose) await conn.OpenAsync();
        try
        {
            foreach (var s in sql)
            {
                try
                {
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = s;
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (Exception ex) { Console.Error.WriteLine($"[MiniHR MigratePostgres] {ex.Message}"); }
            }
        }
        finally
        {
            if (shouldClose) await conn.CloseAsync();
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
                "CREATE TABLE IF NOT EXISTS \"CommissionRecords\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"EmployeeId\" INTEGER NOT NULL, \"PolicyId\" INTEGER NULL, \"Period\" TEXT NOT NULL, \"Mode\" INTEGER NOT NULL DEFAULT 0, \"GrossSales\" NUMERIC NOT NULL DEFAULT 0, \"CodReturns\" NUMERIC NOT NULL DEFAULT 0, \"NetRevenue\" NUMERIC NOT NULL DEFAULT 0, \"SalesTarget\" NUMERIC NOT NULL DEFAULT 0, \"AttainmentPct\" NUMERIC NOT NULL DEFAULT 0, \"AppliedRatePct\" NUMERIC NOT NULL DEFAULT 0, \"StandardBillableHours\" NUMERIC NOT NULL DEFAULT 0, \"SkillHourlyRate\" NUMERIC NOT NULL DEFAULT 0, \"QualityMultiplier\" NUMERIC NOT NULL DEFAULT 1.0, \"ComebackCount\" INTEGER NOT NULL DEFAULT 0, \"ComebackPenalty\" NUMERIC NOT NULL DEFAULT 0, \"CalculatedAmount\" NUMERIC NOT NULL DEFAULT 0, \"AdjustmentAmount\" NUMERIC NOT NULL DEFAULT 0, \"FinalAmount\" NUMERIC NOT NULL DEFAULT 0, \"Status\" INTEGER NOT NULL DEFAULT 1, \"ApprovedBy\" TEXT NULL, \"ApprovedAt\" TEXT NULL, \"Note\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL)",
                "CREATE TABLE IF NOT EXISTS \"WorkShifts\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"Code\" TEXT NOT NULL, \"Name\" TEXT NOT NULL, \"StartTime\" TEXT NOT NULL DEFAULT '08:00', \"EndTime\" TEXT NOT NULL DEFAULT '17:30', \"BreakMinutes\" INTEGER NOT NULL DEFAULT 90, \"StandardHours\" NUMERIC NOT NULL DEFAULT 8.0, \"GraceLateMinutes\" INTEGER NOT NULL DEFAULT 15, \"IsOvernight\" INTEGER NOT NULL DEFAULT 0, \"IsActive\" INTEGER NOT NULL DEFAULT 1)",
                "CREATE TABLE IF NOT EXISTS \"ShiftSchedules\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"EmployeeId\" INTEGER NOT NULL, \"ShiftId\" INTEGER NOT NULL, \"WorkDate\" TEXT NOT NULL, \"IsDayOff\" INTEGER NOT NULL DEFAULT 0, \"Note\" TEXT NULL)",
                "CREATE TABLE IF NOT EXISTS \"JobRequisitions\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"Code\" TEXT NOT NULL, \"Title\" TEXT NOT NULL, \"DepartmentId\" INTEGER NULL, \"HeadcountTarget\" INTEGER NOT NULL DEFAULT 1, \"HiredCount\" INTEGER NOT NULL DEFAULT 0, \"SalaryMin\" NUMERIC NOT NULL DEFAULT 0, \"SalaryMax\" NUMERIC NOT NULL DEFAULT 0, \"EmploymentType\" TEXT NOT NULL DEFAULT 'Toàn thời gian', \"Priority\" TEXT NOT NULL DEFAULT 'Normal', \"TargetDate\" TEXT NULL, \"Status\" INTEGER NOT NULL DEFAULT 1, \"HiringManagerName\" TEXT NULL, \"Description\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL)",
                "CREATE TABLE IF NOT EXISTS \"Candidates\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"Code\" TEXT NOT NULL, \"RequisitionId\" INTEGER NOT NULL, \"FullName\" TEXT NOT NULL, \"Email\" TEXT NULL, \"Phone\" TEXT NULL, \"Source\" TEXT NOT NULL DEFAULT 'TopCV', \"Stage\" INTEGER NOT NULL DEFAULT 0, \"ExpectedSalary\" NUMERIC NOT NULL DEFAULT 0, \"OfferedSalary\" NUMERIC NOT NULL DEFAULT 0, \"OfferValidUntil\" TEXT NULL, \"OfferAcceptedAt\" TEXT NULL, \"HiredEmployeeId\" INTEGER NULL, \"ResumeNote\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL)",
                "CREATE TABLE IF NOT EXISTS \"InterviewScorecards\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CandidateId\" INTEGER NOT NULL, \"RoundName\" TEXT NOT NULL DEFAULT '', \"InterviewerName\" TEXT NOT NULL DEFAULT '', \"ScheduledAt\" TEXT NOT NULL, \"TechnicalScore\" NUMERIC NOT NULL DEFAULT 8, \"CultureScore\" NUMERIC NOT NULL DEFAULT 8, \"CommunicationScore\" NUMERIC NOT NULL DEFAULT 8, \"OverallScore\" NUMERIC NOT NULL DEFAULT 8, \"Recommendation\" INTEGER NOT NULL DEFAULT 1, \"Notes\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL)",
                "CREATE TABLE IF NOT EXISTS \"EmployeeChecklists\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"EmployeeId\" INTEGER NOT NULL, \"FlowType\" INTEGER NOT NULL DEFAULT 0, \"Title\" TEXT NOT NULL DEFAULT '', \"TargetDate\" TEXT NOT NULL, \"Status\" INTEGER NOT NULL DEFAULT 1, \"Notes\" TEXT NULL, \"CompletedAt\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL)",
                "CREATE TABLE IF NOT EXISTS \"EmployeeChecklistItems\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"ChecklistId\" INTEGER NOT NULL, \"Category\" TEXT NOT NULL DEFAULT 'HR', \"Title\" TEXT NOT NULL DEFAULT '', \"AssigneeRole\" TEXT NOT NULL DEFAULT 'HR', \"DueDate\" TEXT NULL, \"IsCompleted\" INTEGER NOT NULL DEFAULT 0, \"CompletedBy\" TEXT NULL, \"CompletedAt\" TEXT NULL, \"SortOrder\" INTEGER NOT NULL DEFAULT 0)",
                "CREATE TABLE IF NOT EXISTS \"PerformanceCycles\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"Code\" TEXT NOT NULL, \"Name\" TEXT NOT NULL, \"PeriodType\" TEXT NOT NULL DEFAULT 'Quarterly', \"StartDate\" TEXT NOT NULL, \"EndDate\" TEXT NOT NULL, \"Status\" INTEGER NOT NULL DEFAULT 1, \"CreatedAt\" TEXT NOT NULL)",
                "CREATE TABLE IF NOT EXISTS \"PerformanceReviews\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CycleId\" INTEGER NOT NULL, \"EmployeeId\" INTEGER NOT NULL, \"ReviewerName\" TEXT NOT NULL DEFAULT '', \"ObjectiveTitle\" TEXT NOT NULL DEFAULT '', \"KeyResultsText\" TEXT NOT NULL DEFAULT '', \"WeightPct\" NUMERIC NOT NULL DEFAULT 100, \"SelfScore\" NUMERIC NOT NULL DEFAULT 0, \"ManagerScore\" NUMERIC NOT NULL DEFAULT 0, \"FinalScore\" NUMERIC NOT NULL DEFAULT 0, \"RatingGrade\" TEXT NOT NULL DEFAULT 'A', \"Status\" INTEGER NOT NULL DEFAULT 0, \"Feedback\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL)",
                "CREATE TABLE IF NOT EXISTS \"StatutoryPolicyConfigs\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"PolicyName\" TEXT NOT NULL DEFAULT '', \"EffectiveFrom\" TEXT NOT NULL, \"ReferenceBaseAmount\" NUMERIC NOT NULL DEFAULT 2340000, \"BhxhCapMultiplier\" INTEGER NOT NULL DEFAULT 20, \"MinWageRegion1\" NUMERIC NOT NULL DEFAULT 4960000, \"MinWageRegion2\" NUMERIC NOT NULL DEFAULT 4410000, \"MinWageRegion3\" NUMERIC NOT NULL DEFAULT 3860000, \"MinWageRegion4\" NUMERIC NOT NULL DEFAULT 3450000, \"PersonalDeduction\" NUMERIC NOT NULL DEFAULT 11000000, \"DependentDeduction\" NUMERIC NOT NULL DEFAULT 4400000, \"MealTaxExemptLimit\" NUMERIC NOT NULL DEFAULT 730000, \"IsActive\" INTEGER NOT NULL DEFAULT 1)",
                "CREATE TABLE IF NOT EXISTS \"AuditLogs\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"Actor\" TEXT NOT NULL DEFAULT '', \"Action\" TEXT NOT NULL DEFAULT '', \"EntityName\" TEXT NOT NULL DEFAULT '', \"EntityId\" TEXT NOT NULL DEFAULT '', \"Summary\" TEXT NOT NULL DEFAULT '', \"CreatedAt\" TEXT NOT NULL)",
                "CREATE TABLE IF NOT EXISTS \"ApprovalStepRecords\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"EntityType\" TEXT NOT NULL DEFAULT '', \"EntityId\" INTEGER NOT NULL DEFAULT 0, \"StepOrder\" INTEGER NOT NULL DEFAULT 1, \"StepName\" TEXT NOT NULL DEFAULT '', \"Decision\" TEXT NOT NULL DEFAULT '', \"Actor\" TEXT NOT NULL DEFAULT '', \"ActorRole\" TEXT NOT NULL DEFAULT '', \"Comment\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL)",
                "CREATE TABLE IF NOT EXISTS \"PayrollLockApprovals\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"PayrollRunId\" INTEGER NOT NULL, \"Period\" TEXT NOT NULL DEFAULT '', \"Stage\" TEXT NOT NULL DEFAULT 'Draft', \"IsImmutableLocked\" INTEGER NOT NULL DEFAULT 0, \"LockHash\" TEXT NULL, \"SubmittedBy\" TEXT NULL, \"SubmittedAt\" TEXT NULL, \"HrApprovedBy\" TEXT NULL, \"HrApprovedAt\" TEXT NULL, \"CfoApprovedBy\" TEXT NULL, \"CfoApprovedAt\" TEXT NULL, \"DisbursedAt\" TEXT NULL, \"Notes\" TEXT NULL, \"UpdatedAt\" TEXT NOT NULL)",
                "CREATE TABLE IF NOT EXISTS \"SharedSnapshots\" (\"Id\" TEXT PRIMARY KEY, \"OrgId\" TEXT NOT NULL, \"ViewId\" TEXT NULL, \"Title\" text NOT NULL DEFAULT '', \"FiltersJson\" TEXT NOT NULL DEFAULT '{}', \"PayloadJson\" TEXT NOT NULL DEFAULT '{}', \"Token\" TEXT NOT NULL DEFAULT '', \"CreatedBy\" TEXT NOT NULL DEFAULT '', \"CreatedAtUtc\" TEXT NOT NULL, \"ExpiresAtUtc\" TEXT NOT NULL, \"ViewCount\" INTEGER NOT NULL DEFAULT 0, \"IsRevoked\" INTEGER NOT NULL DEFAULT 0)",
                "CREATE TABLE IF NOT EXISTS \"ReportPulseSubscriptions\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"Name\" TEXT NOT NULL DEFAULT '', \"PulseSchedule\" TEXT NOT NULL DEFAULT 'Weekly', \"ReportKey\" TEXT NOT NULL DEFAULT 'payroll_cost', \"CronExpr\" TEXT NOT NULL DEFAULT '0 8 * * 1', \"Format\" TEXT NOT NULL DEFAULT 'PDF', \"ChannelsJson\" TEXT NOT NULL DEFAULT '[\"Email\",\"InApp\"]', \"RecipientsJson\" TEXT NOT NULL DEFAULT '[]', \"FiltersJson\" TEXT NOT NULL DEFAULT '{}', \"LastSentAtUtc\" TEXT NULL, \"LastStatus\" TEXT NULL, \"IsActive\" INTEGER NOT NULL DEFAULT 1, \"CreatedBy\" TEXT NOT NULL DEFAULT '', \"CreatedAtUtc\" TEXT NOT NULL, \"UpdatedAtUtc\" TEXT NOT NULL)",
                "CREATE TABLE IF NOT EXISTS \"ThresholdAlertRules\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"Name\" TEXT NOT NULL DEFAULT '', \"MetricKey\" TEXT NOT NULL DEFAULT 'overtime_spike', \"Operator\" TEXT NOT NULL DEFAULT 'gt', \"ThresholdValue\" NUMERIC NOT NULL DEFAULT 0, \"CooldownMinutes\" INTEGER NOT NULL DEFAULT 60, \"Severity\" TEXT NOT NULL DEFAULT 'Warning', \"ChannelsJson\" TEXT NOT NULL DEFAULT '[\"InApp\",\"Email\"]', \"RecipientsJson\" TEXT NOT NULL DEFAULT '[]', \"IsActive\" INTEGER NOT NULL DEFAULT 1, \"LastEvaluatedAtUtc\" TEXT NULL, \"LastTriggeredAtUtc\" TEXT NULL, \"CreatedBy\" TEXT NOT NULL DEFAULT '', \"CreatedAtUtc\" TEXT NOT NULL, \"UpdatedAtUtc\" TEXT NOT NULL)",
                "CREATE TABLE IF NOT EXISTS \"AlertHistoryEvents\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"RuleId\" INTEGER NULL, \"RuleName\" TEXT NOT NULL DEFAULT '', \"MetricKey\" TEXT NOT NULL DEFAULT '', \"Operator\" TEXT NOT NULL DEFAULT 'gt', \"ThresholdValue\" NUMERIC NOT NULL DEFAULT 0, \"ObservedValue\" NUMERIC NOT NULL DEFAULT 0, \"BaselineValue\" NUMERIC NULL, \"Severity\" TEXT NOT NULL DEFAULT 'Warning', \"Status\" TEXT NOT NULL DEFAULT 'Triggered', \"Message\" TEXT NOT NULL DEFAULT '', \"PayloadJson\" TEXT NOT NULL DEFAULT '{}', \"TriggeredAtUtc\" TEXT NOT NULL, \"AcknowledgedBy\" TEXT NULL, \"AcknowledgedAtUtc\" TEXT NULL)"
            };
            foreach (var ddl in tableCreates)
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = ddl;
                await cmd.ExecuteNonQueryAsync();
            }

            var colsByTable = new Dictionary<string, (string Col, string Def)[]>
            {
                ["Attendances"] =
                [
                    ("ShiftId", "INTEGER NULL"),
                    ("LateMinutes", "INTEGER NOT NULL DEFAULT 0"),
                    ("EarlyMinutes", "INTEGER NOT NULL DEFAULT 0")
                ],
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
