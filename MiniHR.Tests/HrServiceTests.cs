using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniHR.Data;
using MiniHR.Models;
using MiniHR.Services;
using Xunit;

namespace MiniHR.Tests;

/// <summary>Test nhân sự: duyệt nghỉ phép, chạy bảng lương (Net=CB+PC−KT), quân số theo phòng, số ngày nghỉ.</summary>
public class HrServiceTests
{
    private static (AppDbContext db, IHrService svc, SqliteConnection conn) NewSvc()
    {
        var conn = new SqliteConnection("DataSource=:memory:"); conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        db.Database.EnsureCreated();
        return (db, new HrService(db), conn);
    }

    private static async Task<int> NewEmp(IHrService svc, decimal salary = 15_000_000, int? deptId = null)
        => await svc.CreateEmployeeAsync(new Employee { FullName = "NV A", Code = "E1", BaseSalary = salary, DepartmentId = deptId });

    [Fact]
    public async Task ApproveLeave_SetsApproved()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var eid = await NewEmp(svc);
            var lid = await svc.FileLeaveAsync(new LeaveRequest { EmployeeId = eid, Type = LeaveType.Annual, FromDate = DateTime.Today, ToDate = DateTime.Today.AddDays(2) });
            var (ok, _) = await svc.ApproveLeaveAsync(lid, true);
            Assert.True(ok);
            var l = (await svc.LeavesAsync(LeaveStatus.Approved)).First();
            Assert.Equal(3, l.Days);   // 3 ngày (from..to inclusive)
        }
    }

    [Fact]
    public async Task RejectLeave_SetsRejected()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var eid = await NewEmp(svc);
            var lid = await svc.FileLeaveAsync(new LeaveRequest { EmployeeId = eid, Type = LeaveType.Sick, FromDate = DateTime.Today, ToDate = DateTime.Today });
            await svc.ApproveLeaveAsync(lid, false);
            Assert.Empty(await svc.LeavesAsync(LeaveStatus.Approved));
            Assert.Single(await svc.LeavesAsync(LeaveStatus.Rejected));
        }
    }

    [Fact]
    public async Task RunPayroll_CreatesLinesWithNet()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            await NewEmp(svc, 15_000_000);
            var (ok, _, id) = await svc.RunPayrollAsync("2026-08");
            Assert.True(ok);
            var p = await svc.GetPayrollAsync(id);
            Assert.Single(p!.Lines);
            Assert.Equal(p.Lines[0].BaseSalary + p.Lines[0].Allowance - p.Lines[0].Deduction, p.Lines[0].Net);
            Assert.True(p.Total > 0);
        }
    }

    [Fact]
    public async Task RunPayroll_SamePeriodTwice_Blocked()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            await NewEmp(svc);
            await svc.RunPayrollAsync("2026-08");
            var (ok, _, _) = await svc.RunPayrollAsync("2026-08");
            Assert.False(ok);   // đã có kỳ này
        }
    }

    [Fact]
    public async Task Headcount_ByDepartment()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var dept = await svc.CreateDepartmentAsync(new Department { Code = "IT", Name = "CNTT" });
            await NewEmp(svc, deptId: dept);
            await svc.CreateEmployeeAsync(new Employee { FullName = "NV B", Code = "E2", DepartmentId = dept });
            var hc = await svc.HeadcountByDeptAsync();
            Assert.Equal(2, hc[dept]);
        }
    }

    [Fact]
    public async Task Dashboard_HeadcountAndPayroll()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            await NewEmp(svc, 10_000_000);
            var d = await svc.DashboardAsync();
            Assert.Equal(1, d.Headcount);
        }
    }

    [Fact]
    public async Task UpdateEmployee_ChangesProfileAndStatus()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var id = await NewEmp(svc, 12_000_000);
            var updated = await svc.UpdateEmployeeAsync(id, "NV A Updated", "Trưởng nhóm", null, "0909999999", "a@vinacore.vn", 18_000_000, 15, EmpStatus.OnLeave);
            Assert.NotNull(updated);
            Assert.Equal("NV A Updated", updated!.FullName);
            Assert.Equal(18_000_000m, updated.BaseSalary);
            Assert.Equal(EmpStatus.OnLeave, updated.Status);
        }
    }

    [Fact]
    public async Task ClosePayroll_And_CheckInOut_Work()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var eid = await NewEmp(svc, 15_000_000);
            var (ciOk, _) = await svc.CheckInAsync(eid);
            Assert.True(ciOk);
            var (coOk, _) = await svc.CheckOutAsync(eid);
            Assert.True(coOk);

            var (ok, _, pid) = await svc.RunPayrollAsync("2026-09");
            Assert.True(ok);
            await svc.ClosePayrollAsync(pid);
            var run = await svc.GetPayrollAsync(pid);
            Assert.True(run!.Closed);
        }
    }

    [Fact]
    public async Task Seeder_Backfill_IsIdempotent_And_PopulatesRichData()
    {
        var (db, _, conn) = NewSvc(); using (conn)
        {
            await Seeder.SeedAsync(db);
            var d1 = await db.Departments.CountAsync();
            var e1 = await db.Employees.CountAsync();
            var l1 = await db.Leaves.CountAsync();
            var p1 = await db.PayrollRuns.CountAsync();

            Assert.True(d1 >= 11);
            Assert.True(e1 >= 28);
            Assert.True(l1 >= 13);
            Assert.True(p1 >= 5);

            await Seeder.SeedAsync(db);
            Assert.Equal(d1, await db.Departments.CountAsync());
            Assert.Equal(e1, await db.Employees.CountAsync());
            Assert.Equal(l1, await db.Leaves.CountAsync());
            Assert.Equal(p1, await db.PayrollRuns.CountAsync());
        }
    }

    [Fact]
    public async Task Policy_StaysInSessionOrg_AndSecondCloseKeepsClosingTime()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var policy = new StatutoryPolicyConfig { OrgId = Guid.NewGuid(), PolicyName = "Thử", EffectiveFrom = new DateTime(2030, 1, 1) };
            db.StatutoryPolicyConfigs.Add(policy); await db.SaveChangesAsync();
            Assert.Equal(TenantContext.DefaultOrgId, policy.OrgId);
            policy.OrgId = Guid.NewGuid(); policy.PolicyName = "Sửa"; await db.SaveChangesAsync();
            Assert.Equal(TenantContext.DefaultOrgId, (await db.StatutoryPolicyConfigs.AsNoTracking().SingleAsync(x => x.PolicyName == "Sửa")).OrgId);

            await NewEmp(svc); var (_, _, id) = await svc.RunPayrollAsync("2026-06");
            await svc.ClosePayrollAsync(id); var first = (await db.PayrollRuns.AsNoTracking().SingleAsync(x => x.Id == id)).ClosedAt;
            await Task.Delay(20); await svc.ClosePayrollAsync(id);
            Assert.Equal(first, (await db.PayrollRuns.AsNoTracking().SingleAsync(x => x.Id == id)).ClosedAt);
        }
    }

    [Fact]
    public async Task Ess_SameDisplayName_DoesNotOpenAnotherPersonsPayslip()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            await NewEmp(svc);
            var user = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim("name", "NV A"), new System.Security.Claims.Claim("email", "ai-do@example.test")], "Test"));
            Assert.Null(await new EmployeeSelfService(db, new ProductionEnv()).ResolveSelfEmployeeAsync(user, null));
        }
    }

    private sealed class ProductionEnv : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production"; public string ApplicationName { get; set; } = "MiniHR"; public string WebRootPath { get; set; } = "";
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = null!; public string ContentRootPath { get; set; } = ""; public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}

