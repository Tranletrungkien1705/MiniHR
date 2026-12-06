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

        if (!await db.Departments.AnyAsync())
        {
            db.Departments.AddRange(
                new Department { Code = "KD", Name = "Kinh doanh" },
                new Department { Code = "KT", Name = "Kế toán Tài chính" },
                new Department { Code = "KHO", Name = "Kho vận & Giao nhận" },
                new Department { Code = "NS", Name = "Nhân sự & Hành chính" },
                new Department { Code = "CNTT", Name = "Công nghệ Thông tin" }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.Employees.AnyAsync())
        {
            var depts = await db.Departments.ToListAsync();
            int D(string c) => depts.First(x => x.Code == c).Id;
            db.Employees.AddRange(
                new Employee { Code = "NV0001", FullName = "Nguyễn Văn An", Position = "Trưởng phòng KD", DepartmentId = D("KD"), Phone = "0901111111", Email = "an.nv@vinacore.vn", BaseSalary = 26_000_000, JoinDate = DateTime.Today.AddYears(-3) },
                new Employee { Code = "NV0002", FullName = "Trần Thị Bình", Position = "Chuyên viên Kinh doanh", DepartmentId = D("KD"), Phone = "0902222222", Email = "binh.tt@vinacore.vn", BaseSalary = 14_500_000, JoinDate = DateTime.Today.AddYears(-1) },
                new Employee { Code = "NV0003", FullName = "Lê Hoàng Cường", Position = "Kế toán tổng hợp", DepartmentId = D("KT"), Phone = "0903333333", Email = "cuong.lh@vinacore.vn", BaseSalary = 16_000_000, JoinDate = DateTime.Today.AddMonths(-14) },
                new Employee { Code = "NV0004", FullName = "Phạm Thu Dung", Position = "Thủ kho chính", DepartmentId = D("KHO"), Phone = "0904444444", Email = "dung.pt@vinacore.vn", BaseSalary = 11_500_000, JoinDate = DateTime.Today.AddMonths(-8) },
                new Employee { Code = "NV0005", FullName = "Vũ Minh Đức", Position = "Kỹ sư Phần mềm", DepartmentId = D("CNTT"), Phone = "0905555555", Email = "duc.vm@vinacore.vn", BaseSalary = 28_000_000, JoinDate = DateTime.Today.AddYears(-2) },
                new Employee { Code = "NV0006", FullName = "Hoàng Lan Hương", Position = "Chuyên viên C&B", DepartmentId = D("NS"), Phone = "0906666666", Email = "huong.hl@vinacore.vn", BaseSalary = 15_500_000, JoinDate = DateTime.Today.AddMonths(-10) },
                new Employee { Code = "NV0007", FullName = "Đặng Quốc Khánh", Position = "Điều phối Giao nhận", DepartmentId = D("KHO"), Phone = "0907777777", Email = "khanh.dq@vinacore.vn", BaseSalary = 13_000_000, JoinDate = DateTime.Today.AddMonths(-5) },
                new Employee { Code = "NV0008", FullName = "Bùi Ngọc Mai", Position = "Trưởng nhóm Digital", DepartmentId = D("KD"), Phone = "0908888888", Email = "mai.bn@vinacore.vn", BaseSalary = 19_000_000, Status = EmpStatus.OnLeave, JoinDate = DateTime.Today.AddYears(-2) }
            );
            await db.SaveChangesAsync();

            var nv2 = await db.Employees.FirstAsync(x => x.Code == "NV0002");
            var nv4 = await db.Employees.FirstAsync(x => x.Code == "NV0004");
            var nv6 = await db.Employees.FirstAsync(x => x.Code == "NV0006");
            db.Leaves.AddRange(
                new LeaveRequest { EmployeeId = nv2.Id, Type = LeaveType.Annual, FromDate = DateTime.Today.AddDays(3), ToDate = DateTime.Today.AddDays(4), Reason = "Giải quyết việc gia đình", Status = LeaveStatus.Pending },
                new LeaveRequest { EmployeeId = nv4.Id, Type = LeaveType.Sick, FromDate = DateTime.Today.AddDays(1), ToDate = DateTime.Today.AddDays(2), Reason = "Khám sức khỏe định kỳ", Status = LeaveStatus.Pending },
                new LeaveRequest { EmployeeId = nv6.Id, Type = LeaveType.Annual, FromDate = DateTime.Today.AddDays(-7), ToDate = DateTime.Today.AddDays(-6), Reason = "Nghỉ phép năm", Status = LeaveStatus.Approved }
            );

            var today = DateTime.Today;
            db.Attendances.AddRange(
                new Attendance { EmployeeId = nv2.Id, EmployeeName = nv2.FullName, WorkDate = today, CheckIn = today.AddHours(8).AddMinutes(12), Status = AttendanceStatus.Present, Note = "Đúng giờ" },
                new Attendance { EmployeeId = nv4.Id, EmployeeName = nv4.FullName, WorkDate = today, CheckIn = today.AddHours(8).AddMinutes(42), Status = AttendanceStatus.Late, Note = "Kẹt xe" },
                new Attendance { EmployeeId = nv6.Id, EmployeeName = nv6.FullName, WorkDate = today, CheckIn = today.AddHours(8).AddMinutes(5), CheckOut = today.AddHours(17).AddMinutes(30), Status = AttendanceStatus.Present, Note = "Hoàn thành ca" }
            );

            var prevPeriod = DateTime.Today.AddMonths(-1).ToString("yyyy-MM");
            var allEmps = await db.Employees.Where(e => e.Status == EmpStatus.Active).ToListAsync();
            var run = new PayrollRun { Period = prevPeriod, Closed = true };
            foreach (var emp in allEmps)
            {
                run.Lines.Add(new PayrollLine
                {
                    EmployeeId = emp.Id,
                    EmployeeName = emp.FullName,
                    BaseSalary = emp.BaseSalary,
                    Allowance = 1_200_000,
                    Deduction = Math.Round(emp.BaseSalary * 0.105m, 0)
                });
            }
            db.PayrollRuns.Add(run);
            await db.SaveChangesAsync();
        }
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
