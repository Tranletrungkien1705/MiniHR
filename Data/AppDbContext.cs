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
    }

    public override int SaveChanges() { StampOrg(); return base.SaveChanges(); }
    public override Task<int> SaveChangesAsync(CancellationToken ct = default) { StampOrg(); return base.SaveChangesAsync(ct); }
    private void StampOrg()
    {
        foreach (var e in ChangeTracker.Entries<IOrgOwned>())
            if (e.State == EntityState.Added && e.Entity.OrgId == Guid.Empty) e.Entity.OrgId = _orgId;
    }
}
