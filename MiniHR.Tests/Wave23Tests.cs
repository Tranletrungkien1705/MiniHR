using System.Text;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniHR.Controllers;
using MiniHR.Data;
using MiniHR.Models;
using MiniHR.Services;
using Xunit;

namespace MiniHR.Tests;

public class Wave23Tests
{
    private static async Task<(AppDbContext db, HrService svc, IHrExportService exportSvc, SqliteConnection conn)> NewSeededAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        await Seeder.SeedAsync(db);
        return (db, new HrService(db, tenant), new HrExportService(db, tenant), conn);
    }

    [Fact]
    public async Task WorkShift_BulkAssign_And_OvertimeCalculator_WorkAccurately()
    {
        var (db, svc, _, conn) = await NewSeededAsync();
        using (conn)
        await using (db)
        {
            var shifts = await svc.WorkShiftsAsync();
            Assert.NotEmpty(shifts);

            var customShift = await svc.SaveWorkShiftAsync(new WorkShift
            {
                Code = "TEST-CA",
                Name = "Ca Kiểm Thử",
                StartTime = "00:01",
                EndTime = "08:01",
                BreakMinutes = 0,
                StandardHours = 8m,
                GraceLateMinutes = 0,
                IsActive = true
            });
            Assert.True(customShift.Id > 0);

            var empId = await svc.CreateEmployeeAsync(new Employee
            {
                Code = "NV-SHIFT-01",
                FullName = "Lê Kiểm Thử Ca",
                BaseSalary = 20_800_000m,
                InsuranceSalary = 20_800_000m
            });
            var today = VnTime.Today;
            var assigned = await svc.BulkAssignShiftAsync(customShift.Id, [empId], today, today);
            Assert.Equal(1, assigned);

            var schedules = await svc.ShiftSchedulesAsync(today.ToString("yyyy-MM"));
            Assert.Contains(schedules, s => s.EmployeeId == empId && s.ShiftId == customShift.Id && s.WorkDate == today);

            var (ok, msg) = await svc.CheckInAsync(empId);
            Assert.True(ok, msg);
            var att = await db.Attendances.FirstAsync(a => a.EmployeeId == empId && a.WorkDate == today);
            Assert.Equal(customShift.Id, att.ShiftId);

            // VN Labor Code OT Calculator: Base = 20,800,000 / (26 * 8) = 100,000 VND/hr
            var calc = svc.CalculateOvertimePay(20_800_000m, 26m, ot150: 4m, ot200: 2m, ot300: 1m, nightHours: 2m);
            Assert.Equal(100_000m, calc.HourlyRate);
            Assert.Equal(600_000m, calc.Ot150Pay);
            Assert.Equal(400_000m, calc.Ot200Pay);
            Assert.Equal(300_000m, calc.Ot300Pay);
            Assert.Equal(60_000m, calc.NightShiftBonus);
            Assert.Equal(1_360_000m, calc.TotalOtPay);
            Assert.Equal(660_000m, calc.ExemptOtAmount);
            Assert.Equal(700_000m, calc.TaxableOtAmount);
            Assert.Equal(7m, calc.TotalHours);
        }
    }

    [Fact]
    public async Task AtsRecruitment_OfferPdf_And_HireAutoCreatesEmployeeAndOnboardingChecklist()
    {
        var (db, svc, exportSvc, conn) = await NewSeededAsync();
        using (conn)
        await using (db)
        {
            var dept = await db.Departments.FirstAsync();
            var req = await svc.SaveRequisitionAsync(new JobRequisition
            {
                Title = "Senior React/.NET Engineer",
                DepartmentId = dept.Id,
                HeadcountTarget = 1,
                SalaryMin = 28_000_000m,
                SalaryMax = 42_000_000m,
                Status = RequisitionStatus.Open
            });

            var cand = await svc.CreateCandidateAsync(new Candidate
            {
                RequisitionId = req.Id,
                FullName = "Phạm Quốc Hưng",
                Email = "hung.pham@example.vn",
                Phone = "0909111222",
                Source = "LinkedIn",
                ExpectedSalary = 35_000_000m
            });

            var sc = await svc.CreateScorecardAsync(new InterviewScorecard
            {
                CandidateId = cand.Id,
                RoundName = "Vòng Chuyên môn",
                InterviewerName = "Tech Lead",
                TechnicalScore = 9.0m,
                CultureScore = 8.5m,
                CommunicationScore = 8.5m,
                Recommendation = InterviewRecommendation.StrongHire,
                Notes = "Kinh nghiệm tốt về React và .NET 9"
            });
            Assert.True(sc.OverallScore >= 8.5m);

            var (okOffer, _, offeredCand, _) = await svc.AdvanceCandidateStageAsync(
                cand.Id, CandidateStage.OfferSent, offeredSalary: 36_000_000m,
                offerValidUntil: VnTime.Today.AddDays(10), note: "Đề nghị chính thức", convertToEmployee: false);
            Assert.True(okOffer);
            Assert.Equal(CandidateStage.OfferSent, offeredCand!.Stage);

            // Verify Offer Letter PDF via PdfSharpCore
            var ctrl = new ExportController(exportSvc);
            var offerPdf = Assert.IsType<FileContentResult>(await ctrl.ExportCandidateOffer(cand.Id));
            Assert.Equal("application/pdf", offerPdf.ContentType);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(offerPdf.FileContents, 0, 5));

            // Convert Hired -> auto-creates Employee & Onboarding Checklist
            var (okHire, _, hiredCand, newEmpId) = await svc.AdvanceCandidateStageAsync(
                cand.Id, CandidateStage.Hired, offeredSalary: 36_000_000m,
                offerValidUntil: null, note: "Nhận việc", convertToEmployee: true);
            Assert.True(okHire);
            Assert.NotNull(newEmpId);
            Assert.Equal(newEmpId, hiredCand!.HiredEmployeeId);

            var createdEmp = await db.Employees.FirstAsync(e => e.Id == newEmpId!.Value);
            Assert.Equal("Phạm Quốc Hưng", createdEmp.FullName);
            Assert.Equal(36_000_000m, createdEmp.BaseSalary);

            var onboarding = await db.EmployeeChecklists.Include(c => c.Items)
                .FirstOrDefaultAsync(c => c.EmployeeId == newEmpId.Value && c.FlowType == ChecklistFlowType.Onboarding);
            Assert.NotNull(onboarding);
            Assert.NotEmpty(onboarding!.Items);

            // Complete all tasks in onboarding checklist
            foreach (var item in onboarding.Items)
            {
                var (tok, _, _) = await svc.ToggleChecklistItemAsync(item.Id, "HR Admin");
                Assert.True(tok);
            }
            var completed = await db.EmployeeChecklists.Include(c => c.Items).FirstAsync(c => c.Id == onboarding.Id);
            Assert.Equal(ChecklistStatus.Completed, completed.Status);
            Assert.Equal(completed.Items.Count, completed.Items.Count(i => i.IsCompleted));
        }
    }

    [Fact]
    public async Task OkrPerformanceReview_And_BhxhPitExports_ProduceValidDataAndBinaries()
    {
        var (db, svc, exportSvc, conn) = await NewSeededAsync();
        using (conn)
        await using (db)
        {
            var cycle = await svc.SavePerformanceCycleAsync(new PerformanceCycle
            {
                Name = "Đánh giá OKR Q4 Test",
                PeriodType = "Quarterly",
                StartDate = VnTime.Today,
                EndDate = VnTime.Today.AddMonths(3),
                Status = PerformanceCycleStatus.Active
            });
            var emp = await db.Employees.FirstAsync(e => !e.IsDeleted);
            var rev = await svc.SavePerformanceReviewAsync(new PerformanceReview
            {
                CycleId = cycle.Id,
                EmployeeId = emp.Id,
                ObjectiveTitle = "Tối ưu hóa hiệu năng API & UI",
                KeyResultsText = "P95 < 150ms; Mobile Lighthouse > 90",
                WeightPct = 100m
            });

            var (ok1, _, r1) = await svc.AdvancePerformanceReviewAsync(rev.Id, selfScore: 86m, managerScore: null, feedback: "Hoàn thành đúng tiến độ");
            Assert.True(ok1);
            Assert.Equal(PerformanceReviewStatus.SelfSubmitted, r1!.Status);

            var (ok2, _, r2) = await svc.AdvancePerformanceReviewAsync(rev.Id, selfScore: 86m, managerScore: 92m, feedback: "Vượt kỳ vọng");
            Assert.True(ok2);
            Assert.Equal(PerformanceReviewStatus.ManagerReviewed, r2!.Status);
            Assert.Equal("S", r2.RatingGrade);

            // Statutory Policy & BHXH D02-LT + PIT TNCN BI Summary + Exports
            var policies = await svc.StatutoryPoliciesAsync();
            Assert.NotEmpty(policies);

            var summary = await svc.GetBhxhPitSummaryAsync();
            Assert.True(summary.EligibleCount > 0);
            Assert.True(summary.TotalErIns + summary.TotalEmpIns > 0m);
            Assert.Equal(8, summary.BracketDistribution.Count);

            var ctrl = new ExportController(exportSvc);
            var complianceXlsx = Assert.IsType<FileContentResult>(await ctrl.ExportComplianceExcel(summary.Period));
            Assert.Equal(new byte[] { 0x50, 0x4B, 0x03, 0x04 }, complianceXlsx.FileContents[..4]);
            using (var wb = new XLWorkbook(new MemoryStream(complianceXlsx.FileContents)))
            {
                Assert.True(wb.Worksheets.Contains("D02-LT BHXH"));
                Assert.True(wb.Worksheets.Contains("05KK-TNCN Thuế TNCN"));
            }

            var compliancePdf = Assert.IsType<FileContentResult>(await ctrl.ExportCompliancePdf(summary.Period));
            Assert.Equal("application/pdf", compliancePdf.ContentType);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(compliancePdf.FileContents, 0, 5));

            var payslipPdf = Assert.IsType<FileContentResult>(await ctrl.ExportEmployeePayslip(emp.Id, summary.Period));
            Assert.Equal("application/pdf", payslipPdf.ContentType);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(payslipPdf.FileContents, 0, 5));

            var profilePdf = Assert.IsType<FileContentResult>(await ctrl.ExportEmployeeProfile(emp.Id));
            Assert.Equal("application/pdf", profilePdf.ContentType);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(profilePdf.FileContents, 0, 5));
        }
    }

    [Fact]
    public async Task PayrollRecalculate_UpdatesOpenRun_BlocksClosedRun_AndLogsAudit()
    {
        var (db, svc, _, conn) = await NewSeededAsync();
        using (conn)
        await using (db)
        {
            var (okRun, _, runId) = await svc.RunPayrollAsync("2027-03");
            Assert.True(okRun);
            Assert.True(runId > 0);

            var (okRecalc, msgRecalc, _) = await svc.RecalculatePayrollAsync(runId);
            Assert.True(okRecalc, msgRecalc);

            await svc.ClosePayrollAsync(runId);
            var closedRes = await svc.RecalculatePayrollAsync(runId);
            Assert.False(closedRes.ok);

            var audits = await svc.AuditLogsAsync(50);
            Assert.Contains(audits, a => a.Action == "RecalculatePayroll" && a.EntityId == runId.ToString());
            Assert.Contains(audits, a => a.Action == "ClosePayroll" && a.EntityId == runId.ToString());
        }
    }
}
