using Microsoft.EntityFrameworkCore;
using MiniHR.Models;

namespace MiniHR.Data;

public static class Seeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await MigratePostgresAsync(db);

        if (!await db.Orgs.AnyAsync(o => o.Id == TenantContext.DefaultOrgId))
        {
            db.Orgs.Add(new Org { Id = TenantContext.DefaultOrgId, Name = "VinaCore HR", ApiKey = TenantContext.DefaultApiKey });
            await db.SaveChangesAsync();
        }

        await SeedRichEnterpriseDataAsync(db);
    }

    /// <summary>Backfill phòng ban, nhân viên, nghỉ phép, chấm công &amp; bảng lương (BHXH 2024 + TNCN) — 100% idempotent.</summary>
    public static async Task SeedRichEnterpriseDataAsync(AppDbContext db)
    {
        var orgId = TenantContext.DefaultOrgId;
        var today = DateTime.Today;

        var deptDefs = new (string Code, string Name)[]
        {
            ("BGD", "Ban Giám đốc"),
            ("KD", "Kinh doanh"),
            ("TMDT", "Kinh doanh & TMĐT"),
            ("DV", "Xưởng Dịch vụ MiniService"),
            ("KHO", "Kho vận & Giao nhận"),
            ("XNK", "Kho vận & Hải quan"),
            ("KT", "Kế toán Tài chính"),
            ("PL", "Kế toán & Pháp lý"),
            ("CSKH", "CSKH & Marketing"),
            ("NS", "Nhân sự & Hành chính"),
            ("CNTT", "Công nghệ Thông tin")
        };

        var deptMap = new Dictionary<string, Department>(StringComparer.OrdinalIgnoreCase);
        bool addedDept = false;
        foreach (var dd in deptDefs)
        {
            var existing = await db.Departments.IgnoreQueryFilters()
                .FirstOrDefaultAsync(d => d.OrgId == orgId && d.Code == dd.Code);
            if (existing == null)
            {
                existing = new Department { OrgId = orgId, Code = dd.Code, Name = dd.Name };
                db.Departments.Add(existing);
                addedDept = true;
            }
            deptMap[dd.Code] = existing;
        }
        if (addedDept) await db.SaveChangesAsync();

        var empDefs = new (string Code, string FullName, string Position, string DeptCode, string Phone, string Email, decimal BaseSalary, int JoinMonthsAgo, EmpStatus Status, int AnnualLeave, int Dependents)[]
        {
            ("NV0001", "Nguyễn Văn An", "Trưởng phòng KD", "KD", "0901111111", "an.nv@vinacore.vn", 26_000_000, 36, EmpStatus.Active, 14, 1),
            ("NV0002", "Trần Thị Bình", "Chuyên viên Kinh doanh", "KD", "0902222222", "binh.tt@vinacore.vn", 14_500_000, 12, EmpStatus.Active, 12, 0),
            ("NV0003", "Lê Hoàng Cường", "Kế toán tổng hợp", "KT", "0903333333", "cuong.lh@vinacore.vn", 16_000_000, 14, EmpStatus.Active, 12, 1),
            ("NV0004", "Phạm Thu Dung", "Thủ kho chính", "KHO", "0904444444", "dung.pt@vinacore.vn", 11_500_000, 8, EmpStatus.Active, 12, 0),
            ("NV0005", "Vũ Minh Đức", "Kỹ sư Phần mềm", "CNTT", "0905555555", "duc.vm@vinacore.vn", 28_000_000, 24, EmpStatus.Active, 13, 1),
            ("NV0006", "Hoàng Lan Hương", "Chuyên viên C&B", "NS", "0906666666", "huong.hl@vinacore.vn", 15_500_000, 10, EmpStatus.Active, 12, 0),
            ("NV0007", "Đặng Quốc Khánh", "Điều phối Giao nhận", "KHO", "0907777777", "khanh.dq@vinacore.vn", 13_000_000, 5, EmpStatus.Active, 12, 0),
            ("NV0008", "Bùi Ngọc Mai", "Trưởng nhóm Digital", "KD", "0908888888", "mai.bn@vinacore.vn", 19_000_000, 24, EmpStatus.OnLeave, 13, 1),

            ("NV0009", "Trịnh Minh Quân", "Giám đốc Điều hành", "BGD", "0909100009", "quan.tm@vinacore.vn", 52_000_000, 48, EmpStatus.Active, 16, 2),
            ("NV0010", "Ngô Phương Thảo", "Phó Giám đốc Vận hành", "BGD", "0909100010", "thao.np@vinacore.vn", 42_000_000, 40, EmpStatus.Active, 15, 1),
            ("NV0011", "Nguyễn Hải Đăng", "Trưởng nhóm Kinh doanh TMĐT", "TMDT", "0909100011", "dang.nh@vinacore.vn", 22_500_000, 22, EmpStatus.Active, 13, 1),
            ("NV0012", "Lê Thị Kim Oanh", "Chuyên viên Sales B2B", "TMDT", "0909100012", "oanh.ltk@vinacore.vn", 16_500_000, 15, EmpStatus.Active, 12, 0),
            ("NV0013", "Phạm Gia Bảo", "Chuyên viên Vận hành Sàn Shopee/TikTok", "TMDT", "0909100013", "bao.pg@vinacore.vn", 14_000_000, 9, EmpStatus.Active, 12, 0),
            ("NV0014", "Đỗ Thanh Tùng", "Quản đốc Xưởng MiniService", "DV", "0909100014", "tung.dt@vinacore.vn", 25_000_000, 30, EmpStatus.Active, 14, 2),
            ("NV0015", "Võ Văn Hậu", "KTV Trưởng Điện - Chẩn đoán", "DV", "0909100015", "hau.vv@vinacore.vn", 18_500_000, 19, EmpStatus.Active, 12, 1),
            ("NV0016", "Huỳnh Tấn Phát", "Kỹ thuật viên Máy gầm", "DV", "0909100016", "phat.ht@vinacore.vn", 13_800_000, 11, EmpStatus.Active, 12, 0),
            ("NV0017", "Nguyễn Hoàng Long", "Cố vấn Dịch vụ MiniService", "DV", "0909100017", "long.nh@vinacore.vn", 16_200_000, 14, EmpStatus.Active, 12, 0),
            ("NV0018", "Trần Quốc Việt", "Chuyên viên XNK & Khai báo Hải quan", "XNK", "0909100018", "viet.tq@vinacore.vn", 19_500_000, 20, EmpStatus.Active, 13, 1),
            ("NV0019", "Lý Thị Thanh Trúc", "Chuyên viên Thu mua 1688 & Chứng từ XNK", "XNK", "0909100019", "truc.ltt@vinacore.vn", 17_200_000, 16, EmpStatus.Active, 12, 0),
            ("NV0020", "Phan Văn Tài", "Trưởng ca Kho Trung chuyển Thủ Đức", "XNK", "0909100020", "tai.pv@vinacore.vn", 15_000_000, 13, EmpStatus.Active, 12, 1),
            ("NV0021", "Đinh Thị Minh Nguyệt", "Kế toán Thuế & Hóa đơn Qinvoice", "PL", "0909100021", "nguyet.dtm@vinacore.vn", 18_000_000, 18, EmpStatus.Active, 12, 1),
            ("NV0022", "Nguyễn Thị Bích Ngọc", "Chuyên viên Pháp lý & Hợp đồng MiniSign", "PL", "0909100022", "ngoc.ntb@vinacore.vn", 21_000_000, 21, EmpStatus.Active, 13, 0),
            ("NV0023", "Bùi Xuân Trường", "Kế toán Công nợ COD & VietQR", "PL", "0909100023", "truong.bx@vinacore.vn", 14_200_000, 7, EmpStatus.Active, 12, 0),
            ("NV0024", "Đoàn Ngọc Linh", "Livestream & KOC Manager", "CSKH", "0909100024", "linh.dn@vinacore.vn", 23_000_000, 17, EmpStatus.Active, 13, 0),
            ("NV0025", "Mai Phương Anh", "Trưởng nhóm CSKH & Zalo OA", "CSKH", "0909100025", "anh.mp@vinacore.vn", 17_500_000, 15, EmpStatus.Active, 12, 0),
            ("NV0026", "Tô Minh Khôi", "Chuyên viên CSKH Sau bán hàng", "CSKH", "0909100026", "khoi.tm@vinacore.vn", 12_500_000, 6, EmpStatus.Active, 12, 0),
            ("NV0027", "Châu Bảo Trâm", "Content Creator & TikTok Ads", "CSKH", "0909100027", "tram.cb@vinacore.vn", 14_800_000, 9, EmpStatus.OnLeave, 12, 0),
            ("NV0028", "Lâm Gia Huy", "Kỹ sư Hạ tầng & Tích hợp ERP", "CNTT", "0909100028", "huy.lg@vinacore.vn", 24_500_000, 16, EmpStatus.Active, 13, 0)
        };

        var empMap = new Dictionary<string, Employee>(StringComparer.OrdinalIgnoreCase);
        var dependentsMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        bool addedEmp = false;
        foreach (var ed in empDefs)
        {
            dependentsMap[ed.Code] = ed.Dependents;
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
                    JoinDate = today.AddMonths(-ed.JoinMonthsAgo),
                    AnnualLeaveDays = ed.AnnualLeave,
                    Status = ed.Status
                };
                db.Employees.Add(existing);
                addedEmp = true;
            }
            empMap[ed.Code] = existing;
        }
        if (addedEmp) await db.SaveChangesAsync();

        var leaveDefs = new (string EmpCode, LeaveType Type, int FromOffset, int ToOffset, string Reason, LeaveStatus Status)[]
        {
            ("NV0002", LeaveType.Annual, 3, 4, "Giải quyết việc gia đình", LeaveStatus.Pending),
            ("NV0004", LeaveType.Sick, 1, 2, "Khám sức khỏe định kỳ", LeaveStatus.Pending),
            ("NV0006", LeaveType.Annual, -7, -6, "Nghỉ phép năm", LeaveStatus.Approved),
            ("NV0008", LeaveType.Maternity, -20, 40, "Nghỉ thai sản theo chế độ BHXH", LeaveStatus.Approved),
            ("NV0012", LeaveType.Annual, 5, 6, "Về quê dự đám cưới người thân", LeaveStatus.Pending),
            ("NV0015", LeaveType.Sick, -3, -2, "Sốt siêu vi có giấy xác nhận bệnh viện", LeaveStatus.Approved),
            ("NV0016", LeaveType.Unpaid, 7, 8, "Việc cá nhân đột xuất", LeaveStatus.Rejected),
            ("NV0018", LeaveType.Annual, -14, -12, "Nghỉ phép thăm gia đình tại Lạng Sơn", LeaveStatus.Approved),
            ("NV0021", LeaveType.Annual, 10, 11, "Nghỉ phép cuối năm sau kỳ quyết toán thuế", LeaveStatus.Pending),
            ("NV0023", LeaveType.Sick, -5, -5, "Khám nha khoa định kỳ", LeaveStatus.Approved),
            ("NV0024", LeaveType.Annual, 2, 3, "Nghỉ bù sau đợt Livestream 12.12", LeaveStatus.Approved),
            ("NV0026", LeaveType.Unpaid, 14, 16, "Xin nghỉ không lương đi du lịch nước ngoài", LeaveStatus.Rejected),
            ("NV0027", LeaveType.Sick, -2, 3, "Nghỉ dưỡng bệnh theo chỉ định bác sĩ", LeaveStatus.Approved)
        };

        bool addedLeave = false;
        foreach (var ld in leaveDefs)
        {
            if (!empMap.TryGetValue(ld.EmpCode, out var emp)) continue;
            var exists = await db.Leaves.IgnoreQueryFilters()
                .AnyAsync(l => l.OrgId == orgId && l.EmployeeId == emp.Id && l.Reason == ld.Reason);
            if (exists) continue;
            db.Leaves.Add(new LeaveRequest
            {
                OrgId = orgId,
                EmployeeId = emp.Id,
                Type = ld.Type,
                FromDate = today.AddDays(ld.FromOffset),
                ToDate = today.AddDays(ld.ToOffset),
                Reason = ld.Reason,
                Status = ld.Status
            });
            addedLeave = true;
        }
        if (addedLeave) await db.SaveChangesAsync();

        var attDefs = new (string EmpCode, int InHour, int InMin, int? OutHour, int? OutMin, AttendanceStatus Status, string Note)[]
        {
            ("NV0002", 8, 12, null, null, AttendanceStatus.Present, "Đúng giờ"),
            ("NV0004", 8, 42, null, null, AttendanceStatus.Late, "Kẹt xe"),
            ("NV0006", 8, 5, 17, 30, AttendanceStatus.Present, "Hoàn thành ca"),
            ("NV0009", 7, 55, 18, 15, AttendanceStatus.Present, "Họp giao ban đầu ngày"),
            ("NV0011", 8, 2, 17, 45, AttendanceStatus.Present, "Trực chiến dịch sàn TMĐT"),
            ("NV0014", 7, 50, 17, 30, AttendanceStatus.Present, "Điều phối xưởng sáng"),
            ("NV0015", 8, 0, 17, 35, AttendanceStatus.Present, "Kiểm tra máy chẩn đoán"),
            ("NV0018", 8, 18, 17, 40, AttendanceStatus.Late, "Làm thủ tục thông quan sáng"),
            ("NV0021", 8, 3, 17, 30, AttendanceStatus.Present, "Đối soát hóa đơn Qinvoice"),
            ("NV0024", 9, 10, 18, 30, AttendanceStatus.Present, "Ca livestream chiều - tối"),
            ("NV0025", 8, 4, 17, 32, AttendanceStatus.Present, "Trực tổng đài CSKH"),
            ("NV0008", 0, 0, null, null, AttendanceStatus.Leave, "Đang nghỉ chế độ")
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

        // 5 kỳ bảng lương gần nhất (áp dụng trần BHXH 2024: 20 x 2.340.000 = 46.800.000đ & thuế TNCN lũy tiến 7 bậc)
        for (int m = 5; m >= 1; m--)
        {
            var period = today.AddMonths(-m).ToString("yyyy-MM");
            var existingRun = await db.PayrollRuns.IgnoreQueryFilters()
                .FirstOrDefaultAsync(r => r.OrgId == orgId && r.Period == period);
            if (existingRun != null) continue;

            var run = new PayrollRun
            {
                OrgId = orgId,
                Period = period,
                Closed = m >= 1,
                CreatedAt = today.AddMonths(-m + 1).AddDays(-2)
            };

            foreach (var emp in empMap.Values.OrderBy(e => e.Code))
            {
                if (emp.Status == EmpStatus.Resigned) continue;
                decimal allowance = emp.BaseSalary >= 25_000_000m ? 2_500_000m : (emp.BaseSalary >= 16_000_000m ? 1_500_000m : 1_200_000m);
                int deps = dependentsMap.TryGetValue(emp.Code, out var dp) ? dp : 0;
                decimal deduction = CalculateBhxh2024AndPit(emp.BaseSalary, deps);

                run.Lines.Add(new PayrollLine
                {
                    OrgId = orgId,
                    EmployeeId = emp.Id,
                    EmployeeName = emp.FullName,
                    BaseSalary = emp.BaseSalary,
                    Allowance = allowance,
                    Deduction = deduction
                });
            }

            db.PayrollRuns.Add(run);
            await db.SaveChangesAsync();
        }
    }

    private static decimal CalculateBhxh2024AndPit(decimal baseSalary, int dependents)
    {
        // BHXH (8%) + BHYT (1.5%) + BHTN (1%) = 10.5%; trần đóng BHXH/BHYT từ 07/2024: 20 * 2.340.000 = 46.800.000đ
        decimal insBase = Math.Min(baseSalary, 46_800_000m);
        decimal bhxh = Math.Round(insBase * 0.105m, 0);

        // Giảm trừ gia cảnh: bản thân 11.000.000đ + 4.400.000đ / người phụ thuộc
        decimal taxable = baseSalary - bhxh - 11_000_000m - (dependents * 4_400_000m);
        decimal pit = 0m;
        if (taxable > 0m)
        {
            pit = taxable switch
            {
                <= 5_000_000m => taxable * 0.05m,
                <= 10_000_000m => taxable * 0.10m - 250_000m,
                <= 18_000_000m => taxable * 0.15m - 750_000m,
                <= 32_000_000m => taxable * 0.20m - 1_650_000m,
                <= 52_000_000m => taxable * 0.25m - 3_250_000m,
                <= 80_000_000m => taxable * 0.30m - 5_850_000m,
                _ => taxable * 0.35m - 9_850_000m
            };
        }
        return bhxh + Math.Round(Math.Max(0m, pit), 0);
    }

    private static async Task MigratePostgresAsync(AppDbContext db)
    {
        if (!db.Database.IsNpgsql()) return;
        var def = TenantContext.DefaultOrgId;
        var tables = new[] { "Departments", "Employees", "Leaves", "PayrollRuns", "PayrollLines", "Attendances" };
        var sql = new List<string>
        {
            "CREATE TABLE IF NOT EXISTS minihr.\"Orgs\" (\"Id\" uuid PRIMARY KEY, \"Name\" text NOT NULL DEFAULT '', \"ApiKey\" text NOT NULL DEFAULT '', \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Orgs_ApiKey\" ON minihr.\"Orgs\" (\"ApiKey\")"
        };
        foreach (var t in tables)
            sql.Add($"ALTER TABLE minihr.\"{t}\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'");
        foreach (var s in sql)
        {
            try { await db.Database.ExecuteSqlRawAsync(s); }
            catch (Exception ex) { Console.Error.WriteLine($"[MiniHR MigratePostgres] {ex.Message}"); }
        }
    }
}
