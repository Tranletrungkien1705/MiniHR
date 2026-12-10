using MiniHR.Services;

namespace MiniHR.Models;

public class Org
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public DateTime CreatedAt { get; set; } = VnTime.Now;
    // Legal-entity profile
    public string? TaxCode { get; set; }              // Mã số thuế (MST)
    public string? BusinessRegNo { get; set; }        // Mã ĐKKD
    public string? Address { get; set; }
    public string? LegalRepresentative { get; set; }  // Người đại diện pháp luật
    public string? EntityType { get; set; }           // company | branch | representative_office | subsidiary
    public string? LogoUrl { get; set; }
    public Guid? ParentOrgId { get; set; }            // Quan hệ pháp nhân cha-con / chi nhánh
}
public interface IOrgOwned { Guid OrgId { get; set; } }

public enum EmpStatus { Active = 0, OnLeave = 1, Resigned = 2 }
public enum LeaveType { Annual = 0, Sick = 1, Unpaid = 2, Maternity = 3 }
public enum LeaveStatus { Pending = 0, Approved = 1, Rejected = 2, PendingL2 = 3, Cancelled = 4 }
public enum LeaveSession { FullDay = 0, Morning = 1, Afternoon = 2 }
public enum AttendanceStatus { Present = 0, Late = 1, Absent = 2, Leave = 3 }
public enum OtType { Weekday150 = 0, Weekend200 = 1, Holiday300 = 2 }
public enum OvertimeStatus { Draft = 0, PendingL1 = 1, PendingL2 = 2, Approved = 3, Rejected = 4, Cancelled = 5 }
public enum CommissionMode { Sales = 0, Technician = 1 }
public enum CommissionStatus { Draft = 0, Pending = 1, Approved = 2, Rejected = 3, Paid = 4 }

public enum RequisitionStatus { Draft = 0, Open = 1, Interviewing = 2, Closed = 3, Cancelled = 4 }
public enum CandidateStage { Applied = 0, Screening = 1, Interview1 = 2, TechnicalTest = 3, FinalInterview = 4, OfferSent = 5, Hired = 6, Rejected = 7 }
public enum InterviewRecommendation { StrongHire = 0, Hire = 1, Hold = 2, NoHire = 3 }
public enum ChecklistFlowType { Onboarding = 0, Offboarding = 1 }
public enum ChecklistStatus { NotStarted = 0, InProgress = 1, Completed = 2 }
public enum PerformanceCycleStatus { Draft = 0, Active = 1, Calibration = 2, Closed = 3 }
public enum PerformanceReviewStatus { Draft = 0, SelfSubmitted = 1, ManagerReviewed = 2, Calibrated = 3, Acknowledged = 4 }

public class Department : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int? ParentDepartmentId { get; set; }
    public int? ManagerEmployeeId { get; set; }
    public string? CostCenterCode { get; set; }
    public int BudgetHeadcount { get; set; }
}

public class Employee : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Position { get; set; }
    public int? DepartmentId { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public DateTime JoinDate { get; set; } = VnTime.Today;
    public decimal BaseSalary { get; set; }
    public int AnnualLeaveDays { get; set; } = 12;
    public decimal LeaveBalanceDays { get; set; } = 12m;
    public EmpStatus Status { get; set; } = EmpStatus.Active;

    // VN 2024-2026 Payroll & Compliance fields
    public int DependentsCount { get; set; }
    public decimal InsuranceSalary { get; set; }
    public int WageRegion { get; set; } = 1;
    public decimal MealAllowance { get; set; }
    public decimal TransportAllowance { get; set; }
    public decimal PhoneAllowance { get; set; }
    public decimal ResponsibilityAllowance { get; set; }
    public string? BankName { get; set; }
    public string? BankAccountNo { get; set; }
    public string? TaxCode { get; set; }
    public string? SocialInsNo { get; set; }
    public bool IsDeleted { get; set; }

    public Department? Department { get; set; }
    public List<LeaveRequest> Leaves { get; set; } = [];
}

public class LeaveRequest : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int EmployeeId { get; set; }
    public LeaveType Type { get; set; }
    public DateTime FromDate { get; set; } = VnTime.Today;
    public DateTime ToDate { get; set; } = VnTime.Today;
    public LeaveSession Session { get; set; } = LeaveSession.FullDay;
    public decimal EffectiveDays { get; set; }
    public string? Reason { get; set; }
    public LeaveStatus Status { get; set; } = LeaveStatus.Pending;
    public string? ApproverL1 { get; set; }
    public DateTime? ApprovedL1At { get; set; }
    public string? ApproverL2 { get; set; }
    public DateTime? ApprovedL2At { get; set; }
    public string? RejectReason { get; set; }
    public DateTime? CancelledAt { get; set; }
    public DateTime CreatedAt { get; set; } = VnTime.Now;
    public Employee Employee { get; set; } = null!;
    public int Days => (ToDate.Date - FromDate.Date).Days + 1;

    public static decimal ComputeWorkingDays(DateTime from, DateTime to, LeaveSession session)
    {
        var f = from.Date;
        var t = to.Date;
        if (t < f) return 0m;
        if (session != LeaveSession.FullDay && f == t)
        {
            return f.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 0m : 0.5m;
        }
        decimal count = 0m;
        for (var d = f; d <= t; d = d.AddDays(1))
        {
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) count += 1m;
        }
        return count;
    }
}

public class OvertimeRequest : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int EmployeeId { get; set; }
    public DateTime WorkDate { get; set; } = VnTime.Today;
    public decimal Hours { get; set; }
    public OtType OtType { get; set; } = OtType.Weekday150;
    public decimal Multiplier { get; set; } = 1.5m;
    public string? Reason { get; set; }
    public OvertimeStatus Status { get; set; } = OvertimeStatus.PendingL1;
    public string? ApproverL1 { get; set; }
    public DateTime? ApprovedL1At { get; set; }
    public string? ApproverL2 { get; set; }
    public DateTime? ApprovedL2At { get; set; }
    public string? RejectReason { get; set; }
    public DateTime CreatedAt { get; set; } = VnTime.Now;
    public Employee Employee { get; set; } = null!;
}

public class CommissionPolicy : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public CommissionMode Mode { get; set; } = CommissionMode.Sales;
    public decimal Tier1ThresholdPct { get; set; } = 80m;
    public decimal Tier1RatePct { get; set; } = 2.0m;
    public decimal Tier2ThresholdPct { get; set; } = 100m;
    public decimal Tier2RatePct { get; set; } = 3.0m;
    public decimal Tier3ThresholdPct { get; set; } = 120m;
    public decimal Tier3RatePct { get; set; } = 4.5m;
    public decimal DefaultSkillHourlyRate { get; set; } = 120_000m;
    public decimal QualityBonusMultiplier { get; set; } = 1.10m;
    public decimal ComebackPenaltyPerRo { get; set; } = 150_000m;
    public bool IsActive { get; set; } = true;
}

public class CommissionRecord : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int EmployeeId { get; set; }
    public int? PolicyId { get; set; }
    public string Period { get; set; } = VnTime.CurrentPeriod;
    public CommissionMode Mode { get; set; } = CommissionMode.Sales;
    public decimal GrossSales { get; set; }
    public decimal CodReturns { get; set; }
    public decimal NetRevenue { get; set; }
    public decimal SalesTarget { get; set; }
    public decimal AttainmentPct { get; set; }
    public decimal AppliedRatePct { get; set; }
    public decimal StandardBillableHours { get; set; }
    public decimal SkillHourlyRate { get; set; }
    public decimal QualityMultiplier { get; set; } = 1.0m;
    public int ComebackCount { get; set; }
    public decimal ComebackPenalty { get; set; }
    public decimal CalculatedAmount { get; set; }
    public decimal AdjustmentAmount { get; set; }
    public decimal FinalAmount { get; set; }
    public CommissionStatus Status { get; set; } = CommissionStatus.Pending;
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = VnTime.Now;
    public Employee Employee { get; set; } = null!;
}

/// <summary>Kỳ bảng lương.</summary>
public class PayrollRun : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Period { get; set; } = "";      // yyyy-MM
    public DateTime CreatedAt { get; set; } = VnTime.Now;
    public bool Closed { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string? ReopenReason { get; set; }
    public DateTime? ReopenedAt { get; set; }
    public decimal TotalGross { get; set; }
    public decimal TotalEmployerCost { get; set; }
    public List<PayrollLine> Lines { get; set; } = [];
    public decimal Total => Lines.Sum(l => l.Net);
}

public class PayrollLine : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int RunId { get; set; }
    public int EmployeeId { get; set; }
    public string EmployeeName { get; set; } = "";
    public decimal BaseSalary { get; set; }       // Pro-rata base salary
    public decimal Allowance { get; set; }        // OT + Commission + Meal + Taxable Allowances
    public decimal Deduction { get; set; }        // Total employee deductions (<= BaseSalary + Allowance)
    public decimal Net => Math.Max(0m, BaseSalary + Allowance - Deduction);

    // Full VN 2024-2026 Breakdown
    public decimal ContractBaseSalary { get; set; }
    public decimal InsuranceSalary { get; set; }
    public int WageRegion { get; set; } = 1;
    public int DependentsCount { get; set; }
    public decimal StandardDays { get; set; } = 26m;
    public decimal PaidDays { get; set; } = 26m;
    public decimal UnpaidDays { get; set; }
    public decimal OvertimeHours { get; set; }
    public decimal OvertimePay { get; set; }
    public decimal ExemptOtAmount { get; set; }
    public decimal CommissionAmount { get; set; }
    public decimal MealAllowance { get; set; }
    public decimal TaxableAllowances { get; set; }
    public decimal ExemptAllowances { get; set; }
    public decimal GrossPay { get; set; }
    public bool InsEligible { get; set; } = true;
    public decimal BhxhBhytBase { get; set; }
    public decimal BhtnBase { get; set; }
    public decimal BhxhEmp { get; set; }
    public decimal BhytEmp { get; set; }
    public decimal BhtnEmp { get; set; }
    public decimal PersonalDeduction { get; set; } = 11_000_000m;
    public decimal DependentDeduction { get; set; }
    public decimal TaxableIncome { get; set; }
    public decimal AssessableIncome { get; set; }
    public decimal PitTax { get; set; }
    public decimal OtherDeduction { get; set; }
    public decimal BhxhEr { get; set; }
    public decimal BhytEr { get; set; }
    public decimal BhtnEr { get; set; }
    public decimal TradeUnionEr { get; set; }
    public decimal TotalEmployerCost { get; set; }

    public PayrollRun Run { get; set; } = null!;
}

/// <summary>Chấm công (timesheet) — 1 dòng/nhân viên/ngày.</summary>
public class Attendance : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int EmployeeId { get; set; }
    public string EmployeeName { get; set; } = "";
    public int? ShiftId { get; set; }
    public DateTime WorkDate { get; set; } = VnTime.Today;
    public DateTime? CheckIn { get; set; }
    public DateTime? CheckOut { get; set; }
    public int LateMinutes { get; set; }
    public int EarlyMinutes { get; set; }
    public AttendanceStatus Status { get; set; } = AttendanceStatus.Present;
    public string? Note { get; set; }
    public double WorkHours => (CheckIn != null && CheckOut != null) ? Math.Round((CheckOut.Value - CheckIn.Value).TotalHours, 1) : 0;
}

/// <summary>Ca làm việc chuẩn (theo xưởng / văn phòng / livestream).</summary>
public class WorkShift : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string StartTime { get; set; } = "08:00";
    public string EndTime { get; set; } = "17:30";
    public int BreakMinutes { get; set; } = 90;
    public decimal StandardHours { get; set; } = 8.0m;
    public int GraceLateMinutes { get; set; } = 15;
    public bool IsOvernight { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Phân ca làm việc theo nhân viên & ngày.</summary>
public class ShiftSchedule : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int EmployeeId { get; set; }
    public int ShiftId { get; set; }
    public DateTime WorkDate { get; set; } = VnTime.Today;
    public bool IsDayOff { get; set; }
    public string? Note { get; set; }
    public Employee? Employee { get; set; }
    public WorkShift? Shift { get; set; }
}

/// <summary>Yêu cầu tuyển dụng (ATS Job Requisition).</summary>
public class JobRequisition : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public int? DepartmentId { get; set; }
    public int HeadcountTarget { get; set; } = 1;
    public int HiredCount { get; set; }
    public decimal SalaryMin { get; set; }
    public decimal SalaryMax { get; set; }
    public string EmploymentType { get; set; } = "Toàn thời gian";
    public string Priority { get; set; } = "Normal"; // High | Normal | Low
    public DateTime? TargetDate { get; set; }
    public RequisitionStatus Status { get; set; } = RequisitionStatus.Open;
    public string? HiringManagerName { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = VnTime.Now;
    public Department? Department { get; set; }
}

/// <summary>Ứng viên tuyển dụng (ATS Candidate Pipeline).</summary>
public class Candidate : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public int RequisitionId { get; set; }
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string Source { get; set; } = "TopCV";
    public CandidateStage Stage { get; set; } = CandidateStage.Applied;
    public decimal ExpectedSalary { get; set; }
    public decimal OfferedSalary { get; set; }
    public DateTime? OfferValidUntil { get; set; }
    public DateTime? OfferAcceptedAt { get; set; }
    public int? HiredEmployeeId { get; set; }
    public string? ResumeNote { get; set; }
    public DateTime CreatedAt { get; set; } = VnTime.Now;
    public JobRequisition? Requisition { get; set; }
}

/// <summary>Phiếu chấm điểm phỏng vấn (ATS Interview Scorecard).</summary>
public class InterviewScorecard : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CandidateId { get; set; }
    public string RoundName { get; set; } = "Vòng 1: Chuyên môn";
    public string InterviewerName { get; set; } = "";
    public DateTime ScheduledAt { get; set; } = VnTime.Now;
    public decimal TechnicalScore { get; set; } = 8m;
    public decimal CultureScore { get; set; } = 8m;
    public decimal CommunicationScore { get; set; } = 8m;
    public decimal OverallScore { get; set; } = 8m;
    public InterviewRecommendation Recommendation { get; set; } = InterviewRecommendation.Hire;
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = VnTime.Now;
    public Candidate? Candidate { get; set; }
}

/// <summary>Checklist Tiếp nhận (Onboarding) / Bàn giao nghỉ việc (Offboarding).</summary>
public class EmployeeChecklist : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int EmployeeId { get; set; }
    public ChecklistFlowType FlowType { get; set; } = ChecklistFlowType.Onboarding;
    public string Title { get; set; } = "";
    public DateTime TargetDate { get; set; } = VnTime.Today.AddDays(14);
    public ChecklistStatus Status { get; set; } = ChecklistStatus.InProgress;
    public string? Notes { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime CreatedAt { get; set; } = VnTime.Now;
    public Employee? Employee { get; set; }
    public List<EmployeeChecklistItem> Items { get; set; } = [];
}

public class EmployeeChecklistItem : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int ChecklistId { get; set; }
    public string Category { get; set; } = "HR"; // IT | HR | Facility | Finance | Training
    public string Title { get; set; } = "";
    public string AssigneeRole { get; set; } = "HR";
    public DateTime? DueDate { get; set; }
    public bool IsCompleted { get; set; }
    public string? CompletedBy { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int SortOrder { get; set; }
    public EmployeeChecklist Checklist { get; set; } = null!;
}

/// <summary>Chu kỳ đánh giá hiệu suất OKR / KPI.</summary>
public class PerformanceCycle : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string PeriodType { get; set; } = "Quarterly"; // Quarterly | SemiAnnual | Annual
    public DateTime StartDate { get; set; } = VnTime.Today;
    public DateTime EndDate { get; set; } = VnTime.Today.AddMonths(3);
    public PerformanceCycleStatus Status { get; set; } = PerformanceCycleStatus.Active;
    public DateTime CreatedAt { get; set; } = VnTime.Now;
}

/// <summary>Phiếu đánh giá OKR / KPI từng nhân viên.</summary>
public class PerformanceReview : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CycleId { get; set; }
    public int EmployeeId { get; set; }
    public string ReviewerName { get; set; } = "";
    public string ObjectiveTitle { get; set; } = "";
    public string KeyResultsText { get; set; } = "";
    public decimal WeightPct { get; set; } = 100m;
    public decimal SelfScore { get; set; }
    public decimal ManagerScore { get; set; }
    public decimal FinalScore { get; set; }
    public string RatingGrade { get; set; } = "A"; // S | A | B | C | D
    public PerformanceReviewStatus Status { get; set; } = PerformanceReviewStatus.Draft;
    public string? Feedback { get; set; }
    public DateTime CreatedAt { get; set; } = VnTime.Now;
    public DateTime UpdatedAt { get; set; } = VnTime.Now;
    public PerformanceCycle? Cycle { get; set; }
    public Employee? Employee { get; set; }
}

/// <summary>Tham số pháp quy BHXH & Thuế TNCN VN 2024–2026.</summary>
public class StatutoryPolicyConfig : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string PolicyName { get; set; } = "Chính sách BHXH 41/2024 & Thuế TNCN VN 2026";
    public DateTime EffectiveFrom { get; set; } = new(2024, 7, 1);
    public decimal ReferenceBaseAmount { get; set; } = 2_340_000m;
    public int BhxhCapMultiplier { get; set; } = 20;
    public decimal MinWageRegion1 { get; set; } = 4_960_000m;
    public decimal MinWageRegion2 { get; set; } = 4_410_000m;
    public decimal MinWageRegion3 { get; set; } = 3_860_000m;
    public decimal MinWageRegion4 { get; set; } = 3_450_000m;
    public decimal PersonalDeduction { get; set; } = 11_000_000m;
    public decimal DependentDeduction { get; set; } = 4_400_000m;
    public decimal MealTaxExemptLimit { get; set; } = 730_000m;
    public bool IsActive { get; set; } = true;
}

/// <summary>Nhật ký kiểm toán nhạy cảm HR & Lương.</summary>
public class AuditLog : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Actor { get; set; } = "HR Admin";
    public string Action { get; set; } = "";
    public string EntityName { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Summary { get; set; } = "";
    public DateTime CreatedAt { get; set; } = VnTime.Now;
}
