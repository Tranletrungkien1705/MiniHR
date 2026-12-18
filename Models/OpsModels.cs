using MiniHR.Services;

namespace MiniHR.Models;

/// <summary>Bản ghi lịch sử từng bước phê duyệt đa cấp (Leave / OT / Payroll Lock).</summary>
public class ApprovalStepRecord : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string EntityType { get; set; } = "";   // LeaveRequest | OvertimeRequest | PayrollRun
    public int EntityId { get; set; }
    public int StepOrder { get; set; }
    public string StepName { get; set; } = "";
    public string Decision { get; set; } = "";     // Approve | Reject | Return | Escalate | SubmitLock | ApproveHr | ApproveCfo
    public string Actor { get; set; } = "";
    public string ActorRole { get; set; } = "";
    public string? Comment { get; set; }
    public DateTime CreatedAt { get; set; } = VnTime.Now;
}

/// <summary>Trạng thái khóa kỳ bảng lương 3 cấp: Draft -> SubmittedLock -> HrApproved -> CfoLocked -> Disbursed.</summary>
public class PayrollLockApproval : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int PayrollRunId { get; set; }
    public string Period { get; set; } = "";
    public string Stage { get; set; } = "Draft";   // Draft | SubmittedLock | HrApproved | CfoLocked | Disbursed
    public bool IsImmutableLocked { get; set; }
    public string? LockHash { get; set; }
    public string? SubmittedBy { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public string? HrApprovedBy { get; set; }
    public DateTime? HrApprovedAt { get; set; }
    public string? CfoApprovedBy { get; set; }
    public DateTime? CfoApprovedAt { get; set; }
    public DateTime? DisbursedAt { get; set; }
    public string? Notes { get; set; }
    public DateTime UpdatedAt { get; set; } = VnTime.Now;
    public PayrollRun? PayrollRun { get; set; }
}

/// <summary>Bản chụp báo cáo BI chia sẻ có thời hạn & chữ ký HMAC.</summary>
public class SharedSnapshot : IOrgOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrgId { get; set; }
    public string? ViewId { get; set; }
    public string Title { get; set; } = "";
    public string FiltersJson { get; set; } = "{}";
    public string PayloadJson { get; set; } = "{}";
    public string Token { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAtUtc { get; set; } = DateTime.UtcNow.AddDays(7);
    public int ViewCount { get; set; }
    public bool IsRevoked { get; set; }
}

public sealed record DrilldownQuery(
    string Metric,
    string Dimension,
    string Value,
    string? Period = null,
    int Page = 1,
    int PageSize = 15
);

public sealed record ShiftConflictDetail(
    int ScheduleId,
    int ShiftId,
    string ShiftCode,
    string ShiftName,
    string WorkDate,
    string StartTime,
    string EndTime,
    decimal OverlapHours
);

public sealed record ShiftConflictResult(
    bool HasConflict,
    List<int> ConflictingShiftIds,
    decimal OverlapHours,
    string Message,
    List<ShiftConflictDetail> Conflicts,
    List<int> ConflictingLeaveIds
);
