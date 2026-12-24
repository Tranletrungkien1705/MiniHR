using Microsoft.EntityFrameworkCore;
using MiniHR.Models;

namespace MiniHR.Data;

public class AppDbContext : DbContext
{
    private readonly Guid _orgId;
    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant) : base(options) => _orgId = tenant.OrgId;

    public DbSet<Org> Orgs => Set<Org>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<LeaveRequest> Leaves => Set<LeaveRequest>();
    public DbSet<OvertimeRequest> OvertimeRequests => Set<OvertimeRequest>();
    public DbSet<CommissionPolicy> CommissionPolicies => Set<CommissionPolicy>();
    public DbSet<CommissionRecord> CommissionRecords => Set<CommissionRecord>();
    public DbSet<PayrollRun> PayrollRuns => Set<PayrollRun>();
    public DbSet<PayrollLine> PayrollLines => Set<PayrollLine>();
    public DbSet<Attendance> Attendances => Set<Attendance>();
    public DbSet<WorkShift> WorkShifts => Set<WorkShift>();
    public DbSet<ShiftSchedule> ShiftSchedules => Set<ShiftSchedule>();
    public DbSet<JobRequisition> JobRequisitions => Set<JobRequisition>();
    public DbSet<Candidate> Candidates => Set<Candidate>();
    public DbSet<InterviewScorecard> InterviewScorecards => Set<InterviewScorecard>();
    public DbSet<EmployeeChecklist> EmployeeChecklists => Set<EmployeeChecklist>();
    public DbSet<EmployeeChecklistItem> EmployeeChecklistItems => Set<EmployeeChecklistItem>();
    public DbSet<PerformanceCycle> PerformanceCycles => Set<PerformanceCycle>();
    public DbSet<PerformanceReview> PerformanceReviews => Set<PerformanceReview>();
    public DbSet<StatutoryPolicyConfig> StatutoryPolicyConfigs => Set<StatutoryPolicyConfig>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ApprovalStepRecord> ApprovalStepRecords => Set<ApprovalStepRecord>();
    public DbSet<PayrollLockApproval> PayrollLockApprovals => Set<PayrollLockApproval>();
    public DbSet<SharedSnapshot> SharedSnapshots => Set<SharedSnapshot>();
    public DbSet<ReportPulseSubscription> ReportPulseSubscriptions => Set<ReportPulseSubscription>();
    public DbSet<ThresholdAlertRule> ThresholdAlertRules => Set<ThresholdAlertRule>();
    public DbSet<AlertHistoryEvent> AlertHistoryEvents => Set<AlertHistoryEvent>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        if (Database.IsNpgsql()) b.HasDefaultSchema("minihr");
        b.Entity<Org>().HasIndex(x => x.ApiKey).IsUnique();
        b.Entity<Department>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<Employee>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.BaseSalary).HasPrecision(18, 2);
            e.Property(x => x.InsuranceSalary).HasPrecision(18, 2);
            e.Property(x => x.MealAllowance).HasPrecision(18, 2);
            e.Property(x => x.TransportAllowance).HasPrecision(18, 2);
            e.Property(x => x.PhoneAllowance).HasPrecision(18, 2);
            e.Property(x => x.ResponsibilityAllowance).HasPrecision(18, 2);
            e.Property(x => x.LeaveBalanceDays).HasPrecision(10, 2);
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<LeaveRequest>(e =>
        {
            e.Ignore(x => x.Days);
            e.Property(x => x.EffectiveDays).HasPrecision(10, 2);
            e.HasOne(x => x.Employee).WithMany(x => x.Leaves).HasForeignKey(x => x.EmployeeId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<OvertimeRequest>(e =>
        {
            e.Property(x => x.Hours).HasPrecision(10, 2);
            e.Property(x => x.Multiplier).HasPrecision(6, 2);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId);
            e.HasIndex(x => new { x.OrgId, x.EmployeeId, x.WorkDate });
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<CommissionPolicy>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.Tier1ThresholdPct).HasPrecision(10, 2);
            e.Property(x => x.Tier1RatePct).HasPrecision(10, 2);
            e.Property(x => x.Tier2ThresholdPct).HasPrecision(10, 2);
            e.Property(x => x.Tier2RatePct).HasPrecision(10, 2);
            e.Property(x => x.Tier3ThresholdPct).HasPrecision(10, 2);
            e.Property(x => x.Tier3RatePct).HasPrecision(10, 2);
            e.Property(x => x.DefaultSkillHourlyRate).HasPrecision(18, 2);
            e.Property(x => x.QualityBonusMultiplier).HasPrecision(6, 2);
            e.Property(x => x.ComebackPenaltyPerRo).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<CommissionRecord>(e =>
        {
            e.Property(x => x.GrossSales).HasPrecision(18, 2);
            e.Property(x => x.CodReturns).HasPrecision(18, 2);
            e.Property(x => x.NetRevenue).HasPrecision(18, 2);
            e.Property(x => x.SalesTarget).HasPrecision(18, 2);
            e.Property(x => x.AttainmentPct).HasPrecision(10, 2);
            e.Property(x => x.AppliedRatePct).HasPrecision(10, 2);
            e.Property(x => x.StandardBillableHours).HasPrecision(10, 2);
            e.Property(x => x.SkillHourlyRate).HasPrecision(18, 2);
            e.Property(x => x.QualityMultiplier).HasPrecision(6, 2);
            e.Property(x => x.ComebackPenalty).HasPrecision(18, 2);
            e.Property(x => x.CalculatedAmount).HasPrecision(18, 2);
            e.Property(x => x.AdjustmentAmount).HasPrecision(18, 2);
            e.Property(x => x.FinalAmount).HasPrecision(18, 2);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId);
            e.HasIndex(x => new { x.OrgId, x.Period, x.EmployeeId });
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<PayrollRun>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Period }).IsUnique();
            e.Ignore(x => x.Total);
            e.Property(x => x.TotalGross).HasPrecision(18, 2);
            e.Property(x => x.TotalEmployerCost).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<Attendance>(e =>
        {
            e.Ignore(x => x.WorkHours);
            e.HasIndex(x => new { x.OrgId, x.EmployeeId, x.WorkDate });
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<PayrollLine>(e =>
        {
            e.Ignore(x => x.Net);
            e.Property(x => x.BaseSalary).HasPrecision(18, 2);
            e.Property(x => x.Allowance).HasPrecision(18, 2);
            e.Property(x => x.Deduction).HasPrecision(18, 2);
            e.Property(x => x.ContractBaseSalary).HasPrecision(18, 2);
            e.Property(x => x.InsuranceSalary).HasPrecision(18, 2);
            e.Property(x => x.StandardDays).HasPrecision(10, 2);
            e.Property(x => x.PaidDays).HasPrecision(10, 2);
            e.Property(x => x.UnpaidDays).HasPrecision(10, 2);
            e.Property(x => x.OvertimeHours).HasPrecision(10, 2);
            e.Property(x => x.OvertimePay).HasPrecision(18, 2);
            e.Property(x => x.ExemptOtAmount).HasPrecision(18, 2);
            e.Property(x => x.CommissionAmount).HasPrecision(18, 2);
            e.Property(x => x.MealAllowance).HasPrecision(18, 2);
            e.Property(x => x.TaxableAllowances).HasPrecision(18, 2);
            e.Property(x => x.ExemptAllowances).HasPrecision(18, 2);
            e.Property(x => x.GrossPay).HasPrecision(18, 2);
            e.Property(x => x.BhxhBhytBase).HasPrecision(18, 2);
            e.Property(x => x.BhtnBase).HasPrecision(18, 2);
            e.Property(x => x.BhxhEmp).HasPrecision(18, 2);
            e.Property(x => x.BhytEmp).HasPrecision(18, 2);
            e.Property(x => x.BhtnEmp).HasPrecision(18, 2);
            e.Property(x => x.PersonalDeduction).HasPrecision(18, 2);
            e.Property(x => x.DependentDeduction).HasPrecision(18, 2);
            e.Property(x => x.TaxableIncome).HasPrecision(18, 2);
            e.Property(x => x.AssessableIncome).HasPrecision(18, 2);
            e.Property(x => x.PitTax).HasPrecision(18, 2);
            e.Property(x => x.OtherDeduction).HasPrecision(18, 2);
            e.Property(x => x.BhxhEr).HasPrecision(18, 2);
            e.Property(x => x.BhytEr).HasPrecision(18, 2);
            e.Property(x => x.BhtnEr).HasPrecision(18, 2);
            e.Property(x => x.TradeUnionEr).HasPrecision(18, 2);
            e.Property(x => x.TotalEmployerCost).HasPrecision(18, 2);
            e.HasOne(x => x.Run).WithMany(x => x.Lines).HasForeignKey(x => x.RunId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<WorkShift>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.StandardHours).HasPrecision(6, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ShiftSchedule>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.EmployeeId, x.WorkDate }).IsUnique();
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId);
            e.HasOne(x => x.Shift).WithMany().HasForeignKey(x => x.ShiftId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<JobRequisition>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.SalaryMin).HasPrecision(18, 2);
            e.Property(x => x.SalaryMax).HasPrecision(18, 2);
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<Candidate>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.ExpectedSalary).HasPrecision(18, 2);
            e.Property(x => x.OfferedSalary).HasPrecision(18, 2);
            e.HasOne(x => x.Requisition).WithMany().HasForeignKey(x => x.RequisitionId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<InterviewScorecard>(e =>
        {
            e.Property(x => x.TechnicalScore).HasPrecision(5, 2);
            e.Property(x => x.CultureScore).HasPrecision(5, 2);
            e.Property(x => x.CommunicationScore).HasPrecision(5, 2);
            e.Property(x => x.OverallScore).HasPrecision(5, 2);
            e.HasOne(x => x.Candidate).WithMany().HasForeignKey(x => x.CandidateId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<EmployeeChecklist>(e =>
        {
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<EmployeeChecklistItem>(e =>
        {
            e.HasOne(x => x.Checklist).WithMany(x => x.Items).HasForeignKey(x => x.ChecklistId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<PerformanceCycle>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<PerformanceReview>(e =>
        {
            e.Property(x => x.WeightPct).HasPrecision(6, 2);
            e.Property(x => x.SelfScore).HasPrecision(5, 2);
            e.Property(x => x.ManagerScore).HasPrecision(5, 2);
            e.Property(x => x.FinalScore).HasPrecision(5, 2);
            e.HasOne(x => x.Cycle).WithMany().HasForeignKey(x => x.CycleId);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<StatutoryPolicyConfig>(e =>
        {
            e.Property(x => x.ReferenceBaseAmount).HasPrecision(18, 2);
            e.Property(x => x.MinWageRegion1).HasPrecision(18, 2);
            e.Property(x => x.MinWageRegion2).HasPrecision(18, 2);
            e.Property(x => x.MinWageRegion3).HasPrecision(18, 2);
            e.Property(x => x.MinWageRegion4).HasPrecision(18, 2);
            e.Property(x => x.PersonalDeduction).HasPrecision(18, 2);
            e.Property(x => x.DependentDeduction).HasPrecision(18, 2);
            e.Property(x => x.MealTaxExemptLimit).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<AuditLog>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.CreatedAt });
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ApprovalStepRecord>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.EntityType, x.EntityId, x.CreatedAt });
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<PayrollLockApproval>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.PayrollRunId }).IsUnique();
            e.HasOne(x => x.PayrollRun).WithMany().HasForeignKey(x => x.PayrollRunId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<SharedSnapshot>(e =>
        {
            e.HasIndex(x => x.Token).IsUnique();
            e.HasIndex(x => new { x.OrgId, x.ExpiresAtUtc });
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ReportPulseSubscription>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.IsActive });
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ThresholdAlertRule>(e =>
        {
            e.Property(x => x.ThresholdValue).HasPrecision(18, 2);
            e.HasIndex(x => new { x.OrgId, x.MetricKey, x.IsActive });
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<AlertHistoryEvent>(e =>
        {
            e.Property(x => x.ThresholdValue).HasPrecision(18, 2);
            e.Property(x => x.ObservedValue).HasPrecision(18, 2);
            e.Property(x => x.BaselineValue).HasPrecision(18, 2);
            e.HasIndex(x => new { x.OrgId, x.TriggeredAtUtc });
            e.HasIndex(x => new { x.OrgId, x.RuleId });
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
    }

    public override int SaveChanges() { StampOrg(); return base.SaveChanges(); }
    public override Task<int> SaveChangesAsync(CancellationToken ct = default) { StampOrg(); return base.SaveChangesAsync(ct); }
    private void StampOrg()
    {
        foreach (var e in ChangeTracker.Entries<IOrgOwned>())
            if (e.State == EntityState.Added) e.Entity.OrgId = _orgId;   // không nhận mã tổ chức từ thân yêu cầu
            else if (e.State == EntityState.Modified && e.Property(x => x.OrgId).IsModified) e.Entity.OrgId = e.Property(x => x.OrgId).OriginalValue;
    }
}
