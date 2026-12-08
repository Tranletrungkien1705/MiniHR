using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniHR.Controllers;
using MiniHR.Data;
using MiniHR.Models;
using MiniHR.Services;
using Xunit;

namespace MiniHR.Tests;

public class ProTierTests
{
    private sealed class NoopCache : ICache
    {
        public bool Enabled => false;
        public Task<T?> GetAsync<T>(string key) => Task.FromResult<T?>(default);
        public Task SetAsync<T>(string key, T value, TimeSpan ttl) => Task.CompletedTask;
        public Task RemoveByPrefixAsync(string prefix) => Task.CompletedTask;
    }

    private static (AppDbContext db, HrService svc, TenantContext tenant, SqliteConnection conn) NewContext(bool seed = false)
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        if (seed) Seeder.SeedAsync(db).GetAwaiter().GetResult();
        else db.Database.EnsureCreated();
        return (db, new HrService(db, tenant), tenant, conn);
    }

    [Fact]
    public void PayrollCalculator_EnforcesBhxhCap_RegionalBhtnCap_Dependents_Pit7Bracket_AndEmployer235()
    {
        // Region 1: BHTN cap = 20 * 4,960,000 = 99,200,000; BHXH/BHYT cap = 46,800,000
        var r1 = PayrollCalculator.Calculate(new PayrollCalcInput(
            BaseSalary: 60_000_000m,
            InsuranceSalary: 60_000_000m,
            WageRegion: 1,
            DependentsCount: 2,
            StandardDays: 26m,
            MealAllowance: 730_000m,
            TaxableAllowances: 2_000_000m
        ));

        Assert.True(r1.InsEligible);
        Assert.Equal(46_800_000m, r1.BhxhBhytBase);
        Assert.Equal(60_000_000m, r1.BhtnBase);
        Assert.Equal(3_744_000m, r1.BhxhEmp); // 8% of 46.8M
        Assert.Equal(702_000m, r1.BhytEmp);   // 1.5% of 46.8M
        Assert.Equal(600_000m, r1.BhtnEmp);   // 1% of 60M
        Assert.Equal(5_046_000m, r1.TotalEmpIns);

        // Exempt meal = 730,000 -> TaxableIncome = 62,000,000
        // Family deductions = 11,000,000 + 2 * 4,400,000 = 19,800,000
        // Assessable = 62,000,000 - 5,046,000 - 19,800,000 = 37,154,000 (Bracket 5: 25%)
        Assert.Equal(62_000_000m, r1.TaxableIncome);
        Assert.Equal(37_154_000m, r1.AssessableIncome);
        decimal expectedPit = Math.Round(37_154_000m * 0.25m - 3_250_000m, 0);
        Assert.Equal(expectedPit, r1.PitTax);

        // Employer 23.5%: 17.5% BHXH + 3% BHYT + 2% KPCĐ on 46.8M + 1% BHTN on 60M
        Assert.Equal(8_190_000m, r1.BhxhEr);
        Assert.Equal(1_404_000m, r1.BhytEr);
        Assert.Equal(600_000m, r1.BhtnEr);
        Assert.Equal(936_000m, r1.TradeUnionEr);
        Assert.Equal(11_130_000m, r1.TotalEmployerIns);
        Assert.Equal(r1.GrossPay + r1.TotalEmployerIns, r1.TotalEmployerCost);

        // Region 4 high salary: BHTN cap = 20 * 3,450,000 = 69,000,000
        var r4 = PayrollCalculator.Calculate(new PayrollCalcInput(BaseSalary: 90_000_000m, WageRegion: 4));
        Assert.Equal(46_800_000m, r4.BhxhBhytBase);
        Assert.Equal(69_000_000m, r4.BhtnBase);
        Assert.Equal(690_000m, r4.BhtnEmp);
    }

    [Fact]
    public void PayrollCalculator_ExemptsInsuranceWhenUnpaid14Plus_AndNeverNegativeNet()
    {
        var exempt = PayrollCalculator.Calculate(new PayrollCalcInput(
            BaseSalary: 26_000_000m,
            StandardDays: 26m,
            UnpaidDays: 14m
        ));
        Assert.False(exempt.InsEligible);
        Assert.Equal(12_000_000m, exempt.BaseSalaryProRata);
        Assert.Equal(0m, exempt.TotalEmpIns);
        Assert.Equal(0m, exempt.TotalEmployerIns);
        Assert.True(exempt.Net >= 0m);

        var hugeDed = PayrollCalculator.Calculate(new PayrollCalcInput(
            BaseSalary: 10_000_000m,
            StandardDays: 26m,
            UnpaidDays: 25m,
            OtherDeduction: 5_000_000m
        ));
        Assert.Equal(0m, hugeDed.Net);
    }

    [Fact]
    public async Task LeaveWorkflow_HalfDay_WeekendExclusion_OverlapGuard_L1L2_AndRevokeRestoreBalance()
    {
        var (db, svc, _, conn) = NewContext();
        using (conn) await using (db)
        {
            var eid = await svc.CreateEmployeeAsync(new Employee { Code = "LV01", FullName = "Lê Phép", BaseSalary = 15_000_000m, AnnualLeaveDays = 12, LeaveBalanceDays = 12m });

            // Mon 2026-08-10 to Sun 2026-08-16 => 5 working days (excludes Sat/Sun)
            var lid1 = await svc.FileLeaveAsync(new LeaveRequest
            {
                EmployeeId = eid,
                Type = LeaveType.Annual,
                FromDate = new DateTime(2026, 8, 10),
                ToDate = new DateTime(2026, 8, 16),
                Session = LeaveSession.FullDay,
                Reason = "Nghỉ tuần"
            });

            // Overlap guard must reject overlapping dates
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.FileLeaveAsync(new LeaveRequest
            {
                EmployeeId = eid,
                Type = LeaveType.Annual,
                FromDate = new DateTime(2026, 8, 12),
                ToDate = new DateTime(2026, 8, 13)
            }));

            // L1 approve (>3 days -> moves to PendingL2, balance untouched yet)
            var (ok1, _) = await svc.ApproveLeaveAsync(lid1, true, level: 1, approverName: "Trưởng BP");
            Assert.True(ok1);
            var afterL1 = await db.Leaves.FirstAsync(x => x.Id == lid1);
            Assert.Equal(LeaveStatus.PendingL2, afterL1.Status);
            Assert.Equal(5m, afterL1.EffectiveDays);

            // L2 approve -> Approved, balance = 12 - 5 = 7
            var (ok2, _) = await svc.ApproveLeaveAsync(lid1, true, level: 2, approverName: "HR Director");
            Assert.True(ok2);
            var emp = await db.Employees.FirstAsync(x => x.Id == eid);
            Assert.Equal(7m, emp.LeaveBalanceDays);

            // Half-day Morning + Afternoon on same day allowed and deducts 0.5 each
            var lidHalf1 = await svc.FileLeaveAsync(new LeaveRequest { EmployeeId = eid, Type = LeaveType.Annual, FromDate = new DateTime(2026, 8, 17), ToDate = new DateTime(2026, 8, 17), Session = LeaveSession.Morning });
            var lidHalf2 = await svc.FileLeaveAsync(new LeaveRequest { EmployeeId = eid, Type = LeaveType.Annual, FromDate = new DateTime(2026, 8, 17), ToDate = new DateTime(2026, 8, 17), Session = LeaveSession.Afternoon });
            await svc.ApproveLeaveAsync(lidHalf1, true);
            await svc.ApproveLeaveAsync(lidHalf2, true);
            emp = await db.Employees.FirstAsync(x => x.Id == eid);
            Assert.Equal(6m, emp.LeaveBalanceDays);

            // Cancel/Revoke lid1 restores +5 days => 11
            var (canOk, _) = await svc.CancelLeaveAsync(lid1, "Thay đổi kế hoạch");
            Assert.True(canOk);
            emp = await db.Employees.FirstAsync(x => x.Id == eid);
            Assert.Equal(11m, emp.LeaveBalanceDays);
        }
    }

    [Fact]
    public async Task Overtime_Commission_And_PayrollIntegration_WorkEndToEnd()
    {
        var (db, svc, _, conn) = NewContext();
        using (conn) await using (db)
        {
            var deptId = await svc.CreateDepartmentAsync(new Department { Code = "DVX", Name = "Xưởng DV", BudgetHeadcount = 5 });
            var salesEmp = await svc.CreateEmployeeAsync(new Employee
            {
                Code = "S001", FullName = "Sales Pro", DepartmentId = deptId,
                BaseSalary = 20_800_000m, InsuranceSalary = 20_800_000m, WageRegion = 1, DependentsCount = 0, MealAllowance = 730_000m
            });
            var ktvEmp = await svc.CreateEmployeeAsync(new Employee
            {
                Code = "K001", FullName = "KTV Pro", DepartmentId = deptId,
                BaseSalary = 15_600_000m, InsuranceSalary = 15_600_000m, WageRegion = 1, DependentsCount = 1, MealAllowance = 730_000m
            });

            // Overtime L1 -> L2 -> Approved (42h triggers 40h monthly cap warning)
            var (otOk, _, otId, caps) = await svc.CreateOvertimeAsync(new OvertimeRequest
            {
                EmployeeId = salesEmp, WorkDate = new DateTime(2026, 9, 10), Hours = 10m, OtType = OtType.Weekend200, Reason = "Mega Sale"
            }, submitImmediately: true);
            Assert.True(otOk);
            Assert.False(caps!.ExceedsMonthlyCap);
            Assert.True((await svc.ApproveOvertimeAsync(otId, true, level: 1)).ok);
            Assert.Equal(OvertimeStatus.PendingL2, (await db.OvertimeRequests.FirstAsync(x => x.Id == otId)).Status);
            Assert.True((await svc.ApproveOvertimeAsync(otId, true, level: 2)).ok);
            Assert.Equal(OvertimeStatus.Approved, (await db.OvertimeRequests.FirstAsync(x => x.Id == otId)).Status);

            // Additional OT days pushing over 40h monthly cap (10 + 16 + 16 = 42h)
            var (ot2Ok, _, _, _) = await svc.CreateOvertimeAsync(new OvertimeRequest
            {
                EmployeeId = salesEmp, WorkDate = new DateTime(2026, 9, 12), Hours = 16m, OtType = OtType.Weekday150, Reason = "Chiến dịch đợt 1"
            });
            Assert.True(ot2Ok);
            var (ot3Ok, _, _, caps2) = await svc.CreateOvertimeAsync(new OvertimeRequest
            {
                EmployeeId = salesEmp, WorkDate = new DateTime(2026, 9, 13), Hours = 16m, OtType = OtType.Weekday150, Reason = "Chiến dịch đợt 2"
            });
            Assert.True(ot3Ok);
            Assert.True(caps2!.ExceedsMonthlyCap);

            // Sales Commission: Gross 400M, Returns 40M -> Net 360M on Target 300M (120%) -> tiered slabs
            var (c1Ok, _, c1Id, c1Rec) = await svc.CreateCommissionAsync(salesEmp, "2026-09", CommissionMode.Sales, null,
                400_000_000m, 40_000_000m, 300_000_000m, 0, 0m, "Doanh số Q3");
            Assert.True(c1Ok);
            Assert.Equal(360_000_000m, c1Rec!.NetRevenue);
            Assert.True(c1Rec.FinalAmount > 0m);
            await svc.ApproveCommissionAsync(c1Id, true);

            // Technician Commission: 160h * 120k * 1.10 - 1*150k = 21,120,000 - 150,000 = 20,970,000
            var (c2Ok, _, c2Id, c2Rec) = await svc.CreateCommissionAsync(ktvEmp, "2026-09", CommissionMode.Technician, null,
                160m, 120_000m, 1.10m, 1, 0m, "Billable KTV");
            Assert.True(c2Ok);
            Assert.Equal(20_970_000m, c2Rec!.FinalAmount);
            await svc.ApproveCommissionAsync(c2Id, true);

            // Run Payroll for 2026-09: approved OT (10h*200% = 2M for 20.8M salary -> 100k/h * 10 * 2 = 2M) + approved Commissions flow in!
            var (runOk, _, runId) = await svc.RunPayrollAsync("2026-09");
            Assert.True(runOk);
            var run = await svc.GetPayrollAsync(runId);
            var salesLine = run!.Lines.First(l => l.EmployeeId == salesEmp);
            var ktvLine = run.Lines.First(l => l.EmployeeId == ktvEmp);

            Assert.Equal(2_000_000m, salesLine.OvertimePay);
            Assert.Equal(1_000_000m, salesLine.ExemptOtAmount);
            Assert.Equal(c1Rec.FinalAmount, salesLine.CommissionAmount);
            Assert.Equal(20_970_000m, ktvLine.CommissionAmount);
            Assert.True(run.TotalEmployerCost > run.TotalGross);

            // BI Report check
            var rep = await svc.GetPayrollCostReportAsync("2026-09");
            Assert.Equal(run.TotalGross + rep.TotalEmployerIns, rep.TotalCtc);
            Assert.Equal(2, rep.EmployeeCount);
            Assert.True(rep.CommissionLeaderboard.Count >= 2);
        }
    }

    [Fact]
    public async Task DeptTree_CrudGuards_EmployeeArchive_OrgSwitch_AndPagination_Work()
    {
        var (db, svc, tenant, conn) = NewContext(seed: true);
        using (conn) await using (db)
        {
            // Hierarchy tree seeded properly
            var tree = await svc.DepartmentTreeAsync();
            Assert.NotEmpty(tree);
            Assert.Contains(tree, n => n.Code == "BGD" && n.Children.Count > 0);

            // Deleting department with employees is blocked
            var kd = await db.Departments.FirstAsync(d => d.Code == "KD");
            var (delFail, _) = await svc.DeleteDepartmentAsync(kd.Id);
            Assert.False(delFail);

            // Empty department can be updated and deleted
            var emptyId = await svc.CreateDepartmentAsync(new Department { Code = "TMP", Name = "Tạm thời", BudgetHeadcount = 2 });
            var (upOk, _, upDept) = await svc.UpdateDepartmentAsync(emptyId, "TMP2", "Tạm thời mới", kd.Id, null, "CC-TMP2", 3);
            Assert.True(upOk);
            Assert.Equal("TMP2", upDept!.Code);
            var (delOk, _) = await svc.DeleteDepartmentAsync(emptyId);
            Assert.True(delOk);

            // Soft archive when employee has history vs physical delete when clean
            var freshId = await svc.CreateEmployeeAsync(new Employee { Code = "FR01", FullName = "Fresh Emp", BaseSalary = 10_000_000m });
            var (_, archFresh, _) = await svc.DeleteOrArchiveEmployeeAsync(freshId);
            Assert.False(archFresh);
            Assert.Null(await db.Employees.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == freshId));

            var seededEmp = await db.Employees.FirstAsync(e => e.Code == "NV0002");
            var (_, archSeeded, _) = await svc.DeleteOrArchiveEmployeeAsync(seededEmp.Id);
            Assert.True(archSeeded);
            Assert.True((await db.Employees.IgnoreQueryFilters().FirstAsync(x => x.Id == seededEmp.Id)).IsDeleted);

            // Controller pagination (15/25/50) & Org switch
            var ctrl = new ApiV1Controller(svc, new NoopCache(), tenant, db)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
            var empPage1 = Assert.IsType<OkObjectResult>(await ctrl.Employees(null, null, null, page: 1, pageSize: 15));
            var json = JsonSerializer.Serialize(empPage1.Value);
            using var doc = JsonDocument.Parse(json);
            Assert.Equal(15, doc.RootElement.GetProperty("items").GetArrayLength());
            Assert.Equal(2, doc.RootElement.GetProperty("totalPages").GetInt32());

            var createOrgRes = Assert.IsType<OkObjectResult>(await ctrl.CreateOrg(new OrgReq { Name = "Công ty Con", SwitchTo = true }));
            var orgJson = JsonSerializer.Serialize(createOrgRes.Value);
            using var orgDoc = JsonDocument.Parse(orgJson);
            var newOrgId = orgDoc.RootElement.GetProperty("Id").GetGuid();
            var swRes = Assert.IsType<OkObjectResult>(await ctrl.SwitchOrg(new OrgSwitchReq { OrgId = newOrgId }));
            Assert.NotNull(swRes.Value);
        }
    }
}
